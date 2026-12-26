using System.Data;
using Microsoft.Data.SqlClient;

namespace POApprovalAPI.Services;

/// <summary>
/// Bobbin Godown to Loom Godown turns tape into Loom WIP, the same way a roll
/// sent to FIBC Bag Godown becomes FIBC WIP. Loom and needle then consume Loom WIP.
/// </summary>
internal static class LoomWip
{
    internal const string ItemName = "Loom WIP";
    internal const string Godown = "Loom Godown";
    internal const string Plant = "Loom Plant";

    /// <summary>
    /// Loom WIP runs only on the SQLTEST API listening on port 6004.
    /// Live keeps the original bobbin stock flow.
    /// </summary>
    internal static bool Enabled { get; private set; }

    private static readonly string[] LiveHosts =
    {
        "103.240.33.122",
        "180.211.107.118",
    };

    internal static void Configure(string? connection, string? urls)
    {
        var testPort = !string.IsNullOrWhiteSpace(urls)
            && urls.Contains("6004", StringComparison.OrdinalIgnoreCase);
        Enabled = IsTestTarget(connection) && testPort;
    }

    /// <summary>
    /// Live ERP hosts and any connection that is not .\SQLTEST are refused,
    /// even if the process is listening on 6004.
    /// </summary>
    internal static bool IsTestTarget(string? connection)
    {
        if (string.IsNullOrWhiteSpace(connection))
            return false;
        if (ContainsLiveHost(connection))
            return false;
        return connection.Contains("SQLTEST", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool ContainsLiveHost(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;
        foreach (var host in LiveHosts)
        {
            if (value.Contains(host, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    internal static void AssertTestConnection(SqlConnection connection)
    {
        var dataSource = connection.DataSource ?? "";
        var connectionString = connection.ConnectionString ?? "";
        var testConnection = IsTestTarget(dataSource) || IsTestTarget(connectionString);
        if (!Enabled || ContainsLiveHost(dataSource) || ContainsLiveHost(connectionString) || !testConnection)
            throw new InvalidOperationException("Loom WIP is only used on the test API.");
    }

    internal static bool IsLoomWipRow(string? itemName, string? itemCode = null)
        => string.Equals(itemName?.Trim(), ItemName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Live ERP must not keep a Loom WIP item for any company.
    /// SQLTEST is left alone.
    /// </summary>
    internal static async Task PurgeLiveAsync(SqlConnection connection, CancellationToken ct)
    {
        if (Enabled)
            return;
        var dataSource = connection.DataSource ?? "";
        var connectionString = connection.ConnectionString ?? "";
        if (!ContainsLiveHost(dataSource) && !ContainsLiveHost(connectionString))
            return;

        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        try
        {
            await ExecAsync(connection, tx, """
                DELETE FROM WareHouse WHERE ItemName = @n
                """, ct, ("@n", ItemName));
            await ExecAsync(connection, tx, """
                DELETE FROM Item WHERE ItemName = @n
                """, ct, ("@n", ItemName));
            await ExecAsync(connection, tx, """
                IF OBJECT_ID('dbo.itemcodes', 'U') IS NOT NULL
                    DELETE FROM itemcodes WHERE ItemName = @n
                """, ct, ("@n", ItemName));
            await ExecAsync(connection, tx, """
                DELETE FROM WarehouseStoreinwards WHERE itemname = @n
                """, ct, ("@n", ItemName));
            await ExecAsync(connection, tx, """
                DELETE FROM WarehouseStoreoutwards WHERE itemname = @n
                """, ct, ("@n", ItemName));
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    internal static async Task<(string Code, string Name)> EnsureItemAsync(
        SqlConnection connection, SqlTransaction? tx, string company, CancellationToken ct)
    {
        if (!Enabled)
            throw new InvalidOperationException("Loom WIP is only used on the test API.");
        AssertTestConnection(connection);
        var existing = await FindItemAsync(connection, tx, company, ct);
        if (existing.Code.Length > 0)
        {
            await EnsureWarehouseAsync(connection, tx, company, existing.Code, ct);
            return existing;
        }

        var code = await NextCodeAsync(connection, tx, company, ct);
        await using (var ins = new SqlCommand("""
            INSERT INTO Item (ItemCode, ItemName, GroupName, Deptt, Unit, StkInHand, OpeningStock, CompanyName, SubGroupName, fromdate)
            VALUES (@ic, @n, @n, 'SF', 'Kgs', 0, 0, @co, @n, '2020-04-01')
            """, connection, tx))
        {
            ins.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = code;
            ins.Parameters.Add("@n", SqlDbType.VarChar, 600).Value = ItemName;
            ins.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            await ins.ExecuteNonQueryAsync(ct);
        }

        await using (var codes = new SqlCommand("""
            IF OBJECT_ID('dbo.itemcodes', 'U') IS NOT NULL
               AND NOT EXISTS (SELECT 1 FROM itemcodes WHERE ItemCode = @ic)
                INSERT INTO itemcodes (ItemCode, ItemName) VALUES (@ic, @n)
            """, connection, tx))
        {
            codes.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = code;
            codes.Parameters.Add("@n", SqlDbType.VarChar, 600).Value = ItemName;
            await codes.ExecuteNonQueryAsync(ct);
        }

        await EnsureWarehouseAsync(connection, tx, company, code, ct);
        return (code, ItemName);
    }

    /// <summary>
    /// Tape still sitting in Loom Godown under its own item code becomes Loom WIP.
    /// The tape leaves as loom consumption and Loom WIP arrives from Loom Plant,
    /// so the stock report sees both sides.
    /// </summary>
    internal static async Task ConvertLooseTapeAsync(
        SqlConnection connection, SqlTransaction tx, string company, DateTime onDate, CancellationToken ct)
    {
        if (!Enabled) return;
        AssertTestConnection(connection);
        var wip = await EnsureItemAsync(connection, tx, company, ct);
        var loose = new List<(string Code, string Name, decimal Qty)>();
        await using (var cmd = new SqlCommand("""
            SELECT w.ItemCode, w.ItemName, CAST(ROUND(ISNULL(w.StkInHand, 0), 3) AS decimal(18,3))
            FROM WareHouse w
            INNER JOIN Item i ON i.ItemCode = w.ItemCode AND i.CompanyName = w.CompanyName
            WHERE w.CompanyName = @co AND w.WareHouseName = @wh
              AND ROUND(ISNULL(w.StkInHand, 0), 3) > 0
              AND w.ItemName <> @wip
              AND ISNULL(i.Deptt, '') = 'SF'
              AND (
                    ISNULL(i.SubGroupName, '') = 'Tape Stock'
                    OR w.ItemName LIKE '%Tape%'
                    OR w.ItemName LIKE '%Yarn%'
                    OR w.ItemName LIKE '%Conduct%'
                  )
              AND w.ItemName NOT LIKE '%Wast%'
            """, connection, tx))
        {
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            cmd.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = Godown;
            cmd.Parameters.Add("@wip", SqlDbType.VarChar, 600).Value = ItemName;
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                loose.Add((reader.GetString(0).Trim(), reader.GetString(1).Trim(), reader.GetDecimal(2)));
        }

        foreach (var tape in loose)
        {
            var moveDate = await ArrivalDateAsync(connection, tx, company, tape.Code, onDate, ct);
            if (await ExecAsync(connection, tx, """
                UPDATE WareHouse SET StkInHand = ROUND(ISNULL(StkInHand, 0) - @q, 2)
                WHERE CompanyName = @co AND WareHouseName = @wh AND ItemCode = @ic
                  AND ROUND(ISNULL(StkInHand, 0) - @q, 2) >= -0.0005
                """, ct, ("@q", tape.Qty), ("@co", company), ("@wh", Godown), ("@ic", tape.Code)) != 1)
                throw new InvalidOperationException($"{tape.Name} in {Godown} does not have enough stock for this conversion.");
            await ExecAsync(connection, tx, """
                UPDATE WareHouse SET StkInHand = ROUND(ISNULL(StkInHand, 0) + @q, 2)
                WHERE CompanyName = @co AND WareHouseName = @wh AND ItemCode = @ic
                """, ct, ("@q", tape.Qty), ("@co", company), ("@wh", Godown), ("@ic", wip.Code));
            await ExecAsync(connection, tx, """
                INSERT INTO WarehouseStoreoutwards (itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
                VALUES (@ic, @n, @q, 0, @d, @co, @wh, 'Loom')
                """, ct, ("@ic", tape.Code), ("@n", tape.Name), ("@q", tape.Qty), ("@d", moveDate), ("@co", company), ("@wh", Godown));
            await ExecAsync(connection, tx, """
                INSERT INTO WarehouseStoreinwards (Itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
                VALUES (@ic, @n, @q, 0, @d, @co, @plant, @wh)
                """, ct, ("@ic", wip.Code), ("@n", wip.Name), ("@q", tape.Qty), ("@d", moveDate), ("@co", company), ("@plant", Plant), ("@wh", Godown));
        }
    }

    internal static async Task<(string Code, string Name, decimal Stock)> OnHandAsync(
        SqlConnection connection, SqlTransaction tx, string company, CancellationToken ct)
    {
        var wip = await EnsureItemAsync(connection, tx, company, ct);
        await using var cmd = new SqlCommand("""
            SELECT CAST(ROUND(ISNULL(SUM(StkInHand), 0), 2) AS decimal(18,2))
            FROM WareHouse WITH (UPDLOCK, HOLDLOCK)
            WHERE CompanyName = @co AND WareHouseName = @wh AND ItemCode = @ic
            """, connection, tx);
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = Godown;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = wip.Code;
        var stock = Convert.ToDecimal(await cmd.ExecuteScalarAsync(ct) ?? 0);
        return (wip.Code, wip.Name, stock);
    }

    internal static bool IsLoomWip(string? itemName, string? itemCode, string wipCode)
        => string.Equals(itemName?.Trim(), ItemName, StringComparison.OrdinalIgnoreCase)
           || string.Equals(itemCode?.Trim(), wipCode, StringComparison.OrdinalIgnoreCase);

    private static async Task<(string Code, string Name)> FindItemAsync(
        SqlConnection connection, SqlTransaction? tx, string company, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT TOP 1 ItemCode, ItemName FROM Item
            WHERE CompanyName = @co AND ItemName = @n AND Todate IS NULL
            ORDER BY fromdate DESC
            """, connection, tx);
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@n", SqlDbType.VarChar, 600).Value = ItemName;
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return ("", "");
        return (reader.GetString(0).Trim(), reader.GetString(1).Trim());
    }

    private static async Task<string> NextCodeAsync(
        SqlConnection connection, SqlTransaction? tx, string company, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT ISNULL(MAX(TRY_CAST(SUBSTRING(ItemCode, 4, 10) AS int)), 0)
            FROM Item WHERE CompanyName = @co AND ItemCode LIKE 'FIG%'
            """, connection, tx);
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        var next = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct) ?? 0) + 1;
        return "FIG" + next.ToString("00000");
    }

    private static async Task EnsureWarehouseAsync(
        SqlConnection connection, SqlTransaction? tx, string company, string code, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            IF NOT EXISTS (
                SELECT 1 FROM WareHouse
                WHERE CompanyName = @co AND WareHouseName = @wh AND ItemCode = @ic)
            INSERT INTO WareHouse (ItemCode, ItemName, GroupName, Deptt, Unit, StkInHand, OpeningStock, CompanyName, SubGroupName, WareHouseName)
            SELECT ItemCode, ItemName, GroupName, Deptt, Unit, 0, 0, CompanyName, SubGroupName, @wh
            FROM Item WHERE ItemCode = @ic AND CompanyName = @co
            """, connection, tx);
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = Godown;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = code;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<DateTime> ArrivalDateAsync(
        SqlConnection connection, SqlTransaction tx, string company, string itemCode, DateTime fallback, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT MAX(CAST(sysdate AS date))
            FROM WarehouseStoreinwards
            WHERE companyname = @co AND itemcode = @ic AND towarehouse = @wh
            """, connection, tx);
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
        cmd.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = Godown;
        var found = await cmd.ExecuteScalarAsync(ct);
        if (found == null || found == DBNull.Value) return fallback.Date;
        var arrived = Convert.ToDateTime(found).Date;
        return arrived > DateTime.Today ? DateTime.Today : arrived;
    }

    private static async Task<int> ExecAsync(
        SqlConnection connection, SqlTransaction tx, string sql, CancellationToken ct,
        params (string Name, object Value)[] parameters)
    {
        await using var cmd = new SqlCommand(sql, connection, tx);
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        return await cmd.ExecuteNonQueryAsync(ct);
    }
}
