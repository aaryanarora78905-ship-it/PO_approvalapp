using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace POApprovalAPI.Services;

/// <summary>
/// Development only. Copies table, view, function and procedure definitions
/// from the live server onto .\SQLTEST. No rows are copied.
/// </summary>
public class SchemaCopyService
{
    public const string TargetServer = @".\SQLTEST";
    public static readonly string Root = @"C:\SQL2022Setup\schema";
    public static readonly string LogFile = @"C:\SQL2022Setup\schema-copy.log";
    public static readonly string StatusFile = @"C:\SQL2022Setup\schema-copy.status";

    private static int _running;
    private readonly IServiceScopeFactory _scopes;
    private readonly IHostEnvironment _env;

    public SchemaCopyService(IServiceScopeFactory scopes, IHostEnvironment env)
    {
        _scopes = scopes;
        _env = env;
    }

    public object Start()
    {
        if (!_env.IsDevelopment())
            throw new InvalidOperationException("Schema copy is only available in Development.");
        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
            return new { started = false, status = ReadStatus() };

        _ = Task.Run(async () =>
        {
            try
            {
                if (Directory.Exists(Root)) Directory.Delete(Root, true);
                Directory.CreateDirectory(Root);
                Log("started");
                using var scope = _scopes.CreateScope();
                var database = scope.ServiceProvider.GetRequiredService<DatabaseService>();
                foreach (var name in TestInstanceService.SourceDatabases)
                    await CopyDatabaseAsync(database, name);
                Log("finished");
            }
            catch (Exception ex)
            {
                Log("FAILED " + ex.Message);
            }
            finally
            {
                Interlocked.Exchange(ref _running, 0);
            }
        });
        return new { started = true };
    }

    public object Status() => new { running = Volatile.Read(ref _running) == 1, status = ReadStatus() };

    public const string TestCompany = "ZZ TEST WOVEN PVT LTD";
    public const string TestUser = "tester";
    public const string TestPassword = "test";

