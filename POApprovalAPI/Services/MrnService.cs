using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Caching.Memory;
using POApprovalAPI.Models;

namespace POApprovalAPI.Services;

/// <summary>
/// MRN helpers aligned with MRNGodown_Fixes (godown on StoreInwardsPayment, MRNLineGodown per line).
/// </summary>
public class MrnService
{
    private const string DefaultGodown = "Store Department";

    private static async Task WriteGodownMoveAsync(
        SqlConnection connection,
        SqlTransaction tx,
        string company,
        string itemCode,
        decimal qty,
        string fromGodown,
        string toGodown,
        CancellationToken ct)
    {
        var name = itemCode;
        await using (var look = connection.CreateCommand())
        {
            look.Transaction = tx;
            look.CommandText = "SELECT TOP 1 ItemName FROM item WITH (NOLOCK) WHERE CompanyName = @co AND ItemCode = @ic";
            look.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            look.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
            var found = await look.ExecuteScalarAsync(ct);
            if (found != null && found != DBNull.Value && $"{found}".Trim().Length > 0)
                name = $"{found}".Trim();
        }

        var movedOn = DateTime.Today;
        await using (var outward = connection.CreateCommand())
        {
            outward.Transaction = tx;
            outward.CommandText = @"
INSERT INTO WarehouseStoreoutwards (itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
VALUES (@ic, @name, @qty, 0, @dt, @co, @from, @to)";
            outward.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
            outward.Parameters.Add("@name", SqlDbType.VarChar, 600).Value = name;
            outward.Parameters.Add("@qty", SqlDbType.Float).Value = (double)qty;
            outward.Parameters.Add("@dt", SqlDbType.DateTime).Value = movedOn;
            outward.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            outward.Parameters.Add("@from", SqlDbType.VarChar, 100).Value = fromGodown;
            outward.Parameters.Add("@to", SqlDbType.VarChar, 100).Value = toGodown;
            await outward.ExecuteNonQueryAsync(ct);
        }

        await using var inward = connection.CreateCommand();
        inward.Transaction = tx;
        inward.CommandText = @"
INSERT INTO WarehouseStoreinwards (Itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
VALUES (@ic, @name, @qty, 0, @dt, @co, @from, @to)";
        inward.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
        inward.Parameters.Add("@name", SqlDbType.VarChar, 600).Value = name;
        inward.Parameters.Add("@qty", SqlDbType.Float).Value = (double)qty;
        inward.Parameters.Add("@dt", SqlDbType.DateTime).Value = movedOn;
        inward.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        inward.Parameters.Add("@from", SqlDbType.VarChar, 100).Value = fromGodown;
        inward.Parameters.Add("@to", SqlDbType.VarChar, 100).Value = toGodown;
        await inward.ExecuteNonQueryAsync(ct);
    }
    private static readonly TimeSpan GodownCacheTtl = TimeSpan.FromMinutes(15);
    private readonly DatabaseService _database;
    private readonly IMemoryCache _cache;

    public MrnService(DatabaseService database, IMemoryCache cache)
    {
        _database = database;
        _cache = cache;
    }

    public async Task<IReadOnlyList<string>> GetGodownsAsync(string companyName, CancellationToken ct = default)
    {
        var company = (companyName ?? "").Trim();
        if (company.Length == 0)
            throw new ArgumentException("Company is required.");

        var key = "mrn-godowns:" + company;
        return await _cache.GetOrCreateAsync(key, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = GodownCacheTtl;
            var list = new List<string> { DefaultGodown };
            await using var connection = _database.CreateConnection();
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = @"
SELECT warehousename FROM WareHouseMaster WITH (NOLOCK)
WHERE companyname = @co AND ISNULL(warehousename, '') <> ''
ORDER BY warehousename";
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var name = reader.GetString(0).Trim();
                if (name.Length > 0 && !list.Contains(name, StringComparer.OrdinalIgnoreCase))
                    list.Add(name);
            }
            return (IReadOnlyList<string>)list;
        }) ?? new List<string> { DefaultGodown };
    }

