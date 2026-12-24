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
    public async Task AdjustPackingListAsync(string company, string? packingListCsv, bool removeFromDespatch, CancellationToken ct = default, DateTime? onDate = null)
    {
        var lists = SplitLists(packingListCsv);
        var co = (company ?? "").Trim();
        if (co.Length == 0 || lists.Count == 0)
            return;

        await using var connection = _db.CreateConnection();
        var when = (onDate ?? await InvoiceDateAsync(connection, co, lists, ct) ?? DateTime.Today).Date;
        var kg = await PackingListKgAsync(connection, lists, ct);
        foreach (var (item, net) in kg)
        {
            if (removeFromDespatch)
            {
                await GodownStockAsOf.EnsureCanIssueAsync(
                    connection, null, co, "Despatch Godown", item, net, when, ct, item);
                await AddStockAsync(connection, co, "Despatch Godown", item, -net, floorAtZero: false, ct, "Invoiced", when);
            }
            else
            {
                await EnsureDespatchRowAsync(connection, co, item, ct);
                await AddStockAsync(connection, co, "Despatch Godown", item, net, floorAtZero: false, ct, "Invoiced", when);
            }
        }

        await MoveRollsAsync(connection, co, lists, removeFromDespatch, when, ct);
    }

    private static async Task<DateTime?> InvoiceDateAsync(SqlConnection connection, string company, List<string> lists, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        var names = new List<string>();
        for (var i = 0; i < lists.Count; i++)
        {
            var p = "@p" + i;
            names.Add(p);
            cmd.Parameters.Add(p, SqlDbType.VarChar, 50).Value = lists[i];
        }
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.CommandText = $@"
SELECT MIN(s.SaleDate)
FROM Despatch.dbo.MappPackingList m WITH (NOLOCK)
CROSS APPLY (
    SELECT TOP 1 x.SaleDate
    FROM (
        SELECT d.InvDate AS SaleDate, 1 AS Pri
        FROM Despatch.dbo.DomesticInvoice d WITH (NOLOCK)
        WHERE d.CompanyName = m.CompanyName AND d.Suffix = m.Yr AND d.InvType = m.InvNo
        UNION ALL
        SELECT p.Invoice_dt, 2
        FROM Despatch.dbo.Packinglist p WITH (NOLOCK)
        WHERE p.CompanyName = m.CompanyName AND p.Invoice_no = m.InvNo
        UNION ALL
        SELECT e.InvDate, 3
        FROM Despatch.dbo.ExportInvoice e WITH (NOLOCK)
        WHERE e.CompanyName = m.CompanyName AND e.InvNo = m.InvNo
    ) x
    WHERE x.SaleDate IS NOT NULL
    ORDER BY x.Pri
) s
WHERE m.CompanyName = @co AND m.PackingListNo IN ({string.Join(",", names)})";
        var value = await cmd.ExecuteScalarAsync(ct);
        if (value == null || value == DBNull.Value) return null;
        return Convert.ToDateTime(value).Date;
    }

    /// <summary>FIBC and small-bag despatch: bag item leaves the bag godown and sits on Despatch. WIP is not touched.</summary>
    public async Task MoveBagToDespatchAsync(string company, string fromGodown, string bagItemCode, decimal kg, CancellationToken ct = default, DateTime? onDate = null)
    {
        var co = (company ?? "").Trim();
        var from = (fromGodown ?? "").Trim();
        var item = (bagItemCode ?? "").Trim();
        if (co.Length == 0 || from.Length == 0 || item.Length == 0 || kg == 0)
            return;
        var when = (onDate ?? DateTime.Today).Date;
        await using var connection = _db.CreateConnection();
        await GodownStockAsOf.EnsureCanIssueAsync(connection, null, co, from, item, Math.Abs(kg), when, ct, item);
        await AddStockAsync(connection, co, from, item, -Math.Abs(kg), floorAtZero: false, ct, "Despatch Godown", when);
        await EnsureDespatchRowAsync(connection, co, item, ct);
        await AddStockAsync(connection, co, "Despatch Godown", item, Math.Abs(kg), floorAtZero: false, ct, from, when);
    }

    /// <summary>A despatch row deleted or reduced: the bag goes back from Despatch to its bag godown.</summary>
    public async Task MoveDespatchBackToBagAsync(string company, string toGodown, string bagItemCode, decimal kg, CancellationToken ct = default, DateTime? onDate = null)
    {
        var co = (company ?? "").Trim();
        var to = (toGodown ?? "").Trim();
        var item = (bagItemCode ?? "").Trim();
        if (co.Length == 0 || to.Length == 0 || item.Length == 0 || kg == 0)
            return;
        var when = (onDate ?? DateTime.Today).Date;
        await using var connection = _db.CreateConnection();
        await GodownStockAsOf.EnsureCanIssueAsync(connection, null, co, "Despatch Godown", item, Math.Abs(kg), when, ct, item);
        await AddStockAsync(connection, co, "Despatch Godown", item, -Math.Abs(kg), floorAtZero: false, ct, to, when);
        await AddStockAsync(connection, co, to, item, Math.Abs(kg), floorAtZero: false, ct, "Despatch Godown", when);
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
        SqlConnection connection, string company, string godown, string item, decimal delta, bool floorAtZero, CancellationToken ct, string? counterpart = null, DateTime? onDate = null)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = @"UPDATE Warehouse SET stkinHand = ROUND(stkinHand + @d, 2)