    /// <summary>Creates Loginentry on .\SQLTEST and the zero-stock company. Reads live column shapes only.</summary>
    public async Task<object> SeedTestCompanyAsync(CancellationToken ct = default)
    {
        if (!_env.IsDevelopment())
            throw new InvalidOperationException("Seeding is only available in Development.");

        using var scope = _scopes.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<DatabaseService>();
        await using var live = database.CreateConnection();
        var loginColumns = await Read(live, """
            SELECT c.name, TYPE_NAME(c.user_type_id) AS typ, c.max_length, c.precision, c.scale,
                   c.is_nullable, c.is_identity, c.is_computed
            FROM Loginentry.sys.columns c
            WHERE c.object_id = OBJECT_ID('Loginentry.dbo.LoginRights')
            ORDER BY c.column_id
            """);

        await using var local = new SqlConnection(
            $"Server={TargetServer};Database=master;Integrated Security=true;TrustServerCertificate=true;");
        await local.OpenAsync(ct);
        await Exec(local, """
            IF DB_ID('Loginentry') IS NULL CREATE DATABASE Loginentry;
            IF DB_ID('Production') IS NULL CREATE DATABASE Production;
            """, ct);
        local.ChangeDatabase("Loginentry");
        await Exec(local, "IF OBJECT_ID('dbo.LoginRights') IS NOT NULL DROP TABLE dbo.LoginRights;", ct);
        var defs = loginColumns.Where(r => !B(r, "is_computed")).Select(LoginColumnSql);
        await Exec(local, "CREATE TABLE dbo.LoginRights (\n" + string.Join(",\n", defs) + "\n);", ct);
        await Exec(local, """
            INSERT INTO dbo.LoginRights (Name, Password, FullName)
            VALUES ('tester', 'test', 'Test user');
            """, ct);

        local.ChangeDatabase("MaterialProcessing");
        await Exec(local, """
            DELETE FROM dbo.WareHouse WHERE CompanyName = 'ZZ TEST WOVEN PVT LTD';
            DELETE FROM dbo.Item WHERE CompanyName = 'ZZ TEST WOVEN PVT LTD';
            DELETE FROM dbo.poallocation WHERE username = 'tester';
            DELETE FROM dbo.FactoryInfo WHERE Name = 'ZZ TEST WOVEN PVT LTD';

            INSERT INTO dbo.FactoryInfo (Name, SrNo, GroupName, Address, NewGSTNo, OrderPosition)
            VALUES ('ZZ TEST WOVEN PVT LTD', 9001, 'ZZ TEST', 'Test company for portal workflow', '24AAAAA0000A1Z5', 9001);

            INSERT INTO dbo.Item (ItemCode, ItemName, CompanyName, Deptt, GroupName, Unit, StkInHand, OpeningStock)
            VALUES
              ('RAWTEST01', 'Test raw material', 'ZZ TEST WOVEN PVT LTD', 'RM', 'Raw Material', 'KG', 0, 0),
              ('WIPTEST01', 'Test PP fabric', 'ZZ TEST WOVEN PVT LTD', 'SF', 'PP Fabric', 'KG', 0, 0),
              ('FGTEST01', 'Test laminated fabric', 'ZZ TEST WOVEN PVT LTD', 'FG', 'FG Fabric', 'KG', 0, 0);

            INSERT INTO dbo.WareHouse (ItemCode, ItemName, CompanyName, Deptt, WareHouseName, StkInHand, OpeningStock, Unit)
            SELECT i.ItemCode, i.ItemName, i.CompanyName, i.Deptt, g.Godown, 0, 0, 'KG'
            FROM dbo.Item i
            CROSS JOIN (VALUES
              ('Raw Material Godown'), ('Roll Material Godown'), ('Loom Godown'),
              ('Despatch Godown'), ('Lamination Godown'), ('FIBC Bag Godown'), ('Small Bag Godown')
            ) g(Godown)
            WHERE i.CompanyName = 'ZZ TEST WOVEN PVT LTD';

            INSERT INTO dbo.poallocation (username, CompanyName, srno, authority, Deptt)
            VALUES ('tester', 'ZZ TEST WOVEN PVT LTD', 1, 1, 'SF');
            """, ct);

        local.ChangeDatabase("Despatch");
        await Exec(local, """
            DELETE FROM dbo.FactoryInfo WHERE Name = 'ZZ TEST WOVEN PVT LTD';
            INSERT INTO dbo.FactoryInfo (Name, SrNo, GroupCompany, NState, NewGSTNo, DispatchCode)
            VALUES ('ZZ TEST WOVEN PVT LTD', 9001, 'ZZ TEST', 'Gujarat', '24AAAAA0000A1Z5', 'ZZT');
            """, ct);

        return new
        {
            company = TestCompany,
            user = TestUser,
            password = TestPassword,
            server = TargetServer
        };
    }

    private static string LoginColumnSql(Dictionary<string, object?> row)
    {
        var type = FormatType(S(row, "typ"), Convert.ToInt16(row["max_length"]), Convert.ToByte(row["precision"]), Convert.ToByte(row["scale"]));
        var identity = B(row, "is_identity") ? " IDENTITY(1,1)" : "";
        var nullable = B(row, "is_nullable") || identity.Length > 0 ? " NULL" : " NOT NULL";
        return $"    {Q(S(row, "name"))} {type}{identity}{nullable}";
    }

