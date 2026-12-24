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
        var needle = rollType.Replace(" ", "").Equals("Needleloom", StringComparison.OrdinalIgnoreCase);
        var sqlRollType = needle ? "NeedleLoom" : "Loom";

        var page = Math.Max(0, request.Page);
        var size = Math.Clamp(request.PageSize, 1, 100);
        var fromDt = request.DateFrom.Date;
        var toEnd = request.DateTo.Date.AddDays(1);
        var goneGodownsSql = GoneGodownsSqlForRollList(from);

        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandTimeout = TimeoutSeconds;
        if (needle)
        {
            // Desktop FrmWareHouseTransferNew calls this for every non-loom type.
            // The loom view does not contain needle rolls, so that query returns nothing.
            cmd.CommandText = "EXEC dbo.SP_Prod_BeforeRMD @co, @wh, @rtype, @status, @df, @dt";
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            cmd.Parameters.Add("@wh", SqlDbType.VarChar, 150).Value = from;
            cmd.Parameters.Add("@rtype", SqlDbType.VarChar, 50).Value = sqlRollType;
            cmd.Parameters.Add("@status", SqlDbType.VarChar, 50).Value = "Approved";
            cmd.Parameters.Add("@df", SqlDbType.Date).Value = fromDt;
            cmd.Parameters.Add("@dt", SqlDbType.Date).Value = request.DateTo.Date;
            var needleRows = new List<WarehouseTransferRollRow>();
            await using (var reader = await cmd.ExecuteReaderAsync(ct))
            {
                while (await reader.ReadAsync(ct))
                    needleRows.Add(ReadNeedleRoll(reader));
            }
            return new WarehouseTransferRollResponse
            {
                Rows = needleRows,
                Page = 0,
                PageSize = needleRows.Count,
                HasMore = false,
                Note = "Needle Loom list is SP_Prod_BeforeRMD, the same procedure the desktop uses. Fresh rolls sit in Roll Material Godown.",
            };
        }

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
                    RollNo = Text(reader, 0),
                    ItemName = Text(reader, 1),
                    Quality = Text(reader, 2),
                    NetWt = Num(reader, 3),
                    Metre = Num(reader, 4),
                    Status = Text(reader, 5),
                    MarketingOrderNo = Text(reader, 6),
                    ItemCode = Text(reader, 7),
                    ReqGsm = Num(reader, 8),
                    RollType = Text(reader, 9),
                    Category = Text(reader, 10),
                    Mesh = Text(reader, 11),
                    Sector = Text(reader, 12),
                    GrossWt = Num(reader, 13),
                    TareWt = Num(reader, 14),
                    Marking = Text(reader, 15),
                    PartyName = Text(reader, 16),
                    Size = Text(reader, 17),
                    Color = Text(reader, 18),
                    ActualGpm = Num(reader, 19),
                    ActualGsm = Num(reader, 20),
                    Remarks = Text(reader, 21),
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
    static WarehouseTransferRollRow ReadNeedleRoll(SqlDataReader reader)
    {
        string Col(string name)
        {
            var i = reader.GetOrdinal(name);
            return reader.IsDBNull(i) ? "" : Convert.ToString(reader.GetValue(i))?.Trim() ?? "";
        }
        decimal Dec(string name)
        {
            var i = reader.GetOrdinal(name);
            return reader.IsDBNull(i) ? 0 : Convert.ToDecimal(reader.GetValue(i));
        }
        return new WarehouseTransferRollRow
        {
            RollNo = Col("RollNo"),
            ItemName = Col("ItemName"),
            ItemCode = Col("FGItemcode"),
            Quality = Col("Quality"),
            NetWt = Dec("NetWt"),
            Metre = Dec("Metre"),
            Status = Col("status"),
            MarketingOrderNo = Col("MarketingOrderno"),
            ReqGsm = Dec("ReqGSM"),
            RollType = Col("RollType"),
            Category = Col("Category"),
            Mesh = Col("Mesh"),
            Sector = Col("Sector"),
            GrossWt = Dec("GrossWt"),
            TareWt = Dec("TareWT"),
            Marking = Col("Marking"),
            PartyName = Col("PartyName"),
            Size = Col("Size"),
            Color = Col("Color"),
            ActualGpm = Dec("ActualGPM"),
            ActualGsm = Dec("ActualGSM"),
            Remarks = Col("Remarks"),
        };
    }

    static string Text(SqlDataReader reader, int i)
        => reader.IsDBNull(i) ? "" : Convert.ToString(reader.GetValue(i))?.Trim() ?? "";

    static decimal Num(SqlDataReader reader, int i)
        => reader.IsDBNull(i) ? 0 : Convert.ToDecimal(reader.GetValue(i));

    static string GoneGodownsSqlForRollList(string fromGodown)
    {
        if (fromGodown.Equals("Despatch Godown", StringComparison.OrdinalIgnoreCase))
            return "'Stock Adjustment Entry','Cutting Godown','FIBC Bag Godown','Small Bag Godown'";
        return "'Despatch Godown','Stock Adjustment Entry','Cutting Godown','FIBC Bag Godown','Small Bag Godown'";
    }
}