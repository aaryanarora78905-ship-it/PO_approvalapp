using System.Data;
using Microsoft.Data.SqlClient;

namespace POApprovalAPI.Services;

/// <summary>Which ZZ TEST documents from the stock walk already exist. Read only, except the zero-kg bail gate.</summary>
public class TestWalkService
{
    private const string Company = "ZZ TEST WOVEN PVT LTD";
    private readonly DatabaseService _database;

    public TestWalkService(DatabaseService database) => _database = database;

    public async Task<DateTime> WalkBaseDateAsync(CancellationToken ct)
    {
        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT TOP 1 DATEADD(day, 6, CONVERT(date, BillDate)) FROM storeinwardspayment WHERE CompanyName=@c AND ChallanNo='P1' AND ISNULL(Cancel,'')<>'Cancelled' ORDER BY SrNo DESC";
        cmd.Parameters.Add("@c", SqlDbType.VarChar, 150).Value = Company;
        var value = await cmd.ExecuteScalarAsync(ct);
        return value == null || value == DBNull.Value ? DateTime.Today : Convert.ToDateTime(value).Date;
    }

    public async Task<List<string>> ProofsAsync(CancellationToken ct, bool dated = false)
    {
        var proofs = new List<string>();
        var baseDate = dated ? await WalkBaseDateAsync(ct) : DateTime.Today;
        await using var connection = _database.CreateConnection();
        async Task<bool> Has(string sql)
        {
            try
            {
                await using var cmd = connection.CreateCommand();
                cmd.CommandText = sql;
                cmd.Parameters.Add("@c", SqlDbType.VarChar, 150).Value = Company;
                cmd.Parameters.Add("@base", SqlDbType.Date).Value = baseDate;
                var value = await cmd.ExecuteScalarAsync(ct);
                return value != null && value != DBNull.Value && Convert.ToInt32(value) > 0;
            }
            catch
            {
                return false;
            }
        }

        string Day(int offset) => dated ? $" AND CONVERT(date, {{0}})=DATEADD(day, {offset}, @base)" : "";
        string On(string column, int offset) => dated ? string.Format(Day(offset), column) : "";

        if (await Has("SELECT COUNT(*) FROM storeinwardspayment WHERE CompanyName=@c AND ChallanNo='P1' AND ISNULL(Cancel,'')<>'Cancelled'" + On("BillDate", -6))) proofs.Add("purchase");
        if (await Has("SELECT COUNT(*) FROM storeinwardspayment WHERE CompanyName=@c AND Categoryseries='JBIN-OT' AND ChallanNo='J1'" + On("BillDate", -5))) proofs.Add("jobin");
        if (await Has("SELECT COUNT(*) FROM WarehouseStoreinwards WHERE companyname=@c AND itemcode='RAW05951' AND towarehouse='Bobbin Godown' AND qty>=7000" + On("sysdate", -3))) proofs.Add("tape");
        if (await Has("SELECT CASE WHEN EXISTS (SELECT 1 FROM WarehouseStoreoutwards WHERE companyname=@c AND itemcode='RAW05951' AND fromwarehouse='Bobbin Godown' AND towarehouse='Loom Godown' AND qty>=7000" + On("sysdate", -3) + ") AND EXISTS (SELECT 1 FROM WarehouseStoreinwards WHERE companyname=@c AND itemname='Loom WIP' AND towarehouse='Loom Godown' AND qty>=7000" + On("sysdate", -3) + ") THEN 1 ELSE 0 END")) proofs.Add("bobbinMove");
        if (await Has("SELECT CASE WHEN (SELECT COUNT(*) FROM Prod_RMD_InOut WHERE vCompanyName=@c AND vType='Loom' AND vFromGodown='Loom Godown' AND vToGodown='Roll Material Godown' AND fPendingQty BETWEEN 249 AND 251" + On("dSysdate", -2) + ")>=20 AND EXISTS (SELECT 1 FROM WarehouseStoreinwards WHERE companyname=@c AND fromwarehouse='Loom' AND towarehouse='Wastage Godown' AND qty>=100" + On("sysdate", -2) + ") THEN 1 ELSE 0 END")) proofs.Add("loom");
        if (await Has("SELECT CASE WHEN COUNT(*)>=2 THEN 1 ELSE 0 END FROM Prod_RMD_InOut WHERE vCompanyName=@c AND vType='Loom' AND vToGodown='Lamination Godown' AND vItemCode IN ('ZZT-L-I26L-00005','ZZT-L-I26L-00006')" + On("dSysdate", -1))) proofs.Add("lamMove");
        if (await Has("SELECT CASE WHEN (SELECT SUM(CASE WHEN NetWt BETWEEN 312.9 AND 313.1 THEN 1 ELSE 0 END) FROM MISLaminationEntry WHERE Companyname=@c" + On("Sysdate", -1) + ")>=1 AND (SELECT SUM(CASE WHEN NetWt BETWEEN 311.9 AND 312.1 THEN 1 ELSE 0 END) FROM MISLaminationEntry WHERE Companyname=@c" + On("Sysdate", -1) + ")>=1 AND EXISTS (SELECT 1 FROM WarehouseStoreinwards WHERE companyname=@c AND fromwarehouse='Lamination' AND towarehouse='Wastage Godown' AND qty>=25" + On("sysdate", -1) + ") THEN 1 ELSE 0 END")) proofs.Add("lamRolls");
        if (await Has("SELECT CASE WHEN (SELECT COUNT(*) FROM misneedleloomproductionentry WHERE Companyname=@c" + On("Sysdate", -1) + ")>=2 AND EXISTS (SELECT 1 FROM WarehouseStoreinwards WHERE companyname=@c AND fromwarehouse='Needle Loom' AND towarehouse='Wastage Godown' AND qty>=20" + On("sysdate", -1) + ") THEN 1 ELSE 0 END")) proofs.Add("needle");
        if (await Has("SELECT CASE WHEN COUNT(*)>=4 THEN 1 ELSE 0 END FROM Prod_RMD_InOut WHERE vCompanyName=@c AND vType='Loom' AND vToGodown='FIBC Bag Godown' AND vItemCode IN ('ZZT-L-I26L-00001','ZZT-L-I26L-00002','ZZT-L-I26L-00003','ZZT-L-I26L-00004')" + On("dSysdate", 0))) proofs.Add("fibcMove");
        if (await Has("SELECT COUNT(*) FROM Prod_RMD_InOut WHERE vCompanyName=@c AND vType='Loom' AND vToGodown='FIBC Bag Godown' AND vItemCode='ZZT-L-I26L-00005L' AND fPendingQty BETWEEN 312.9 AND 313.1" + On("dSysdate", 0))) proofs.Add("lamFibc");
        if (await Has("SELECT COUNT(*) FROM Prod_RMD_InOut WHERE vCompanyName=@c AND vType='NeedleLoom' AND vToGodown='FIBC Bag Godown' AND fPendingQty BETWEEN 199 AND 201" + On("dSysdate", 0))) proofs.Add("webFibc");
        if (await Has("SELECT COUNT(*) FROM ConsumptionMaster WHERE Companyname=@c AND PlantName='FIBC' AND ItemName='Wastage' AND CONVERT(date, Date)=DATEADD(day, -1, " + (dated ? "@base" : "CAST(GETDATE() AS date)") + ")")) proofs.Add("gate");
        if (await Has("SELECT CASE WHEN EXISTS (SELECT 1 FROM FIBCBailingEntry WHERE CompanyName=@c AND BailNo='ZZT-BAIL-01'" + On("SysDate", 0) + ") AND EXISTS (SELECT 1 FROM FIBCBailingEntry WHERE CompanyName=@c AND BailNo='ZZT-BAIL-02'" + On("SysDate", 0) + ") AND EXISTS (SELECT 1 FROM ConsumptionMaster WHERE Companyname=@c AND PlantName='FIBC' AND ItemName='Wastage' AND CONVERT(date, Date)=" + (dated ? "@base" : "CAST(GETDATE() AS date)") + " AND Consumption>=100) THEN 1 ELSE 0 END")) proofs.Add("bail");
        if (await Has("SELECT CASE WHEN COUNT(*)>=4 THEN 1 ELSE 0 END FROM MISRollforDespatch WHERE Companyname=@c AND RollNO LIKE 'P1-%'")) proofs.Add("despatchFabric");
        if (await Has("SELECT COUNT(*) FROM Despatch.dbo.DomesticInvoice WHERE CompanyName=@c AND InvType='ZZT/D/1'" + On("InvDate", 0))) proofs.Add("invFabric");
        if (await Has("SELECT COUNT(*) FROM FIBCDespatch WHERE CompanyName=@c AND Wt>=500" + On("sysdate", 0))) proofs.Add("fibcDespatch");
        if (await Has("SELECT COUNT(*) FROM Despatch.dbo.DomesticInvoice WHERE CompanyName=@c AND InvType='ZZT/D/2'" + On("InvDate", 0))) proofs.Add("invBags");
        if (await Has("SELECT COUNT(*) FROM Despatch.dbo.subsidiarychallanissueitemMulti WHERE ProcessorName=@c AND Itemcode='WIP00023' AND OrderQty>=1000")) proofs.Add("subsidiary");
        if (await Has("SELECT CASE WHEN SUM(CASE WHEN ItemCode='RAW06298' AND Qty>=1000 THEN 1 ELSE 0 END)>=1 AND SUM(CASE WHEN ItemCode='RAW06198' AND Qty BETWEEN 200 AND 200.1 THEN 1 ELSE 0 END)>=1 THEN 1 ELSE 0 END FROM Despatch.dbo.ChallanItem WHERE Code='ZZT-JW-1'")
            && (!dated || await Has("SELECT COUNT(*) FROM Despatch.dbo.Challan5A WHERE CompanyName=@c AND ChallanNo='ZZT-JW-1' AND CONVERT(date, SysDate)=DATEADD(day, -4, @base)"))) proofs.Add("challan");
        if (await Has("SELECT COUNT(*) FROM storeinwardspayment WHERE CompanyName=@c AND Categoryseries='JBIN-SE'" + On("BillDate", 0))) proofs.Add("jobSelf");

        if (dated)
        {
            if (await Has("SELECT CASE WHEN NOT EXISTS (SELECT 1 FROM storeinwardspayment WHERE CompanyName=@c AND ChallanNo='P1') AND NOT EXISTS (SELECT 1 FROM WarehouseStoreinwards WHERE companyname=@c AND itemcode='RAW05951' AND towarehouse='Bobbin Godown') AND NOT EXISTS (SELECT 1 FROM WareHouse WHERE CompanyName=@c AND ItemCode='RAW06298' AND WareHouseName='Raw Material Godown' AND ABS(StkInHand)>0.001) THEN 1 ELSE 0 END")) proofs.Add("refuseNoStock");
            if (await Has("SELECT CASE WHEN EXISTS (SELECT 1 FROM storeinwardspayment WHERE CompanyName=@c AND ChallanNo='P1' AND ISNULL(Cancel,'')<>'Cancelled' AND CONVERT(date, BillDate)=DATEADD(day, -6, @base)) AND NOT EXISTS (SELECT 1 FROM WarehouseStoreinwards WHERE companyname=@c AND itemcode='RAW05951' AND towarehouse='Bobbin Godown') THEN 1 ELSE 0 END")) proofs.Add("refuseBeforeReceipt");
            if (await Has("SELECT CASE WHEN EXISTS (SELECT 1 FROM storeinwardspayment WHERE CompanyName=@c AND ChallanNo='P1' AND ISNULL(Cancel,'')<>'Cancelled') AND EXISTS (SELECT 1 FROM WarehouseStoreinwards WHERE companyname=@c AND itemcode='RAW05951' AND towarehouse='Bobbin Godown' AND qty>=7000) AND EXISTS (SELECT 1 FROM WareHouse WHERE CompanyName=@c AND ItemCode='RAW06298' AND WareHouseName='Raw Material Godown' AND StkInHand BETWEEN 4199 AND 4201) THEN 1 ELSE 0 END")) proofs.Add("refuseCancelP1");
        }
        return proofs;
    }

