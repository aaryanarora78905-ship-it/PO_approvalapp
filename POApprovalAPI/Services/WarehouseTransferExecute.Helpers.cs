using System.Data;
using Microsoft.Data.SqlClient;

namespace POApprovalAPI.Services;

public partial class WarehouseTransferService
{
    private static DataTable BuildDespatchTableSchema()
    {
        var dt = new DataTable();
        string[] cols =
        {
            "RollNO", "Quality", "Mesh", "reqGsm", "Sector", "Metre", "GrossWT", "TareWt", "NetWt",
            "ActualGPM", "ActualGSM", "Remarks", "Companyname", "sysdate", "Partyname", "Invno", "Purpose",
            "UserName", "type", "Category", "MainRemarks", "vPartyRollNo", "RollParyName", "PONO",
            "PACKINGLISTNO", "EREMARKS", "FGITEMCODE",
        };
        foreach (var c in cols)
        {
            if (c is "Metre" or "GrossWT" or "TareWt" or "NetWt" or "ActualGPM" or "ActualGSM")
                dt.Columns.Add(c, typeof(double));
            else if (c == "sysdate")
                dt.Columns.Add(c, typeof(DateTime));
            else
                dt.Columns.Add(c, typeof(string));
        }
        return dt;
    }

    private static DataTable BuildLoomIssueTableSchema()
    {
        var dt = new DataTable();
        dt.Columns.Add("RollNO", typeof(string));
        dt.Columns.Add("Quality", typeof(string));
        dt.Columns.Add("Mesh", typeof(string));
        dt.Columns.Add("reqGsm", typeof(double));
        dt.Columns.Add("Sector", typeof(string));
        dt.Columns.Add("Metre", typeof(double));
        dt.Columns.Add("GrossWT", typeof(double));
        dt.Columns.Add("TareWt", typeof(double));
        dt.Columns.Add("NetWt", typeof(double));
        dt.Columns.Add("ActualGPM", typeof(double));
        dt.Columns.Add("ActualGSM", typeof(double));
        dt.Columns.Add("Remarks", typeof(string));
        dt.Columns.Add("Companyname", typeof(string));
        dt.Columns.Add("sysdate", typeof(DateTime));
        dt.Columns.Add("Deptt", typeof(string));
        dt.Columns.Add("UserName", typeof(string));
        dt.Columns.Add("type", typeof(string));
        dt.Columns.Add("Category", typeof(string));
        dt.Columns.Add("isVisibleCut", typeof(string));
        return dt;
    }

    private static DataTable BuildNeedleIssueTableSchema()
    {
        var dt = new DataTable();
        dt.Columns.Add("RollNO", typeof(string));
        dt.Columns.Add("Size", typeof(string));
        dt.Columns.Add("ReqGPM", typeof(string));
        dt.Columns.Add("Color", typeof(string));
        dt.Columns.Add("Marking", typeof(string));
        dt.Columns.Add("Quality", typeof(string));
        dt.Columns.Add("NetWt", typeof(double));
        dt.Columns.Add("Remarks", typeof(string));
        dt.Columns.Add("Companyname", typeof(string));
        dt.Columns.Add("sysdate", typeof(DateTime));
        dt.Columns.Add("Deptt", typeof(string));
        dt.Columns.Add("isVisibleCut", typeof(string));
        return dt;
    }

    private static async Task<bool> IsProductionDateOpenAsync(
        SqlConnection connection,
        string company,
        DateTime date,
        CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
SELECT COUNT(*) FROM MaterialProcessing..freezeProdEntry WITH (NOLOCK)
WHERE @d <= (SELECT DATEADD(dd, -2, MAX(sysdate)) FROM freezeProdEntry WITH (NOLOCK) WHERE companyname = @co)
  AND CompanyName = @co";
        cmd.Parameters.Add("@d", SqlDbType.Date).Value = date;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        var c = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        return c == 0;
    }

