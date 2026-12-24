using System.Data;
using Microsoft.Data.SqlClient;

namespace POApprovalAPI.Services;

/// <summary>Helpers shared by the FIBC and small-bag despatch screens.</summary>
internal static class BagDespatchShared
{
    public const string AlreadyInvoiced = "Invoice Is already generated from this Packing List. You can't do any modification";

    /// <summary>Same test as the desktop forms: MappPackingList.PackingListNo LIKE '%list%'.</summary>
    public static async Task<bool> PackingListMappedAsync(SqlConnection connection, SqlTransaction? tx, string packingList, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(packingList)) return false;
        await using var cmd = new SqlCommand(
            "SELECT COUNT(*) FROM Despatch.dbo.MappPackingList WITH (NOLOCK) WHERE PackingListNo LIKE '%' + @p + '%'", connection, tx);
        cmd.Parameters.Add("@p", SqlDbType.VarChar, 100).Value = packingList.Trim();
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) > 0;
    }

    public static async Task Exec(SqlConnection connection, SqlTransaction? tx, string sql, CancellationToken ct, params (string Name, object? Value)[] parameters)
    {
        await using var cmd = new SqlCommand(sql, connection, tx);
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public static async Task<object?> Scalar(SqlConnection connection, SqlTransaction? tx, string sql, CancellationToken ct, params (string Name, object? Value)[] parameters)
    {
        await using var cmd = new SqlCommand(sql, connection, tx);
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        var found = await cmd.ExecuteScalarAsync(ct);
        return found == DBNull.Value ? null : found;
    }

    public static async Task<List<Dictionary<string, object?>>> Rows(SqlConnection connection, SqlTransaction? tx, string sql, CancellationToken ct, params (string Name, object? Value)[] parameters)
    {
        await using var cmd = new SqlCommand(sql, connection, tx) { CommandTimeout = 120 };
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        var rows = new List<Dictionary<string, object?>>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var row = new Dictionary<string, object?>();
            for (var i = 0; i < reader.FieldCount; i++)
            {
                var value = reader.IsDBNull(i) ? null : reader.GetValue(i);
                row[reader.GetName(i)] = value is DateTime when ? when.ToString("yyyy-MM-dd") : value is string text ? text.Trim() : value;
            }
            rows.Add(row);
        }
        return rows;
    }

    /// <summary>Removes one packing-list detail line for a despatch row that was deleted or replaced.</summary>
    public static Task RemovePackingLine(SqlConnection connection, SqlTransaction tx, string packingList, string item, decimal kg, CancellationToken ct)
        => Exec(connection, tx, """
            DELETE TOP (1) FROM TestPackingListLine
            WHERE PACKINGLISTNO = @pack AND Itemcode = @item AND ABS(ISNULL(Netwt, 0) - @wt) < 0.001
            """, ct, ("@pack", packingList), ("@item", item), ("@wt", kg));

    public static Task AddPackingLine(SqlConnection connection, SqlTransaction tx, string packingList, string item, decimal kg, CancellationToken ct)
        => Exec(connection, tx, "INSERT INTO TestPackingListLine (PACKINGLISTNO, Itemcode, Netwt) VALUES (@pack, @item, @wt)", ct,
            ("@pack", packingList), ("@item", item), ("@wt", kg));

    public static string Need(string? value, string label)
    {
        var text = (value ?? "").Trim();
        if (text.Length == 0) throw new ArgumentException(label + " is required.");
        return text;
    }

    public static decimal Num(string? value) => decimal.TryParse(value, out var n) ? n : 0;

    public static decimal Dec(object? value) => value == null ? 0 : Convert.ToDecimal(value);

    public static string Str(object? value) => value == null ? "" : $"{value}".Trim();
}