    private static async Task Exec(SqlConnection con, string sql, CancellationToken ct)
    {
        await using var cmd = con.CreateCommand();
        cmd.CommandTimeout = 180;
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private async Task CopyDatabaseAsync(DatabaseService database, string databaseName)
    {
        Log($"reading {databaseName}");
        await using var live = database.CreateConnection();
        live.ChangeDatabase(databaseName);
        var dir = Path.Combine(Root, databaseName);

        await WriteTableTypes(live, Path.Combine(dir, "types"));
        await WriteTables(live, Path.Combine(dir, "tables"));
        await WriteChecks(live, Path.Combine(dir, "checks"));
        await WriteForeignKeys(live, Path.Combine(dir, "fks"));
        await WriteModules(live, Path.Combine(dir, "functions"), "FN", "IF", "TF");
        await WriteModules(live, Path.Combine(dir, "views"), "V");
        await WriteModules(live, Path.Combine(dir, "triggers"), "TR");
        await WriteModules(live, Path.Combine(dir, "procs"), "P");

        await using var local = new SqlConnection(
            $"Server={TargetServer};Database={databaseName};Integrated Security=true;TrustServerCertificate=true;");
        await local.OpenAsync();
        await ApplyFolder(local, Path.Combine(dir, "types"), 2, databaseName, "type");
        await ApplyFolder(local, Path.Combine(dir, "tables"), 2, databaseName, "table");
        await ApplyFolder(local, Path.Combine(dir, "functions"), 8, databaseName, "function");
        await ApplyFolder(local, Path.Combine(dir, "views"), 8, databaseName, "view");
        await ApplyFolder(local, Path.Combine(dir, "checks"), 3, databaseName, "check");
        await ApplyFolder(local, Path.Combine(dir, "fks"), 4, databaseName, "foreign key");
        await ApplyFolder(local, Path.Combine(dir, "triggers"), 4, databaseName, "trigger");
        await ApplyFolder(local, Path.Combine(dir, "procs"), 8, databaseName, "procedure");
    }

    private async Task WriteTableTypes(SqlConnection live, string folder)
    {
        var cols = await Read(live, """
            SELECT tt.name AS TypeName, c.column_id, c.name AS ColName, TYPE_NAME(c.user_type_id) AS TypeNameSql,
                   c.max_length, c.precision, c.scale, c.is_nullable, c.collation_name
            FROM sys.table_types tt
            JOIN sys.columns c ON c.object_id = tt.type_table_object_id
            ORDER BY tt.name, c.column_id
            """);
        Directory.CreateDirectory(folder);
        foreach (var group in cols.GroupBy(r => S(r, "TypeName")))
        {
            var sb = new StringBuilder();
            sb.AppendLine($"CREATE TYPE {Q(group.Key)} AS TABLE (");
            sb.AppendLine(string.Join(",\n", group.Select(ColumnLine)));
            sb.AppendLine(")");
            await File.WriteAllTextAsync(Path.Combine(folder, Safe(group.Key) + ".sql"), sb.ToString());
        }
        Log($"wrote {cols.Select(r => S(r, "TypeName")).Distinct().Count()} table types");
    }

    private async Task WriteTables(SqlConnection live, string folder)
    {
        var cols = await Read(live, """
            SELECT s.name AS SchemaName, t.name AS TableName, c.column_id, c.name AS ColName,
                   TYPE_NAME(c.user_type_id) AS TypeNameSql, c.max_length, c.precision, c.scale,
                   c.is_nullable, c.is_identity, c.is_computed, c.collation_name,
                   CAST(ic.seed_value AS bigint) AS Seed, CAST(ic.increment_value AS bigint) AS Increment,
                   cc.definition AS ComputedDef, cc.is_persisted,
                   dc.name AS DefaultName, dc.definition AS DefaultDef
            FROM sys.tables t
            JOIN sys.schemas s ON s.schema_id = t.schema_id
            JOIN sys.columns c ON c.object_id = t.object_id
            LEFT JOIN sys.identity_columns ic ON ic.object_id = c.object_id AND ic.column_id = c.column_id
            LEFT JOIN sys.computed_columns cc ON cc.object_id = c.object_id AND cc.column_id = c.column_id
            LEFT JOIN sys.default_constraints dc ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id
            WHERE t.is_ms_shipped = 0
            ORDER BY s.name, t.name, c.column_id
            """);
        var indexes = await Read(live, """
            SELECT s.name AS SchemaName, t.name AS TableName, i.name AS IndexName, i.index_id,
                   i.is_primary_key, i.is_unique, i.is_unique_constraint, i.type_desc, i.filter_definition,
                   ic.key_ordinal, ic.is_included_column, ic.is_descending_key, col.name AS ColName
            FROM sys.tables t
            JOIN sys.schemas s ON s.schema_id = t.schema_id
            JOIN sys.indexes i ON i.object_id = t.object_id AND i.index_id > 0 AND i.is_hypothetical = 0
            JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
            JOIN sys.columns col ON col.object_id = ic.object_id AND col.column_id = ic.column_id
            WHERE t.is_ms_shipped = 0 AND i.type IN (1, 2)
            ORDER BY s.name, t.name, i.index_id, ic.key_ordinal, ic.index_column_id
            """);
        Directory.CreateDirectory(folder);
        var indexLookup = indexes.GroupBy(r => S(r, "SchemaName") + "." + S(r, "TableName"))
            .ToDictionary(g => g.Key, g => g.ToList());
        var count = 0;
        foreach (var table in cols.GroupBy(r => S(r, "SchemaName") + "." + S(r, "TableName")))
        {
            var schema = S(table.First(), "SchemaName");
            var name = S(table.First(), "TableName");
            var sb = new StringBuilder();
            sb.AppendLine($"CREATE TABLE {Q(schema)}.{Q(name)} (");
            var lines = table.Select(ColumnLine).ToList();
            indexLookup.TryGetValue(table.Key, out var idx);
            if (idx != null)
            {
                foreach (var pk in idx.Where(r => B(r, "is_primary_key") || B(r, "is_unique_constraint"))
                             .GroupBy(r => S(r, "IndexName")))
                {
                    var first = pk.First();
                    var kind = B(first, "is_primary_key") ? "PRIMARY KEY" : "UNIQUE";
                    var clustered = S(first, "type_desc").Contains("CLUSTERED", StringComparison.OrdinalIgnoreCase)
                        && !S(first, "type_desc").Contains("NONCLUSTERED", StringComparison.OrdinalIgnoreCase)
                        ? "CLUSTERED" : "NONCLUSTERED";
                    var keys = string.Join(", ", pk.Where(r => I(r, "key_ordinal") > 0)
                        .Select(r => Q(S(r, "ColName")) + (B(r, "is_descending_key") ? " DESC" : "")));
                    lines.Add($"    CONSTRAINT {Q(S(first, "IndexName"))} {kind} {clustered} ({keys})");
                }
            }
            sb.AppendLine(string.Join(",\n", lines));
            sb.AppendLine(");");
            if (idx != null)
            {
                foreach (var ix in idx.Where(r => !B(r, "is_primary_key") && !B(r, "is_unique_constraint"))
                             .GroupBy(r => S(r, "IndexName")))
                {
                    var first = ix.First();
                    var unique = B(first, "is_unique") ? "UNIQUE " : "";
                    var clustered = S(first, "type_desc").StartsWith("CLUSTERED", StringComparison.OrdinalIgnoreCase)
                        ? "CLUSTERED" : "NONCLUSTERED";
                    var keys = string.Join(", ", ix.Where(r => I(r, "key_ordinal") > 0)
                        .Select(r => Q(S(r, "ColName")) + (B(r, "is_descending_key") ? " DESC" : "")));
                    var included = ix.Where(r => B(r, "is_included_column")).Select(r => Q(S(r, "ColName"))).ToList();
                    var filter = S(first, "filter_definition");
                    sb.AppendLine($"CREATE {unique}{clustered} INDEX {Q(S(first, "IndexName"))} ON {Q(schema)}.{Q(name)} ({keys})"
                        + (included.Count > 0 ? $" INCLUDE ({string.Join(", ", included)})" : "")
                        + (filter.Length > 0 ? $" WHERE {filter}" : "") + ";");
                }
            }
            await File.WriteAllTextAsync(Path.Combine(folder, Safe(table.Key) + ".sql"), sb.ToString());
            count++;
        }
        Log($"wrote {count} tables");
    }

    private async Task WriteChecks(SqlConnection live, string folder)
    {
        var rows = await Read(live, """
            SELECT s.name AS SchemaName, t.name AS TableName, cc.name AS CheckName, cc.definition
            FROM sys.check_constraints cc
            JOIN sys.tables t ON t.object_id = cc.parent_object_id
            JOIN sys.schemas s ON s.schema_id = t.schema_id
            WHERE cc.is_ms_shipped = 0
            """);
        Directory.CreateDirectory(folder);
        foreach (var row in rows)
        {
            var sql = $"ALTER TABLE {Q(S(row, "SchemaName"))}.{Q(S(row, "TableName"))} WITH NOCHECK ADD CONSTRAINT {Q(S(row, "CheckName"))} CHECK {S(row, "definition")};";
            await File.WriteAllTextAsync(Path.Combine(folder, Safe(S(row, "SchemaName") + "." + S(row, "CheckName")) + ".sql"), sql);
        }
        Log($"wrote {rows.Count} checks");
    }

    private async Task WriteForeignKeys(SqlConnection live, string folder)
    {
        var rows = await Read(live, """
            SELECT fk.name AS FkName,
                   OBJECT_SCHEMA_NAME(fk.parent_object_id) AS ParentSchema, OBJECT_NAME(fk.parent_object_id) AS ParentTable,
                   OBJECT_SCHEMA_NAME(fk.referenced_object_id) AS RefSchema, OBJECT_NAME(fk.referenced_object_id) AS RefTable,
                   fk.delete_referential_action_desc AS OnDelete, fk.update_referential_action_desc AS OnUpdate,
                   fkc.constraint_column_id, pc.name AS ParentCol, rc.name AS RefCol
            FROM sys.foreign_keys fk
            JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id = fk.object_id
            JOIN sys.columns pc ON pc.object_id = fkc.parent_object_id AND pc.column_id = fkc.parent_column_id
            JOIN sys.columns rc ON rc.object_id = fkc.referenced_object_id AND rc.column_id = fkc.referenced_column_id
            ORDER BY fk.name, fkc.constraint_column_id
            """);
        Directory.CreateDirectory(folder);
        var count = 0;
        foreach (var fk in rows.GroupBy(r => S(r, "FkName")))
        {
            var first = fk.First();
            var onDelete = ActionClause("DELETE", S(first, "OnDelete"));
            var onUpdate = ActionClause("UPDATE", S(first, "OnUpdate"));
            var sql = $"""
                ALTER TABLE {Q(S(first, "ParentSchema"))}.{Q(S(first, "ParentTable"))}
                WITH NOCHECK ADD CONSTRAINT {Q(fk.Key)} FOREIGN KEY ({string.Join(", ", fk.Select(r => Q(S(r, "ParentCol"))))})
                REFERENCES {Q(S(first, "RefSchema"))}.{Q(S(first, "RefTable"))} ({string.Join(", ", fk.Select(r => Q(S(r, "RefCol"))))})
                {onDelete} {onUpdate};
                """;
            await File.WriteAllTextAsync(Path.Combine(folder, Safe(fk.Key) + ".sql"), sql);
            count++;
        }
        Log($"wrote {count} foreign keys");
    }

    private async Task WriteModules(SqlConnection live, string folder, params string[] types)
    {
        var list = string.Join(",", types.Select(t => "'" + t + "'"));
        var rows = await Read(live, $"""
            SELECT s.name AS SchemaName, o.name AS ObjectName, m.definition
            FROM sys.objects o
            JOIN sys.schemas s ON s.schema_id = o.schema_id
            JOIN sys.sql_modules m ON m.object_id = o.object_id
            WHERE o.is_ms_shipped = 0 AND o.type IN ({list}) AND m.definition IS NOT NULL
            """);
        Directory.CreateDirectory(folder);
        foreach (var row in rows)
        {
            var sql = "SET ANSI_NULLS ON;\nSET QUOTED_IDENTIFIER ON;\nGO\n" + S(row, "definition");
            await File.WriteAllTextAsync(
                Path.Combine(folder, Safe(S(row, "SchemaName") + "." + S(row, "ObjectName")) + ".sql"), sql);
        }
        Log($"wrote {rows.Count} {string.Join("/", types)}");
    }

    private static string ColumnLine(Dictionary<string, object?> row)
    {
        var name = Q(S(row, "ColName"));
        if (row.ContainsKey("is_computed") && B(row, "is_computed"))
        {
            var persisted = B(row, "is_persisted") ? " PERSISTED" : "";
            var nullable = B(row, "is_nullable") ? "" : " NOT NULL";
            return $"    {name} AS {S(row, "ComputedDef")}{persisted}{nullable}";
        }
        var type = FormatType(S(row, "TypeNameSql"), Convert.ToInt16(row["max_length"]), Convert.ToByte(row["precision"]), Convert.ToByte(row["scale"]));
        var coll = S(row, "collation_name");
        if (coll.Length > 0 && type.Contains("char", StringComparison.OrdinalIgnoreCase))
            type += " COLLATE " + coll;
        var identity = row.ContainsKey("is_identity") && B(row, "is_identity")
            ? $" IDENTITY({I64(row, "Seed")}, {I64(row, "Increment")})" : "";
        var nullSql = B(row, "is_nullable") ? " NULL" : " NOT NULL";
        var def = S(row, "DefaultDef");
        var defSql = def.Length > 0 ? $" CONSTRAINT {Q(S(row, "DefaultName"))} DEFAULT {def}" : "";
        return $"    {name} {type}{identity}{nullSql}{defSql}";
    }

    private static string FormatType(string typeName, short maxLen, byte precision, byte scale)
    {
        switch (typeName.ToLowerInvariant())
        {
            case "varchar":
            case "char":
            case "varbinary":
            case "binary":
                return maxLen < 0 ? $"{typeName}(max)" : $"{typeName}({maxLen})";
            case "nvarchar":
            case "nchar":
                return maxLen < 0 ? $"{typeName}(max)" : $"{typeName}({maxLen / 2})";
            case "decimal":
            case "numeric":
                return $"{typeName}({precision},{scale})";
            case "datetime2":
            case "datetimeoffset":
            case "time":
                return $"{typeName}({scale})";
            case "float":
                return precision == 53 ? "float" : $"float({precision})";
            default:
                return typeName;
        }
    }

    private static string ActionClause(string verb, string action)
        => action is "NO_ACTION" or "" ? "" : $"ON {verb} {action.Replace('_', ' ')}";

    private async Task ApplyFolder(SqlConnection con, string folder, int passes, string databaseName, string kind)
    {
        if (!Directory.Exists(folder)) return;
        var pending = Directory.GetFiles(folder, "*.sql").ToList();
        var applied = 0;
        for (var pass = 1; pass <= passes && pending.Count > 0; pass++)
        {
            var still = new List<(string File, string Error)>();
            foreach (var file in pending)
            {
                var error = await ApplyScript(con, await File.ReadAllTextAsync(file));
                if (error == null) applied++;
                else still.Add((file, error));
            }
            if (pass == passes)
            {
                foreach (var row in still.Take(20))
                    Log($"apply fail {databaseName} {kind} {Path.GetFileName(row.File)}: {OneLine(row.Error)}");
                if (still.Count > 20)
                    Log($"apply fail {databaseName} {kind} {still.Count - 20} more");
            }
            pending = still.Select(s => s.File).ToList();
            Log($"applied {databaseName} {kind} pass {pass}: ok {applied}, left {pending.Count}");
        }
    }

    private static async Task<string?> ApplyScript(SqlConnection con, string script)
    {
        foreach (var batch in SplitGo(script))
        {
            try
            {
                await using var cmd = con.CreateCommand();
                cmd.CommandTimeout = 180;
                cmd.CommandText = batch;
                await cmd.ExecuteNonQueryAsync();
            }
            catch (SqlException ex) when (ex.Number is 2714 or 1913 or 1750 or 2705)
            {
            }
            catch (SqlException ex)
            {
                return ex.Message;
            }
        }
        return null;
    }

    private static async Task<List<Dictionary<string, object?>>> Read(SqlConnection con, string sql)
    {
        await using var cmd = con.CreateCommand();
        cmd.CommandText = sql;
        cmd.CommandTimeout = 600;
        var rows = new List<Dictionary<string, object?>>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < reader.FieldCount; i++)
                row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            rows.Add(row);
        }
        return rows;
    }

    private static IEnumerable<string> SplitGo(string script)
    {
        var sb = new StringBuilder();
        foreach (var raw in script.Split('\n'))
        {
            if (raw.Trim().Equals("GO", StringComparison.OrdinalIgnoreCase))
            {
                var batch = sb.ToString().Trim();
                if (batch.Length > 0) yield return batch;
                sb.Clear();
            }
            else sb.AppendLine(raw);
        }
        var last = sb.ToString().Trim();
        if (last.Length > 0) yield return last;
    }

    private static string Q(string name) => "[" + name.Replace("]", "]]") + "]";
    private static string S(Dictionary<string, object?> row, string key)
        => row.TryGetValue(key, out var value) && value != null ? Convert.ToString(value) ?? "" : "";
    private static bool B(Dictionary<string, object?> row, string key)
        => row.TryGetValue(key, out var value) && value is not null and not DBNull && Convert.ToBoolean(value);
    private static int I(Dictionary<string, object?> row, string key)
        => row.TryGetValue(key, out var value) && value != null ? Convert.ToInt32(value) : 0;
    private static long I64(Dictionary<string, object?> row, string key)
        => row.TryGetValue(key, out var value) && value != null ? Convert.ToInt64(value) : 1;
    private static string Safe(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name;
    }
    private static string OneLine(string text) => text.Replace('\r', ' ').Replace('\n', ' ').Trim();

    private static void Log(string line)
    {
        var text = DateTime.Now.ToString("HH:mm:ss") + " " + line;
        File.AppendAllText(LogFile, text + Environment.NewLine);
        File.WriteAllText(StatusFile, text);
    }

    private static string ReadStatus() => File.Exists(StatusFile) ? File.ReadAllText(StatusFile).Trim() : "";
}