    private static async Task<string> GeneratePackingListNoAsync(
        SqlConnection connection,
        string company,
        CancellationToken ct,
        SqlTransaction? tx = null)
    {
        var invPrefix = "";
        await using (var cmd = connection.CreateCommand())
        {
            if (tx != null) cmd.Transaction = tx;
            cmd.CommandText = "SELECT dispatchcode FROM Despatch.dbo.factoryinfo WHERE name = @co";
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            var o = await cmd.ExecuteScalarAsync(ct);
            invPrefix = o == null || o == DBNull.Value ? "" : $"{o}".Trim();
        }
        if (company.Equals("HCP Plastene Bulkpack Ltd", StringComparison.OrdinalIgnoreCase))
            invPrefix = "GPL";
        if (company.Equals("HCP Plastene Bulkpack Ltd (Unit - II)", StringComparison.OrdinalIgnoreCase))
            invPrefix = "GPL2";

        var sql = $@"
SELECT MAX(ISNULL(Invno, 0)) FROM (
    SELECT CAST(MAX(ISNULL(CAST(REPLACE(PACKINGLISTNO, '{invPrefix}/PKT/', '') AS INT), 0)) AS INT) AS Invno
    FROM MISRollforDespatch WITH (NOLOCK) WHERE Companyname = @co
    UNION ALL
    SELECT CAST(MAX(ISNULL(CAST(REPLACE(PACKINGLISTNO, '{invPrefix}/PKT/', '') AS INT), 0)) AS INT)
    FROM Tapepackingentry WITH (NOLOCK) WHERE Companyname = @co
    UNION ALL
    SELECT CAST(MAX(ISNULL(CAST(REPLACE(PACKINGLISTNO, '{invPrefix}/PKT/', '') AS INT), 0)) AS INT)
    FROM FIBCDespatch WITH (NOLOCK) WHERE Companyname = @co
    UNION ALL
    SELECT CAST(MAX(ISNULL(CAST(REPLACE(PACKINGLISTNO, '{invPrefix}/PKT/', '') AS INT), 0)) AS INT)
    FROM SmallBagBailForDespatch WITH (NOLOCK) WHERE Companyname = @co
) f";
        await using var cmdMax = connection.CreateCommand();
        if (tx != null) cmdMax.Transaction = tx;
        cmdMax.CommandText = sql;
        cmdMax.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        var series = Convert.ToInt32(await cmdMax.ExecuteScalarAsync(ct) ?? 0) + 1;
        return invPrefix + "/PKT/" + series;
    }

