using System.Data;
using Microsoft.Data.SqlClient;

namespace POApprovalAPI.Services;

/// <summary>
/// Invoice-rule Despatch moves shared by the invoice fix forms:
/// domestic, domestic order, export, export order, packing list, challan 5A, subsidiary challan,
/// FIBC despatch and small-bag despatch. Item.StkInHand is not touched.
/// </summary>
public class InvoiceRuleDespatchService
{
    private readonly DatabaseService _db;

    public InvoiceRuleDespatchService(DatabaseService db)
    {
        _db = db;
    }

    /// <summary>removeFromDespatch true = packing list mapped (minus). False = map removed (plus back).</summary>
    public async Task AdjustPackingListAsync(string company, string? packingListCsv, bool removeFromDespatch, CancellationToken ct = default)
    {
        var lists = SplitLists(packingListCsv);
        var co = (company ?? "").Trim();
        if (co.Length == 0 || lists.Count == 0)
            return;

        await using var connection = _db.CreateConnection();
        var kg = await PackingListKgAsync(connection, lists, ct);
        foreach (var (item, net) in kg)
        {
            if (removeFromDespatch)
                await AddStockAsync(connection, co, "Despatch Godown", item, -net, floorAtZero: true, ct);
            else
            {
                await EnsureDespatchRowAsync(connection, co, item, ct);
                await AddStockAsync(connection, co, "Despatch Godown", item, net, floorAtZero: false, ct);
            }
        }

        await MoveRollsAsync(connection, co, lists, removeFromDespatch, ct);
    }

    /// <summary>FIBC and small-bag despatch: bag item leaves the bag godown and sits on Despatch. WIP is not touched.</summary>
    public async Task MoveBagToDespatchAsync(string company, string fromGodown, string bagItemCode, decimal kg, CancellationToken ct = default)
    {
        var co = (company ?? "").Trim();
        var from = (fromGodown ?? "").Trim();
        var item = (bagItemCode ?? "").Trim();
        if (co.Length == 0 || from.Length == 0 || item.Length == 0 || kg == 0)
            return;
        await using var connection = _db.CreateConnection();
        await AddStockAsync(connection, co, from, item, -Math.Abs(kg), floorAtZero: true, ct);
        await EnsureDespatchRowAsync(connection, co, item, ct);
        await AddStockAsync(connection, co, "Despatch Godown", item, Math.Abs(kg), floorAtZero: false, ct);
    }

    private static List<string> SplitLists(string? csv)
    {
        return (csv ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(s => s.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static async Task<List<(string Item, decimal Kg)>> PackingListKgAsync(
        SqlConnection connection, List<string> lists, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        var names = new List<string>();
        for (var i = 0; i < lists.Count; i++)
        {
            var p = "@p" + i;
            names.Add(p);
            cmd.Parameters.Add(p, SqlDbType.VarChar, 50).Value = lists[i];
        }
        cmd.CommandText = $@"
SELECT Itemcode, CAST(SUM(ISNULL(Netwt, 0)) AS decimal(18,3))
FROM vw_PackingListAll_dtl WITH (NOLOCK)
WHERE PACKINGLISTNO IN ({string.Join(",", names)})
GROUP BY Itemcode";
        var rows = new List<(string, decimal)>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var item = reader.IsDBNull(0) ? "" : reader.GetString(0).Trim();
            var kg = reader.IsDBNull(1) ? 0 : reader.GetDecimal(1);
            if (item.Length > 0 && kg != 0)
                rows.Add((item, kg));
        }
        return rows;
    }

    private static async Task AddStockAsync(
        SqlConnection connection, string company, string godown, string item, decimal delta, bool floorAtZero, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = floorAtZero
            ? @"UPDATE Warehouse SET stkinHand = CASE WHEN ROUND(stkinHand + @d, 2) < 0 THEN 0 ELSE ROUND(stkinHand + @d, 2) END
WHERE CompanyName = @co AND WarehouseName = @wh AND ItemCode = @ic"
            : @"UPDATE Warehouse SET stkinHand = ROUND(stkinHand + @d, 2)
WHERE CompanyName = @co AND WarehouseName = @wh AND ItemCode = @ic";
        cmd.Parameters.Add("@d", SqlDbType.Decimal).Value = delta;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = godown;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = item;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task EnsureDespatchRowAsync(SqlConnection connection, string company, string item, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
IF NOT EXISTS (
    SELECT 1 FROM Warehouse WITH (NOLOCK)
    WHERE itemcode = @ic AND companyname = @co AND warehousename = 'Despatch Godown')
INSERT INTO warehouse (ItemCode, ItemName, GroupName, Deptt, Minlevel, Maxlevel, ReOrder, Unit, StkInHand, TypeVendor,
    NameVendor, EmailVendor, QtyOrder, MnthlyConsum, Rate, CompanyName, LoginName, Dummy1, OpeningStock, SubGroupName, WareHouseName)
SELECT ItemCode, ItemName, GroupName, Deptt, Minlevel, Maxlevel, ReOrder, Unit, 0, TypeVendor, NameVendor, EmailVendor,
    QtyOrder, MnthlyConsum, Rate, CompanyName, LoginName, Dummy1, OpeningStock, SubGroupName, 'Despatch Godown'
FROM item WHERE itemcode = @ic AND companyname = @co";
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = item;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task MoveRollsAsync(
        SqlConnection connection, string company, List<string> lists, bool removeFromDespatch, CancellationToken ct)
    {
        var from = removeFromDespatch ? "Despatch Godown" : "Invoiced";
        var to = removeFromDespatch ? "Invoiced" : "Despatch Godown";
        await using var cmd = connection.CreateCommand();
        var names = new List<string>();
        for (var i = 0; i < lists.Count; i++)
        {
            var p = "@r" + i;
            names.Add(p);
            cmd.Parameters.Add(p, SqlDbType.VarChar, 50).Value = lists[i];
        }
        var cameFrom = removeFromDespatch ? "" : " AND a.vFromGodown = 'Despatch Godown'";
        cmd.CommandText = $@"
INSERT INTO Prod_RMD_InOut (vCompanyName, iQty, vFromGodown, vToGodown, vItemCode, vItemName, dSysdate, iActualGSM, iMeter, vUserName, vType, vCategory, vRollType, vStatus, fPendingQty, dModifyDate, oldstandno, newstandno, oldrackno, newrackno, IsNM, FGITEMCODE)
SELECT a.vCompanyName, a.iQty, @from, @to, a.vItemCode, a.vItemName, GETDATE(), a.iActualGSM, a.iMeter, a.vUserName, a.vType, a.vCategory, a.vRollType, 'Approved', a.fPendingQty, GETDATE(), a.oldstandno, a.newstandno, a.oldrackno, a.newrackno, a.IsNM, a.FGITEMCODE
FROM Prod_RMD_InOut a WITH (NOLOCK)
WHERE a.vCompanyName = @co AND a.vToGodown = @from{cameFrom}
  AND a.vItemCode IN (
        SELECT RollNO FROM MISRollforDespatch WITH (NOLOCK)
        WHERE Companyname = @co AND PACKINGLISTNO IN ({string.Join(",", names)}))
  AND a.iSrNo = (
        SELECT MAX(b.iSrNo) FROM Prod_RMD_InOut b WITH (NOLOCK)
        WHERE b.vCompanyName = a.vCompanyName AND b.vItemCode = a.vItemCode AND b.vType = a.vType)";
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@from", SqlDbType.VarChar, 80).Value = from;
        cmd.Parameters.Add("@to", SqlDbType.VarChar, 80).Value = to;
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
