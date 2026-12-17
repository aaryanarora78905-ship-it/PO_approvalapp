using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Caching.Memory;
using POApprovalAPI.Models;

namespace POApprovalAPI.Services;

/// <summary>
/// Roll transfer screen (invoice-rule copies in MRNGodown_Fixes and InvoiceRule_SA_Fixes).
/// </summary>
public partial class WarehouseTransferService
{
    private const int TimeoutSeconds = 180;
    private static readonly TimeSpan GodownCacheTtl = TimeSpan.FromMinutes(15);
    private readonly DatabaseService _database;
    private readonly IMemoryCache _cache;

    public WarehouseTransferService(DatabaseService database, IMemoryCache cache)
    {
        _database = database;
        _cache = cache;
    }

    public async Task<IReadOnlyList<string>> GetGodownsAsync(string companyName, CancellationToken ct = default)
    {
        var company = (companyName ?? "").Trim();
        if (company.Length == 0)
            throw new ArgumentException("Company is required.");
        var key = "wh-transfer-godowns:" + company;
        return await _cache.GetOrCreateAsync(key, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = GodownCacheTtl;
            var list = new List<string>();
            await using var connection = _database.CreateConnection();
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = @"
SELECT warehousename FROM WareHouseMaster WITH (NOLOCK)
WHERE companyname = @co AND ISNULL(warehousename, '') <> ''
ORDER BY warehousename";
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                list.Add(reader.GetString(0).Trim());
            return (IReadOnlyList<string>)list;
        }) ?? Array.Empty<string>();
    }

    public async Task<WarehouseTransferRollResponse> ListRollsAsync(WarehouseTransferRollRequest request, CancellationToken ct = default)
    {
        var company = (request.CompanyName ?? "").Trim();
        var from = (request.FromGodown ?? "").Trim();
        var rollType = (request.RollType ?? "Loom").Trim();
        if (company.Length == 0 || from.Length == 0)
            throw new ArgumentException("Company and from godown are required.");
        if (request.DateTo.Date < request.DateFrom.Date)
            throw new ArgumentException("Date to is before date from.");
        var sqlRollType = rollType.Equals("Needleloom", StringComparison.OrdinalIgnoreCase) ||
                          rollType.Equals("NeedleLoom", StringComparison.OrdinalIgnoreCase)
            ? "NeedleLoom"
            : "Loom";

        var page = Math.Max(0, request.Page);
        var size = Math.Clamp(request.PageSize, 1, 100);
        var fromDt = request.DateFrom.Date;
        var toEnd = request.DateTo.Date.AddDays(1);
        var goneGodownsSql = GoneGodownsSqlForRollList(from);

        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandTimeout = TimeoutSeconds;
        cmd.CommandText = @"
SELECT RollNo, ItemName, Quality, NetWt, Metre, status, MarketingOrderno, FGItemCode,
       ReqGSM, RollType, Category, Mesh, Sector, GrossWt, TareWT, Marking, PartyName, Size, Color, ActualGPM, ActualGSM, Remarks
FROM (
    SELECT RollNo, FGItemname AS ItemName, Quality, NetWt, Metre, status, MarketingOrderno, FGItemCode,
           ReqGSM, RollType, Category, Mesh, Sector, GrossWt, TareWT, Marking, PartyName, Size, Color, ActualGPM, ActualGSM, Remarks,
           ROW_NUMBER() OVER (ORDER BY Sysdate DESC, RollNo) AS rn
    FROM (
        SELECT isnull(CuttingRollNo, RollNo) AS RollNo, FGItemname, Quality, fPendingQty AS NetWt, Metre, status,
               MarketingOrderno, FGItemCode, Sysdate, ISNULL(ReqGSM, 0) AS ReqGSM, ISNULL(RollType, '') AS RollType,
               ISNULL(Category, '') AS Category, ISNULL(Mesh, '') AS Mesh, ISNULL(Sector, '') AS Sector,
               ISNULL(GrossWt, 0) AS GrossWt, ISNULL(TareWT, 0) AS TareWT, ISNULL(Marking, '') AS Marking,
               ISNULL(PartyName, '') AS PartyName, ISNULL(Size, '') AS Size, ISNULL(Color, '') AS Color,
               ISNULL(ActualGPM, 0) AS ActualGPM, ISNULL(ActualGSM, 0) AS ActualGSM, ISNULL(Remarks, '') AS Remarks
        FROM vw_Prod_BeforeRMD WITH (NOLOCK)
        WHERE companyname = @co
          AND Sysdate >= @df AND Sysdate < @dt
          AND (CASE WHEN vToGodown IS NULL THEN Location ELSE vToGodown END) = @wh
          AND status = @rtype
          AND (CuttingRollNo LIKE '%CUT' OR CuttingRollNo IS NULL)
          AND ISNULL(vStatus, 'Approved') = 'Approved'
          AND ROUND(fPendingQty, 2) > 0
    ) v
    WHERE REPLACE(RollNo, 'CUT', '') NOT IN (
        SELECT vItemCode FROM prod_rmd_inout WITH (NOLOCK)
        WHERE vToGodown IN (" + goneGodownsSql + @")
          AND vtype = @rtype
        GROUP BY vItemCode
    )
) z
WHERE rn > @skip AND rn <= @skip + @take
ORDER BY rn";
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = from;
        cmd.Parameters.Add("@rtype", SqlDbType.VarChar, 20).Value = sqlRollType;
        cmd.Parameters.Add("@df", SqlDbType.DateTime).Value = fromDt;
        cmd.Parameters.Add("@dt", SqlDbType.DateTime).Value = toEnd;
        cmd.Parameters.Add("@skip", SqlDbType.Int).Value = page * size;
        cmd.Parameters.Add("@take", SqlDbType.Int).Value = size;

        var rows = new List<WarehouseTransferRollRow>();
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                rows.Add(new WarehouseTransferRollRow
                {
                    RollNo = reader.GetString(0).Trim(),
                    ItemName = reader.IsDBNull(1) ? "" : reader.GetString(1).Trim(),
                    Quality = reader.IsDBNull(2) ? "" : reader.GetString(2).Trim(),
                    NetWt = reader.IsDBNull(3) ? 0 : Convert.ToDecimal(reader.GetValue(3)),
                    Metre = reader.IsDBNull(4) ? 0 : Convert.ToDecimal(reader.GetValue(4)),
                    Status = reader.IsDBNull(5) ? "" : reader.GetString(5).Trim(),
                    MarketingOrderNo = reader.IsDBNull(6) ? "" : reader.GetString(6).Trim(),
                    ItemCode = reader.IsDBNull(7) ? "" : reader.GetString(7).Trim(),
                    ReqGsm = reader.IsDBNull(8) ? 0 : Convert.ToDecimal(reader.GetValue(8)),
                    RollType = reader.IsDBNull(9) ? "" : reader.GetString(9).Trim(),
                    Category = reader.IsDBNull(10) ? "" : reader.GetString(10).Trim(),
                    Mesh = reader.IsDBNull(11) ? "" : reader.GetString(11).Trim(),
                    Sector = reader.IsDBNull(12) ? "" : reader.GetString(12).Trim(),
                    GrossWt = reader.IsDBNull(13) ? 0 : Convert.ToDecimal(reader.GetValue(13)),
                    TareWt = reader.IsDBNull(14) ? 0 : Convert.ToDecimal(reader.GetValue(14)),
                    Marking = reader.IsDBNull(15) ? "" : reader.GetString(15).Trim(),
                    PartyName = reader.IsDBNull(16) ? "" : reader.GetString(16).Trim(),
                    Size = reader.IsDBNull(17) ? "" : reader.GetString(17).Trim(),
                    Color = reader.IsDBNull(18) ? "" : reader.GetString(18).Trim(),
                    ActualGpm = reader.IsDBNull(19) ? 0 : Convert.ToDecimal(reader.GetValue(19)),
                    ActualGsm = reader.IsDBNull(20) ? 0 : Convert.ToDecimal(reader.GetValue(20)),
                    Remarks = reader.IsDBNull(21) ? "" : reader.GetString(21).Trim(),
                });
            }
        }

        return new WarehouseTransferRollResponse
        {
            Rows = rows,
            Page = page,
            PageSize = size,
            HasMore = rows.Count >= size,
        };
    }

    /// <summary>
    /// When listing rolls from Despatch Godown, do not treat Despatch as a "gone" destination (rolls stay visible until invoiced).
    /// </summary>
    static string GoneGodownsSqlForRollList(string fromGodown)
    {
        if (fromGodown.Equals("Despatch Godown", StringComparison.OrdinalIgnoreCase))
            return "'Stock Adjustment Entry','Cutting Godown','FIBC Bag Godown','Small Bag Godown'";
        return "'Despatch Godown','Stock Adjustment Entry','Cutting Godown','FIBC Bag Godown','Small Bag Godown'";
    }
}