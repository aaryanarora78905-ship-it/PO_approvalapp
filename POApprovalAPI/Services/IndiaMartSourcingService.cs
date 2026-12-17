using Dapper;
using POApprovalAPI.Models;

namespace POApprovalAPI.Services;

public sealed class IndiaMartSourcingService
{
    private readonly DatabaseService _database;

    public IndiaMartSourcingService(DatabaseService database)
    {
        _database = database;
    }

    public async Task<IReadOnlyList<IndiaMartIndentSearchRow>> SearchIndentsAsync(string? query, CancellationToken ct)
    {
        var q = (query ?? "").Trim();
        using var connection = _database.CreateConnection();

        const string sql = """
            SELECT TOP 40
                sd.Expr1 AS IndentNo,
                MAX(sd.sysDate) AS IndentDate,
                MAX(NULLIF(LTRIM(RTRIM(sd.CompanyName)), N'')) AS CompanyName,
                COUNT(*) AS LineCount
            FROM dbo.Vw_StoreDeptt sd WITH (NOLOCK)
            WHERE (
                @q = N''
                OR sd.Expr1 LIKE @like
                OR sd.itemcode LIKE @like
                OR sd.itemdesc LIKE @like
                OR sd.CompanyName LIKE @like
            )
            GROUP BY sd.Expr1
            ORDER BY MAX(sd.sysDate) DESC
            """;

        var like = $"%{q}%";
        var rows = await connection.QueryAsync<IndiaMartIndentSearchRow>(
            new CommandDefinition(sql, new { q, like }, cancellationToken: ct, commandTimeout: 30));
        return rows.AsList();
    }

    public async Task<IReadOnlyList<IndiaMartIndentLineRow>> GetIndentLinesAsync(string indentNo, CancellationToken ct)
    {
        var key = indentNo.Trim();
        using var connection = _database.CreateConnection();

        const string sql = """
            SELECT
                sd.Expr1 AS IndentNo,
                sd.code AS IndentSubCode,
                sd.itemcode AS ItemCode,
                sd.itemdesc AS ItemDesc,
                CAST(sd.Qty AS decimal(18, 3)) AS Qty,
                sd.Unit,
                sd.Purpose,
                sd.CompanyName
            FROM dbo.Vw_StoreDeptt sd WITH (NOLOCK)
            WHERE sd.Expr1 = @indentNo
            ORDER BY sd.code
            """;

        var rows = await connection.QueryAsync<IndiaMartIndentLineRow>(
            new CommandDefinition(sql, new { indentNo = key }, cancellationToken: ct, commandTimeout: 30));
        return rows.AsList();
    }

    public static string SuggestProductName(string? itemDesc)
    {
        var text = (itemDesc ?? "").Trim();
        if (text.Length == 0) return "Industrial material";
        if (text.Length <= 80) return text;
        return text[..80].TrimEnd() + "…";
    }

    public static string MapErpUnitToIndiaMart(string? unit)
    {
        var u = (unit ?? "").Trim().ToUpperInvariant();
        return u switch
        {
            "MTR" or "METER" or "METERS" => "meter",
            "PCS" or "PC" or "PIECE" or "PIECES" => "Piece",
            "ROLL" or "ROLLS" => "Roll",
            "KG" or "KGS" or "KILOGRAM" => "Kgs",
            "NOS" or "NO" => "Piece",
            _ when u.Length > 0 => unit!.Trim(),
            _ => "Piece"
        };
    }
}