    public async Task<(bool Ok, string Message)> ConfirmRefuseAsync(string proof, CancellationToken ct)
    {
        var proofs = await ProofsAsync(ct, dated: true);
        if (proofs.Contains(proof))
            return (true, "Save was refused. Stock is unchanged.");
        return proof switch
        {
            "refuseNoStock" => (false, "Tape must still be unsaved, and Raw Material PP must still be 0."),
            "refuseBeforeReceipt" => (false, "Purchase P1 must stay posted on its date, and tape must still be unsaved."),
            "refuseCancelP1" => (false, "Purchase P1 must stay posted, and Raw Material PP must still be 4,200."),
            _ => (false, "Unknown refusal step."),
        };
    }

    public async Task<string?> PurchaseSrNoAsync(CancellationToken ct)
    {
        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT TOP 1 SrNo FROM storeinwardspayment WHERE CompanyName=@c AND ChallanNo='P1' AND ISNULL(Cancel,'')<>'Cancelled' ORDER BY SrNo DESC";
        cmd.Parameters.Add("@c", SqlDbType.VarChar, 150).Value = Company;
        var value = await cmd.ExecuteScalarAsync(ct);
        return value == null || value == DBNull.Value ? null : Convert.ToString(value)?.Trim();
    }

    public async Task PrepareBailGateAsync(CancellationToken ct)
    {
        var gateDate = (await WalkBaseDateAsync(ct)).AddDays(-1);
        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            IF NOT EXISTS (SELECT 1 FROM ConsumptionMaster WHERE Companyname=@c AND PlantName='FIBC' AND ItemName='Wastage' AND CONVERT(date, Date)=@gate)
                INSERT INTO ConsumptionMaster (ItemName, Consumption, GroupNo, Date, PlantName, Companyname, Username)
                VALUES ('Wastage', 0, 0, @gate, 'FIBC', @c, 'tester');
            IF NOT EXISTS (SELECT 1 FROM FIBCTeamWiseProduction WHERE CompanyName=@c AND CONVERT(date, Sysdate)=@gate)
                INSERT INTO FIBCTeamWiseProduction (CompanyName, Sysdate, PartyName, MarketingOrdNo, PONO, Shift, TeamNo, NoofStitcher, BagPCS, BagWt, hodApprove, Deptt)
                VALUES (@c, @gate, 'ZZ Test Buyer', 'ZZ-MKT-1', 'ZZ-BO-1', 'A', 1, 0, 0, 0, 'Approved', 'FIBC');
            UPDATE Despatch.dbo.MarketingInvItem SET Qty = 20
            WHERE CompanyName=@c AND InvNo='ZZ-MKT-1' AND ItemNO='ZZ-MKT-1' AND ISNULL(Qty, 0) < 20;
            """;
        cmd.Parameters.Add("@c", SqlDbType.VarChar, 150).Value = Company;
        cmd.Parameters.Add("@gate", SqlDbType.Date).Value = gateDate;
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
