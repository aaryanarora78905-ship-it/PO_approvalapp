using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Hosting;

namespace POApprovalAPI.Services;

/// <summary>
/// Development only. Reads the live server so a local test instance can be built
/// with the same schema and no factory history.
/// </summary>
public class TestInstanceService
{
    private readonly DatabaseService _database;
    private readonly IHostEnvironment _env;

    public static readonly string[] SourceDatabases = { "MaterialProcessing", "Despatch" };

    public TestInstanceService(DatabaseService database, IHostEnvironment env)
    {
        _database = database;
        _env = env;
    }

    private void EnsureDevelopment()
    {
        if (!_env.IsDevelopment())
            throw new InvalidOperationException("Test instance tools are only available in Development.");
    }

    public async Task<object> SurveyAsync(CancellationToken ct = default)
    {
        EnsureDevelopment();
        await using var con = _database.CreateConnection();

        var server = await ReadRowsAsync(con, """
            SELECT CAST(SERVERPROPERTY('ProductVersion') AS varchar(50)) AS Version,
                   CAST(SERVERPROPERTY('Edition') AS varchar(100)) AS Edition,
                   CAST(SERVERPROPERTY('Collation') AS varchar(100)) AS Collation
            """, ct);

        var dbSizes = await ReadRowsAsync(con, """
            SELECT d.name, d.compatibility_level, d.collation_name,
                   CAST(SUM(CASE WHEN f.type = 0 THEN f.size END) * 8.0 / 1024 AS decimal(18,1)) AS DataMb,
                   CAST(SUM(CASE WHEN f.type = 1 THEN f.size END) * 8.0 / 1024 AS decimal(18,1)) AS LogMb
            FROM sys.databases d
            JOIN sys.master_files f ON f.database_id = d.database_id
            WHERE d.name IN ('MaterialProcessing', 'Despatch', 'production', 'loginentry')
            GROUP BY d.name, d.compatibility_level, d.collation_name
            """, ct);

        var perDb = new Dictionary<string, object>();
        foreach (var db in SourceDatabases)
        {
            con.ChangeDatabase(db);
            var counts = await ReadRowsAsync(con, """
                SELECT
                  (SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped = 0) AS Tables,
                  (SELECT COUNT(*) FROM sys.views WHERE is_ms_shipped = 0) AS Views,
                  (SELECT COUNT(*) FROM sys.procedures WHERE is_ms_shipped = 0) AS Procs,
                  (SELECT COUNT(*) FROM sys.objects WHERE type IN ('FN','IF','TF') AND is_ms_shipped = 0) AS Functions,
                  (SELECT COUNT(*) FROM sys.triggers WHERE parent_class = 1 AND is_ms_shipped = 0) AS TableTriggers,
                  (SELECT COUNT(*) FROM sys.table_types WHERE is_user_defined = 1) AS TableTypes,
                  (SELECT COUNT(*) FROM sys.types WHERE is_user_defined = 1 AND is_table_type = 0) AS AliasTypes,
                  (SELECT COUNT(*) FROM sys.synonyms) AS Synonyms,
                  (SELECT COUNT(*) FROM sys.sequences) AS Sequences,
                  (SELECT COUNT(*) FROM sys.schemas WHERE schema_id BETWEEN 5 AND 16383) AS ExtraSchemas,
                  (SELECT COUNT(*) FROM sys.assemblies WHERE is_user_defined = 1) AS ClrAssemblies
                """, ct);

            var crossDb = await ReadRowsAsync(con, """
                SELECT ISNULL(referenced_server_name, '') AS ServerName,
                       referenced_database_name AS DatabaseName,
                       COUNT(DISTINCT referencing_id) AS ReferencingObjects
                FROM sys.sql_expression_dependencies
                WHERE referenced_database_name IS NOT NULL
                GROUP BY referenced_server_name, referenced_database_name
                ORDER BY COUNT(DISTINCT referencing_id) DESC
                """, ct);

            var rowBands = await ReadRowsAsync(con, """
                WITH r AS (
                    SELECT t.object_id, SUM(p.rows) AS Rows
                    FROM sys.tables t
                    JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1)
                    WHERE t.is_ms_shipped = 0
                    GROUP BY t.object_id
                )
                SELECT Band, COUNT(*) AS Tables, SUM(Rows) AS Rows
                FROM (
                    SELECT Rows,
                        CASE WHEN Rows = 0 THEN '0'
                             WHEN Rows <= 1000 THEN '1-1k'
                             WHEN Rows <= 10000 THEN '1k-10k'
                             WHEN Rows <= 100000 THEN '10k-100k'
                             WHEN Rows <= 1000000 THEN '100k-1M'
                             ELSE '>1M' END AS Band
                    FROM r
                ) x
                GROUP BY Band
                ORDER BY MIN(Rows)
                """, ct);

            var largest = await ReadRowsAsync(con, """
                SELECT TOP (30) s.name + '.' + t.name AS TableName, SUM(p.rows) AS Rows,
                       CAST(SUM(a.total_pages) * 8.0 / 1024 AS decimal(18,1)) AS Mb
                FROM sys.tables t
                JOIN sys.schemas s ON s.schema_id = t.schema_id
                JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1)
                JOIN sys.allocation_units a ON a.container_id = p.partition_id
                WHERE t.is_ms_shipped = 0
                GROUP BY s.name, t.name
                ORDER BY SUM(a.total_pages) DESC
                """, ct);

            perDb[db] = new { counts, crossDb, rowBands, largest };
        }

        return new { server, dbSizes, perDb };
    }

    private static async Task<List<Dictionary<string, object?>>> ReadRowsAsync(SqlConnection con, string sql, CancellationToken ct)
    {
        await using var cmd = con.CreateCommand();
        cmd.CommandText = sql;
        cmd.CommandTimeout = 300;
        var rows = new List<Dictionary<string, object?>>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < reader.FieldCount; i++)
                row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            rows.Add(row);
        }
        return rows;
    }
}