    private static async Task UpdateCuttingVisibilityAsync(
        SqlConnection connection,
        SqlTransaction tx,
        string company,
        string rollCsv,
        string rollType,
        bool visible,
        CancellationToken ct)
    {
        var flag = visible ? "Yes" : "No";
        var table = rollType.Equals("NeedleLoom", StringComparison.OrdinalIgnoreCase)
            ? "MISNEEDLEROllIssue"
            : "misrOLLissuE";
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $@"
UPDATE {table} SET isVisibleCut = @f
WHERE CHARINDEX(',' + rollno + ',', @csv, 0) > 0 AND CompanyName = @co";
        cmd.Parameters.Add("@f", SqlDbType.VarChar, 5).Value = flag;
        cmd.Parameters.Add("@csv", SqlDbType.VarChar, 8000).Value = rollCsv;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task ApplyDespatchInvoiceRuleAsync(
        SqlConnection connection,
        SqlTransaction tx,
        string company,
        string fromGodown,
        DataTable despatch,
        DateTime journalDate,
        CancellationToken ct)
    {
        for (var i = 0; i < despatch.Rows.Count; i++)
        {
            var row = despatch.Rows[i];
            var itemCode = $"{row["FGITEMCODE"]}".Trim();
            var rollNo = $"{row["RollNO"]}".Trim();
            var netWt = Convert.ToDouble(row["NetWt"]);

            await using var cmdMinus = connection.CreateCommand();
            cmdMinus.Transaction = tx;
            cmdMinus.CommandText = @"
UPDATE Warehouse SET stkinHand = ROUND(stkinHand - @w, 2)
WHERE CompanyName = @co AND WarehouseName = @wh AND ItemCode = @ic
  AND ROUND(stkinHand - @w, 2) >= -0.0005";
            cmdMinus.Parameters.Add("@w", SqlDbType.Float).Value = netWt;
            cmdMinus.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            cmdMinus.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = fromGodown;
            cmdMinus.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
            if (await cmdMinus.ExecuteNonQueryAsync(ct) != 1)
                throw new InvalidOperationException($"{itemCode} in {fromGodown} does not have enough stock for this transfer.");

            var exists = await WarehouseRowCountAsync(connection, tx, company, "Despatch Godown", itemCode, ct);
            if (exists == 0)
            {
                await using var cmdIns = connection.CreateCommand();
                cmdIns.Transaction = tx;
                cmdIns.CommandText = @"
INSERT INTO warehouse (ItemCode, ItemName, GroupName, Deptt, Minlevel, Maxlevel, ReOrder, Unit, StkInHand, TypeVendor,
    NameVendor, EmailVendor, QtyOrder, MnthlyConsum, Rate, CompanyName, LoginName, Dummy1, OpeningStock, SubGroupName, WareHouseName)
SELECT ItemCode, ItemName, GroupName, Deptt, Minlevel, Maxlevel, ReOrder, Unit, 0, TypeVendor, NameVendor, EmailVendor,
    QtyOrder, MnthlyConsum, Rate, CompanyName, LoginName, Dummy1, OpeningStock, SubGroupName, 'Despatch Godown'
FROM item WHERE itemcode = @ic AND companyname = @co";
                cmdIns.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
                cmdIns.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                await cmdIns.ExecuteNonQueryAsync(ct);
            }

            await using var cmdPlus = connection.CreateCommand();
            cmdPlus.Transaction = tx;
            cmdPlus.CommandText = @"
UPDATE Warehouse SET stkinHand = ROUND(stkinHand + @w, 2)
WHERE CompanyName = @co AND WarehouseName = 'Despatch Godown' AND ItemCode = @ic";
            cmdPlus.Parameters.Add("@w", SqlDbType.Float).Value = netWt;
            cmdPlus.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            cmdPlus.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
            await cmdPlus.ExecuteNonQueryAsync(ct);
        }
    }

    private static async Task ApplyStandardWarehouseMovesAsync(
        SqlConnection connection,
        SqlTransaction tx,
        string company,
        string fromGodown,
        string toGodown,
        string rollType,
        List<string> rollNos,
        string status,
        CancellationToken ct)
    {
        if (!status.Equals("Approved", StringComparison.OrdinalIgnoreCase))
            return;
        var inList = string.Join(",", rollNos.Select(r => $"'{r.Replace("'", "''")}'"));
        if (inList.Length == 0)
            return;

        var sql = $@"
SELECT FGITEMCODE, SUM(iqty) AS Qty FROM Prod_RMD_InOut INTOT WITH (NOLOCK)
INNER JOIN (
    SELECT MAX(isrno) AS MaxIsrno FROM Prod_RMD_InOut WITH (NOLOCK)
    WHERE vType = @rtype GROUP BY vItemCode, vType, vCompanyName, vCategory
) MaxInTo ON MaxInTo.MaxIsrno = INTOT.iSrNo
WHERE vType = @rtype AND VITEMCODE IN ({inList}) AND vFromGodown = @from
  AND CAST(dModifyDate AS DATE) = CAST(GETDATE() AS DATE)
GROUP BY FGITEMCODE";

        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        cmd.Parameters.Add("@rtype", SqlDbType.VarChar, 20).Value = rollType;
        cmd.Parameters.Add("@from", SqlDbType.VarChar, 100).Value = fromGodown;
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var moves = new List<(string Fg, double Qty)>();
        while (await r.ReadAsync(ct))
            moves.Add((r.GetString(0).Trim(), Convert.ToDouble(r.GetValue(1))));
        await r.CloseAsync();

        foreach (var (fg, qty) in moves)
        {
            if (await WarehouseRowCountAsync(connection, tx, company, fromGodown, fg, ct) == 0)
            {
                await using var cmdIns = connection.CreateCommand();
                cmdIns.Transaction = tx;
                cmdIns.CommandText = @"
INSERT INTO warehouse (ItemCode, ItemName, GroupName, Deptt, Minlevel, Maxlevel, ReOrder, Unit, StkInHand, TypeVendor,
    NameVendor, EmailVendor, QtyOrder, MnthlyConsum, Rate, CompanyName, LoginName, Dummy1, OpeningStock, SubGroupName, WareHouseName)
SELECT ItemCode, ItemName, GroupName, Deptt, Minlevel, Maxlevel, ReOrder, Unit, 0, TypeVendor, NameVendor, EmailVendor,
    QtyOrder, MnthlyConsum, Rate, CompanyName, LoginName, Dummy1, OpeningStock, SubGroupName, @wh
FROM item WHERE itemcode = @ic AND companyname = @co";
                cmdIns.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = fromGodown;
                cmdIns.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = fg;
                cmdIns.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                await cmdIns.ExecuteNonQueryAsync(ct);
            }

            await using var cmdMinus = connection.CreateCommand();
            cmdMinus.Transaction = tx;
            cmdMinus.CommandText = @"
UPDATE Warehouse SET stkinHand = ROUND(stkinHand - @w, 2)
WHERE CompanyName = @co AND WarehouseName = @wh AND ItemCode = @ic
  AND ROUND(stkinHand - @w, 2) >= -0.0005";
            cmdMinus.Parameters.Add("@w", SqlDbType.Float).Value = qty;
            cmdMinus.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            cmdMinus.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = fromGodown;
            cmdMinus.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = fg;
            if (await cmdMinus.ExecuteNonQueryAsync(ct) != 1)
                throw new InvalidOperationException($"{fg} in {fromGodown} does not have enough stock for this transfer.");

            if (toGodown.Equals("FIBC Bag Godown", StringComparison.OrdinalIgnoreCase)
                || toGodown.Equals("Small Bag Godown", StringComparison.OrdinalIgnoreCase)
                || toGodown.Equals("Wastage Godown", StringComparison.OrdinalIgnoreCase))
                continue;

            await using var cmdPlus = connection.CreateCommand();
            cmdPlus.Transaction = tx;
            cmdPlus.CommandText = @"
UPDATE Warehouse SET stkinHand = ROUND(stkinHand + @w, 2)
WHERE CompanyName = @co AND WarehouseName = @wh AND ItemCode = @ic";
            cmdPlus.Parameters.Add("@w", SqlDbType.Float).Value = qty;
            cmdPlus.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            cmdPlus.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = toGodown;
            cmdPlus.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = fg;
            var n = await cmdPlus.ExecuteNonQueryAsync(ct);
            if (n == 0)
            {
                await using var cmdIns2 = connection.CreateCommand();
                cmdIns2.Transaction = tx;
                cmdIns2.CommandText = @"
INSERT INTO warehouse (ItemCode, ItemName, GroupName, Deptt, Minlevel, Maxlevel, ReOrder, Unit, StkInHand, TypeVendor,
    NameVendor, EmailVendor, QtyOrder, MnthlyConsum, Rate, CompanyName, LoginName, Dummy1, OpeningStock, SubGroupName, WareHouseName)
SELECT ItemCode, ItemName, GroupName, Deptt, Minlevel, Maxlevel, ReOrder, Unit, @w, TypeVendor, NameVendor, EmailVendor,
    QtyOrder, MnthlyConsum, Rate, CompanyName, LoginName, Dummy1, OpeningStock, SubGroupName, @wh
FROM item WHERE itemcode = @ic AND companyname = @co";
                cmdIns2.Parameters.Add("@w", SqlDbType.Float).Value = qty;
                cmdIns2.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = toGodown;
                cmdIns2.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = fg;
                cmdIns2.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                await cmdIns2.ExecuteNonQueryAsync(ct);
            }
        }
    }

    private static async Task ApplyConvertedItemAsync(
        SqlConnection connection, SqlTransaction tx, string company, string toGodown, double qty, DateTime transferDate, CancellationToken ct)
    {
        if (qty <= 0) return;
        string itemName;
        string fromWarehouse;
        string toWarehouse;
        if (toGodown.Equals("Wastage Godown", StringComparison.OrdinalIgnoreCase))
        {
            itemName = "PP/HD Wastage/Scrap";
            fromWarehouse = "Wastage Godown";
            toWarehouse = "Wastage Godown";
        }
        else if (toGodown.Equals("Small Bag Godown", StringComparison.OrdinalIgnoreCase))
        {
            itemName = "Small Bags WIP";
            fromWarehouse = "Small Bag Plant";
            toWarehouse = "Small Bag Godown";
        }
        else
        {
            itemName = "FIBC WIP";
            fromWarehouse = "FIBC Plant";
            toWarehouse = "FIBC Bag Godown";
        }

        await using var find = connection.CreateCommand();
        find.Transaction = tx;
        find.CommandText = "SELECT TOP 1 ItemCode, ItemName FROM Item WHERE CompanyName = @co AND ItemName = @n";
        find.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        find.Parameters.Add("@n", SqlDbType.VarChar, 600).Value = itemName;
        string code;
        string name;
        await using (var r = await find.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct))
                return;
            code = r.GetString(0).Trim();
            name = r.GetString(1).Trim();
        }

        if (await WarehouseRowCountAsync(connection, tx, company, toWarehouse, code, ct) == 0)
        {
            await using var ins = connection.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText = @"
INSERT INTO warehouse (ItemCode, ItemName, GroupName, Deptt, Unit, StkInHand, OpeningStock, CompanyName, SubGroupName, WareHouseName)
SELECT ItemCode, ItemName, GroupName, Deptt, Unit, 0, 0, CompanyName, SubGroupName, @wh
FROM item WHERE itemcode = @ic AND companyname = @co";
            ins.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = toWarehouse;
            ins.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = code;
            ins.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            await ins.ExecuteNonQueryAsync(ct);
        }

        await using var plus = connection.CreateCommand();
        plus.Transaction = tx;
        plus.CommandText = @"
UPDATE Warehouse SET stkinHand = ROUND(ISNULL(stkinHand, 0) + @w, 2)
WHERE CompanyName = @co AND WarehouseName = @wh AND ItemCode = @ic";
        plus.Parameters.Add("@w", SqlDbType.Float).Value = qty;
        plus.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        plus.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = toWarehouse;
        plus.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = code;
        await plus.ExecuteNonQueryAsync(ct);

        await using var move = connection.CreateCommand();
        move.Transaction = tx;
        move.CommandText = @"
INSERT INTO WarehouseStoreinwards (Itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
VALUES (@ic, @name, @qty, 0, @dt, @co, @from, @to)";
        move.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = code;
        move.Parameters.Add("@name", SqlDbType.VarChar, 600).Value = name;
        move.Parameters.Add("@qty", SqlDbType.Float).Value = qty;
        move.Parameters.Add("@dt", SqlDbType.DateTime).Value = transferDate;
        move.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        move.Parameters.Add("@from", SqlDbType.VarChar, 100).Value = fromWarehouse;
        move.Parameters.Add("@to", SqlDbType.VarChar, 100).Value = toWarehouse;
        await move.ExecuteNonQueryAsync(ct);
    }

    private static async Task<int> WarehouseRowCountAsync(
        SqlConnection connection,
        SqlTransaction tx,
        string company,
        string warehouse,
        string itemCode,
        CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
SELECT COUNT(*) FROM Warehouse WITH (NOLOCK)
WHERE itemcode = @ic AND companyname = @co AND warehousename = @wh";
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = warehouse;
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }
}