    public async Task<MrnSearchResponse> SearchAsync(MrnSearchRequest request, CancellationToken ct = default)
    {
        var company = (request.CompanyName ?? "").Trim();
        if (company.Length == 0)
            throw new ArgumentException("Company is required.");
        var page = Math.Max(0, request.Page);
        var size = Math.Clamp(request.PageSize, 1, 100);
        var q = (request.Query ?? "").Trim();
        var pattern = q.Length > 0 ? "%" + q + "%" : null;

        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandTimeout = 60;
        cmd.CommandText = @"
SELECT SrNo, SysDate, PartyName, MrNo, GodownName
FROM (
    SELECT v.SrNo,
           MAX(v.Sysdate) AS SysDate,
           MAX(v.PartyName) AS PartyName,
           MAX(v.Mrno) AS MrNo,
           MAX(ISNULL(NULLIF(RTRIM(p.GodownName), ''), @defGodown)) AS GodownName,
           ROW_NUMBER() OVER (ORDER BY MAX(v.Sysdate) DESC, v.SrNo DESC) AS rn
    FROM Vw_StoreInwards v WITH (NOLOCK)
    LEFT JOIN StoreInwardsPayment p WITH (NOLOCK) ON p.SrNo = v.SrNo
    WHERE v.CompanyName = @co
      AND ISNULL(v.Cancel, '') <> 'Cancelled'
      AND (@pat IS NULL OR v.SrNo LIKE @pat OR v.PartyName LIKE @pat OR v.Mrno LIKE @pat)
    GROUP BY v.SrNo
) x
WHERE rn > @skip AND rn <= @skip + @take
ORDER BY rn";
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@defGodown", SqlDbType.VarChar, 100).Value = DefaultGodown;
        cmd.Parameters.Add("@pat", SqlDbType.VarChar, 80).Value = (object?)pattern ?? DBNull.Value;
        cmd.Parameters.Add("@skip", SqlDbType.Int).Value = page * size;
        cmd.Parameters.Add("@take", SqlDbType.Int).Value = size;

        var rows = new List<MrnSearchRow>();
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                rows.Add(new MrnSearchRow
                {
                    SrNo = reader.GetString(0).Trim(),
                    SysDate = reader.IsDBNull(1) ? null : reader.GetDateTime(1),
                    PartyName = reader.IsDBNull(2) ? "" : reader.GetString(2).Trim(),
                    MrNo = reader.IsDBNull(3) ? "" : reader.GetString(3).Trim(),
                    GodownName = reader.IsDBNull(4) ? DefaultGodown : reader.GetString(4).Trim(),
                });
            }
        }

        return new MrnSearchResponse
        {
            Rows = rows,
            Page = page,
            PageSize = size,
            HasMore = rows.Count >= size,
        };
    }

    public async Task<MrnHeaderDto?> GetBySrNoAsync(string srNo, string? loadMode = null, CancellationToken ct = default)
    {
        var sr = (srNo ?? "").Trim();
        if (sr.Length == 0)
            throw new ArgumentException("MRN / inward number is required.");

        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandTimeout = 90;
        var poFilter = NormalizeLoadMode(loadMode) switch
        {
            "withoutpo" => "AND v.PONo = 'No PO'",
            _ => "AND v.PONo <> 'No PO'",
        };

        cmd.CommandText = $@"
SELECT v.SrNo, v.CompanyName, v.PartyName, v.Sysdate, v.Mrno, v.BillNo, v.ChallanNo, v.Deptt,
       v.ReportType, v.Remarks, v.ItemCode, v.ItemName, v.Unit, v.OrderQty, v.PendingQty,
       v.ChallanQty, v.RecdQty, v.AcceptedQty, v.PONo, v.IndentSubCode, v.NetWt
FROM Vw_StoreInwards v WITH (NOLOCK)
WHERE v.SrNo = @sr {poFilter}
ORDER BY v.ItemCode";
        cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;

        MrnHeaderDto? header = null;
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                if (header == null)
                {
                    header = new MrnHeaderDto
                    {
                        SrNo = reader.GetString(0).Trim(),
                        CompanyName = reader.GetString(1).Trim(),
                        PartyName = reader.GetString(2).Trim(),
                        SysDate = reader.IsDBNull(3) ? null : reader.GetDateTime(3),
                        MrNo = reader.IsDBNull(4) ? "" : reader.GetString(4).Trim(),
                        BillNo = reader.IsDBNull(5) ? "" : reader.GetString(5).Trim(),
                        ChallanNo = reader.IsDBNull(6) ? "" : reader.GetString(6).Trim(),
                        Deptt = reader.IsDBNull(7) ? "" : reader.GetString(7).Trim(),
                        ReportType = reader.IsDBNull(8) ? "" : reader.GetString(8).Trim(),
                        Remarks = reader.IsDBNull(9) ? null : reader.GetString(9).Trim(),
                        GodownLocked = false,
                    };
                }

                header.Lines.Add(new MrnLineDto
                {
                    ItemCode = reader.IsDBNull(10) ? "" : reader.GetString(10).Trim(),
                    ItemName = reader.IsDBNull(11) ? "" : reader.GetString(11).Trim(),
                    Unit = reader.IsDBNull(12) ? "" : reader.GetString(12).Trim(),
                    OrderQty = Dec(reader, 13),
                    PendingQty = Dec(reader, 14),
                    ChallanQty = Dec(reader, 15),
                    RecdQty = Dec(reader, 16),
                    AcceptedQty = Dec(reader, 17),
                    PoNo = reader.IsDBNull(18) ? "" : reader.GetString(18).Trim(),
                    IndentSubCode = reader.IsDBNull(19) ? "" : reader.GetString(19).Trim(),
                    NetWt = Dec(reader, 20),
                });
            }
        }

        if (header == null)
            return null;

        await using var cmdG = connection.CreateCommand();
        cmdG.CommandText = "SELECT ISNULL(GodownName, '') FROM StoreInwardsPayment WITH (NOLOCK) WHERE SrNo = @sr";
        cmdG.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
        var godown = await cmdG.ExecuteScalarAsync(ct);
        header.GodownName = godown == null || godown == DBNull.Value || $"{godown}".Trim().Length == 0
            ? DefaultGodown
            : $"{godown}".Trim();

        var lineGodowns = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await using (var cmdL = connection.CreateCommand())
        {
            cmdL.CommandText = @"
SELECT ItemCode, IndentSubCode, GodownName
FROM MRNLineGodown WITH (NOLOCK)
WHERE SrNo = @sr";
            cmdL.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
            await using var reader = await cmdL.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var k = $"{reader.GetString(0).Trim()}|{reader.GetString(1).Trim()}";
                lineGodowns[k] = reader.GetString(2).Trim();
            }
        }

        foreach (var line in header.Lines)
        {
            var k = $"{line.ItemCode}|{line.IndentSubCode}";
            if (lineGodowns.TryGetValue(k, out var g))
                line.LineGodown = g;
        }

        header.GodownLocked = await IsAccountingPostedAsync(connection, header.SrNo, header.CompanyName, ct);
        return header;
    }

    public async Task<MrnGodownSaveResponse> SaveGodownsAsync(string srNo, MrnGodownSaveRequest request, CancellationToken ct = default)
    {
        var sr = (srNo ?? "").Trim();
        if (sr.Length == 0)
            throw new ArgumentException("MRN number is required.");
        if (!request.ConfirmStockMove)
            return new MrnGodownSaveResponse { Success = false, Message = "Set confirmStockMove to apply warehouse changes." };

        await using var connection = _database.CreateConnection();
        await connection.OpenAsync(ct);

        if (await IsCancelledAsync(connection, sr, ct))
            return new MrnGodownSaveResponse { Success = false, Message = "This MRN is cancelled." };

        string company = "";
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"SELECT TOP 1 CompanyName FROM Vw_StoreInwards WITH (NOLOCK) WHERE SrNo = @sr";
            cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
            var o = await cmd.ExecuteScalarAsync(ct);
            if (o == null || o == DBNull.Value)
                return new MrnGodownSaveResponse { Success = false, Message = "MRN not found." };
            company = $"{o}".Trim();
        }

        if (await IsAccountingPostedAsync(connection, sr, company, ct))
            return new MrnGodownSaveResponse { Success = false, Message = "Accounting entry exists; godown cannot be changed." };

        var lineMap = request.Lines
            .Where(l => !string.IsNullOrWhiteSpace(l.ItemCode))
            .GroupBy(l => $"{l.ItemCode.Trim()}|{(l.IndentSubCode ?? "").Trim()}", StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase);

        var dbLines = new List<(string ItemCode, string SubCode, string Unit, double Accepted, string OldGodown)>();
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"
SELECT ItemCode, IndentSubCode, Unit, AcceptedQty
FROM Vw_StoreInwards WITH (NOLOCK) WHERE SrNo = @sr";
            cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var ic = r.GetString(0).Trim();
                var sub = r.IsDBNull(1) ? "" : r.GetString(1).Trim();
                var unit = r.IsDBNull(2) ? "" : r.GetString(2).Trim();
                var acc = r.IsDBNull(3) ? 0 : Convert.ToDouble(r.GetValue(3));
                dbLines.Add((ic, sub, unit, acc, ""));
            }
        }

        var headerGodown = DefaultGodown;
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "SELECT ISNULL(GodownName, '') FROM StoreInwardsPayment WITH (NOLOCK) WHERE SrNo = @sr";
            cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
            var o = await cmd.ExecuteScalarAsync(ct);
            if (o != null && o != DBNull.Value && $"{o}".Trim().Length > 0)
                headerGodown = $"{o}".Trim();
        }

        var lineGodowns = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"SELECT ItemCode, IndentSubCode, GodownName FROM MRNLineGodown WITH (NOLOCK) WHERE SrNo = @sr";
            cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                lineGodowns[$"{r.GetString(0).Trim()}|{r.GetString(1).Trim()}"] = r.GetString(2).Trim();
        }

        for (var i = 0; i < dbLines.Count; i++)
        {
            var row = dbLines[i];
            var key = $"{row.ItemCode}|{row.SubCode}";
            var oldG = lineGodowns.TryGetValue(key, out var lg) ? lg : headerGodown;
            dbLines[i] = (row.ItemCode, row.SubCode, row.Unit, row.Accepted, oldG);
        }

        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        var adjusted = 0;
        try
        {
            await MrnGodownStock.EnsureMrnLineGodownTableAsync(connection, tx, ct);
            foreach (var row in dbLines)
            {
                var key = $"{row.ItemCode}|{row.SubCode}";
                if (!lineMap.TryGetValue(key, out var upd))
                    continue;
                var newG = string.IsNullOrWhiteSpace(upd.GodownName) ? DefaultGodown : upd.GodownName.Trim();
                if (newG.Equals(row.OldGodown, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (row.Accepted <= 0)
                    continue;

                await MrnGodownStock.ApplyStockDeltaAsync(connection, tx, company, row.ItemCode, row.Unit, row.OldGodown, -row.Accepted, ct);
                await MrnGodownStock.ApplyStockDeltaAsync(connection, tx, company, row.ItemCode, row.Unit, newG, row.Accepted, ct);
                await WriteGodownMoveAsync(connection, tx, company, row.ItemCode, Convert.ToDecimal(row.Accepted), row.OldGodown, newG, ct);

                await using var del = connection.CreateCommand();
                del.Transaction = tx;
                del.CommandText = @"DELETE FROM MRNLineGodown WHERE SrNo = @sr AND ItemCode = @ic AND IndentSubCode = @sub";
                del.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
                del.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = row.ItemCode;
                del.Parameters.Add("@sub", SqlDbType.VarChar, 80).Value = row.SubCode;
                await del.ExecuteNonQueryAsync(ct);

                await using var ins = connection.CreateCommand();
                ins.Transaction = tx;
                ins.CommandText = @"INSERT INTO MRNLineGodown (SrNo, ItemCode, IndentSubCode, GodownName) VALUES (@sr, @ic, @sub, @g)";
                ins.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
                ins.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = row.ItemCode;
                ins.Parameters.Add("@sub", SqlDbType.VarChar, 80).Value = row.SubCode;
                ins.Parameters.Add("@g", SqlDbType.VarChar, 100).Value = newG;
                await ins.ExecuteNonQueryAsync(ct);
                adjusted++;
            }

            var hdr = string.IsNullOrWhiteSpace(request.HeaderGodownName)
                ? headerGodown
                : request.HeaderGodownName.Trim();
            await using (var cmd = connection.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"
IF EXISTS (SELECT 1 FROM StoreInwardsPayment WITH (NOLOCK) WHERE SrNo = @sr)
    UPDATE StoreInwardsPayment SET GodownName = @g WHERE SrNo = @sr
ELSE
    INSERT INTO StoreInwardsPayment (SrNo, GodownName) VALUES (@sr, @g)";
                cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
                cmd.Parameters.Add("@g", SqlDbType.VarChar, 100).Value = hdr;
                await cmd.ExecuteNonQueryAsync(ct);
            }

            await tx.CommitAsync(ct);
            _cache.Remove("mrn-godowns:" + company);
            return new MrnGodownSaveResponse
            {
                Success = true,
                Message = adjusted > 0 ? $"Updated godown on {adjusted} line(s)." : "No line godown changes were needed.",
                LinesAdjusted = adjusted,
            };
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(ct);
            return new MrnGodownSaveResponse { Success = false, Message = ex.Message };
        }
    }

    private static async Task<bool> IsAccountingPostedAsync(SqlConnection connection, string srNo, string company, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
SELECT COUNT(*) FROM (
    SELECT StoreInwardNo FROM PurchaseVoucher WITH (NOLOCK) WHERE StoreInwardNo = @sr AND companyname = @co
    UNION ALL
    SELECT inwardno FROM Journal WITH (NOLOCK) WHERE companyname = @co AND InwardNo = @sr
) A";
        cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = srNo;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        var c = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        return c > 0;
    }

    private static async Task<bool> IsCancelledAsync(SqlConnection connection, string srNo, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = @"SELECT TOP 1 ISNULL(Cancel, '') FROM Vw_StoreInwards WITH (NOLOCK) WHERE SrNo = @sr";
        cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = srNo;
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            return false;
        return r.GetString(0).Equals("Cancelled", StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeLoadMode(string? loadMode)
        => (loadMode ?? "standard").Trim().ToLowerInvariant();

    private static decimal Dec(SqlDataReader reader, int ordinal)
    {
        if (reader.IsDBNull(ordinal))
            return 0;
        return Convert.ToDecimal(reader.GetValue(ordinal));
    }
}