WHERE CompanyName = @co AND WarehouseName = @wh AND ItemCode = @ic
  AND (@d >= 0 OR ROUND(stkinHand + @d, 2) >= -0.0005)";
        cmd.Parameters.Add("@d", SqlDbType.Decimal).Value = delta;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = godown;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = item;
        if (await cmd.ExecuteNonQueryAsync(ct) != 1 && delta < 0)
            throw new InvalidOperationException($"{item} in {godown} does not have enough stock for this entry.");

        if (string.IsNullOrWhiteSpace(counterpart) || delta == 0) return;
        var outward = delta < 0;
        await using var move = connection.CreateCommand();
        move.CommandText = outward
            ? @"INSERT INTO WarehouseStoreoutwards (itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
SELECT TOP 1 @ic, ISNULL(ItemName, @ic), @qty, 0, @dt, @co, @from, @to
FROM Item WHERE CompanyName = @co AND ItemCode = @ic AND Todate IS NULL ORDER BY FromDate DESC"
            : @"INSERT INTO WarehouseStoreinwards (Itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
SELECT TOP 1 @ic, ISNULL(ItemName, @ic), @qty, 0, @dt, @co, @from, @to
FROM Item WHERE CompanyName = @co AND ItemCode = @ic AND Todate IS NULL ORDER BY FromDate DESC";
        move.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = item;
        move.Parameters.Add("@qty", SqlDbType.Decimal).Value = Math.Abs(delta);
        move.Parameters.Add("@dt", SqlDbType.DateTime).Value = (onDate ?? DateTime.Now);
        move.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        move.Parameters.Add("@from", SqlDbType.VarChar, 100).Value = outward ? godown : counterpart;
        move.Parameters.Add("@to", SqlDbType.VarChar, 100).Value = outward ? counterpart : godown;
        await move.ExecuteNonQueryAsync(ct);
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
        SqlConnection connection, string company, List<string> lists, bool removeFromDespatch, DateTime when, CancellationToken ct)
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
SELECT a.vCompanyName, a.iQty, @from, @to, a.vItemCode, a.vItemName, @dt, a.iActualGSM, a.iMeter, a.vUserName, a.vType, a.vCategory, a.vRollType, 'Approved', a.fPendingQty, @dt, a.oldstandno, a.newstandno, a.oldrackno, a.newrackno, a.IsNM, a.FGITEMCODE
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
        cmd.Parameters.Add("@dt", SqlDbType.DateTime).Value = when;
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
