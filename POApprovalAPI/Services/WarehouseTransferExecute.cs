using System.Data;
using Microsoft.Data.SqlClient;
using POApprovalAPI.Models;

namespace POApprovalAPI.Services;

public partial class WarehouseTransferService
{
    public async Task<WarehouseTransferExecuteResponse> ExecuteTransferAsync(
        WarehouseTransferExecuteRequest request,
        CancellationToken ct = default)
    {
        var company = (request.CompanyName ?? "").Trim();
        var from = (request.FromGodown ?? "").Trim();
        var to = (request.ToGodown ?? "").Trim();
        var rollType = NormalizeRollType(request.RollType);
        if (!request.ConfirmWrite)
            return Fail("Set confirmWrite to post this transfer.");
        if (company.Length == 0 || from.Length == 0 || to.Length == 0)
            return Fail("Company, from godown, and to godown are required.");
        if (from.Equals(to, StringComparison.OrdinalIgnoreCase))
            return Fail("From and to godown must differ.");
        if (request.RollNos.Count == 0)
            return Fail("Select at least one roll.");

        if (to.Equals("Despatch Godown", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(request.DespatchPartyName))
                return Fail("Despatch transfer requires party name.");
            if (string.IsNullOrWhiteSpace(request.DespatchPurpose))
                return Fail("Despatch transfer requires purpose.");
            if (string.IsNullOrWhiteSpace(request.DespatchType))
                return Fail("Despatch transfer requires type.");
        }

        var transferDate = request.TransferDate.Date;
        if (transferDate > DateTime.Today)
            return Fail("Transfer date cannot be in the future.");

        await using var connection = _database.CreateConnection();
        if (!await IsProductionDateOpenAsync(connection, company, transferDate, ct))
            return Fail("Production entry is frozen for this date.");

        var user = string.IsNullOrWhiteSpace(request.UserName) ? "PO.Portal" : request.UserName.Trim();
        var rolls = await LoadRollDetailsAsync(connection, company, from, rollType, request.RollNos, ct);
        if (rolls.Count != request.RollNos.Count)
            return Fail("One or more rolls are not available at the source godown.");

        var status = "Approved";
        var packingListNo = "";

        var rmd = BuildRmdTable();
        var despatch = BuildDespatchTable();
        var loomIssue = BuildLoomIssueTable();
        var needleIssue = BuildNeedleIssueTable();

        foreach (var roll in rolls)
        {
            rmd.Rows.Add(
                company, (double)roll.NetWt, from, to, roll.RollNo, roll.Quality, transferDate,
                (double)roll.ReqGsm, (double)roll.Metre, user, roll.Status, roll.Category, roll.RollType,
                status, (double)roll.NetWt, roll.ItemCode);

            if (to.Equals("Despatch Godown", StringComparison.OrdinalIgnoreCase))
            {
                despatch.Rows.Add(
                    roll.RollNo, roll.Quality, roll.Mesh, roll.ReqGsm.ToString(), roll.Sector,
                    (double)roll.Metre, (double)roll.GrossWt, (double)roll.TareWt, (double)roll.NetWt,
                    (double)roll.ActualGpm, (double)roll.ActualGsm, roll.Remarks, company, transferDate,
                    request.DespatchPartyName, request.DespatchInvNo ?? "", request.DespatchPurpose, user,
                    request.DespatchType, roll.Category, request.DespatchMainRemarks ?? "", roll.Marking,
                    roll.PartyName, roll.MarketingOrderNo, "", "", roll.ItemCode);
            }

            if (to.Equals("Cutting Godown", StringComparison.OrdinalIgnoreCase))
            {
                if (roll.Status.Equals("Loom", StringComparison.OrdinalIgnoreCase))
                {
                    loomIssue.Rows.Add(roll.RollNo, roll.Quality, roll.Mesh, (double)roll.ReqGsm, roll.Sector,
                        (double)roll.Metre, (double)roll.GrossWt, (double)roll.TareWt, (double)roll.NetWt,
                        (double)roll.ActualGpm, (double)roll.ActualGsm, roll.Remarks, company, transferDate, to, user,
                        roll.RollType, roll.Category, "Yes");
                }
                else if (roll.Status.Equals("NeedleLoom", StringComparison.OrdinalIgnoreCase))
                {
                    needleIssue.Rows.Add(roll.RollNo, roll.Size, roll.ActualGpm.ToString(), roll.Color, roll.Marking,
                        roll.Quality, (double)roll.NetWt, roll.Remarks, company, transferDate, to, "Yes");
                }
            }
        }

        var rollCsv = "," + string.Join(",", rolls.Select(r => r.RollNo)) + ",";
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        try
        {
            if (to.Equals("Despatch Godown", StringComparison.OrdinalIgnoreCase))
            {
                packingListNo = await GeneratePackingListNoAsync(connection, company, ct, tx);
                foreach (DataRow row in despatch.Rows)
                    row["PACKINGLISTNO"] = packingListNo;
            }

            await using (var cmd = connection.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "SP_Prod_RMD_transaction";
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.CommandTimeout = TimeoutSeconds;
                cmd.Parameters.Add(new SqlParameter("@TempRMDInOut", SqlDbType.Structured)
                {
                    TypeName = "dbo.Prod_TblValueRMD_inOut",
                    Value = rmd,
                });
                cmd.Parameters.Add(new SqlParameter("@TempMISRollforDespatch", SqlDbType.Structured)
                {
                    TypeName = "dbo.Prod_TblValueMISRollforDespatch",
                    Value = despatch,
                });
                cmd.Parameters.Add(new SqlParameter("@TempMISRollIssue", SqlDbType.Structured)
                {
                    TypeName = "dbo.Prod_TblValueMISRollIssue",
                    Value = loomIssue,
                });
                cmd.Parameters.Add(new SqlParameter("@TempMISRollNloom", SqlDbType.Structured)
                {
                    TypeName = "dbo.Prod_TblValueMISRollNloom",
                    Value = needleIssue,
                });
                await cmd.ExecuteNonQueryAsync(ct);
            }

            if (from.Equals("Cutting Godown", StringComparison.OrdinalIgnoreCase))
            {
                await UpdateCuttingVisibilityAsync(connection, tx, company, rollCsv, rollType, false, ct);
            }
            else if (to.Equals("Cutting Godown", StringComparison.OrdinalIgnoreCase))
            {
                await UpdateCuttingVisibilityAsync(connection, tx, company, rollCsv, rollType, true, ct);
            }

            if (to.Equals("Despatch Godown", StringComparison.OrdinalIgnoreCase))
                await ApplyDespatchInvoiceRuleAsync(connection, tx, company, from, despatch, transferDate, ct);
            else
                await ApplyStandardWarehouseMovesAsync(connection, tx, company, from, to, rollType, rolls.Select(r => r.RollNo).ToList(), status, ct);

            if (to.Equals("Wastage Godown", StringComparison.OrdinalIgnoreCase)
                || to.Equals("FIBC Bag Godown", StringComparison.OrdinalIgnoreCase)
                || to.Equals("Small Bag Godown", StringComparison.OrdinalIgnoreCase))
                await ApplyConvertedItemAsync(connection, tx, company, to, rolls.Sum(r => (double)r.NetWt), transferDate, ct);

            await tx.CommitAsync(ct);
            return new WarehouseTransferExecuteResponse
            {
                Success = true,
                Message = "Transfer posted.",
                RollsTransferred = rolls.Count,
                PackingListNo = packingListNo.Length > 0 ? packingListNo : null,
            };
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(ct);
            return Fail(ex.Message);
        }
    }

    public async Task<WarehouseTransferExecuteResponse> BailFibcAsync(FibcBailRequest request, CancellationToken ct)
    {
        var company = (request.CompanyName ?? "").Trim();
        var qty = request.Qty;
        var when = request.BailDate == default ? DateTime.Today : request.BailDate.Date;
        if (company.Length == 0) return Fail("Company is required.");
        if (qty <= 0) return Fail("Quantity must be greater than zero.");

        await using var connection = _database.CreateConnection();
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        try
        {
            async Task<double> OnHand(string code)
            {
                await using var cmd = connection.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "SELECT ISNULL(SUM(StkInHand), 0) FROM WareHouse WHERE CompanyName = @co AND WareHouseName = 'FIBC Bag Godown' AND ItemCode = @ic";
                cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = code;
                return Convert.ToDouble(await cmd.ExecuteScalarAsync(ct));
            }
            var wip = await OnHand("FIG00001");
            if (wip + 0.001 < qty)
            {
                await tx.RollbackAsync(ct);
                return Fail($"FIBC WIP has {wip:0.###} kg in FIBC Bag Godown. Bailing cannot take {qty:0.###} kg.");
            }
            await using (var cmd = connection.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"
UPDATE WareHouse SET StkInHand = ROUND(ISNULL(StkInHand, 0) - @q, 3)
WHERE CompanyName = @co AND WareHouseName = 'FIBC Bag Godown' AND ItemCode = 'FIG00001';
INSERT INTO WarehouseStoreoutwards (itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
SELECT 'FIG00001', ItemName, @q, 0, @dt, @co, 'FIBC Bag Godown', 'Bailing' FROM Item WHERE CompanyName = @co AND ItemCode = 'FIG00001';
UPDATE WareHouse SET StkInHand = ROUND(ISNULL(StkInHand, 0) + @q, 3)
WHERE CompanyName = @co AND WareHouseName = 'FIBC Bag Godown' AND ItemCode = 'WIP00003';
INSERT INTO WarehouseStoreinwards (Itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
SELECT 'WIP00003', ItemName, @q, 0, @dt, @co, 'FIBC Plant', 'FIBC Bag Godown' FROM Item WHERE CompanyName = @co AND ItemCode = 'WIP00003';";
                cmd.Parameters.Add("@q", SqlDbType.Float).Value = qty;
                cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                cmd.Parameters.Add("@dt", SqlDbType.DateTime).Value = when;
                await cmd.ExecuteNonQueryAsync(ct);
            }
            await tx.CommitAsync(ct);
            return new WarehouseTransferExecuteResponse { Success = true, Message = "FIBC bailing posted. FIBC WIP was consumed and the bag was produced." };
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(ct);
            return Fail(ex.Message);
        }
    }

    private static WarehouseTransferExecuteResponse Fail(string message)
        => new() { Success = false, Message = message };

    private static string NormalizeRollType(string? rollType)
    {
        var t = (rollType ?? "Loom").Trim();
        if (t.Equals("Needleloom", StringComparison.OrdinalIgnoreCase))
            return "NeedleLoom";
        return t.Equals("NeedleLoom", StringComparison.OrdinalIgnoreCase) ? "NeedleLoom" : "Loom";
    }

    private async Task<List<RollDetail>> LoadRollDetailsAsync(
        SqlConnection connection,
        string company,
        string fromGodown,
        string rollType,
        List<string> rollNos,
        CancellationToken ct)
    {
        var list = new List<RollDetail>();
        foreach (var raw in rollNos.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var rollNo = raw.Trim();
            if (rollNo.Length == 0) continue;
            await using var cmd = connection.CreateCommand();
            cmd.CommandTimeout = TimeoutSeconds;
            cmd.CommandText = @"
SELECT TOP 1 RollNo, FGItemCode, FGItemname, Quality, fPendingQty AS NetWt, Metre, status,
       ISNULL(ReqGSM, 0) AS ReqGSM, ISNULL(RollType, '') AS RollType, ISNULL(Category, '') AS Category,
       ISNULL(Mesh, '') AS Mesh, ISNULL(Sector, '') AS Sector, ISNULL(GrossWt, 0) AS GrossWt,
       ISNULL(TareWT, 0) AS TareWT, ISNULL(Marking, '') AS Marking, ISNULL(PartyName, '') AS PartyName,
       ISNULL(MarketingOrderno, '') AS MarketingOrderno, ISNULL(Size, '') AS Size, ISNULL(Color, '') AS Color,
       ISNULL(ActualGPM, 0) AS ActualGPM, ISNULL(ActualGSM, 0) AS ActualGSM, ISNULL(Remarks, '') AS Remarks
FROM vw_Prod_BeforeRMD WITH (NOLOCK)
WHERE companyname = @co
  AND (CASE WHEN vToGodown IS NULL THEN Location ELSE vToGodown END) = @wh
  AND status = @rtype
  AND ISNULL(CuttingRollNo, RollNo) = @roll
  AND (CuttingRollNo LIKE '%CUT' OR CuttingRollNo IS NULL)
  AND ISNULL(vStatus, 'Approved') = 'Approved'
  AND ROUND(fPendingQty, 2) > 0";
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            cmd.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = fromGodown;
            cmd.Parameters.Add("@rtype", SqlDbType.VarChar, 20).Value = rollType;
            cmd.Parameters.Add("@roll", SqlDbType.VarChar, 80).Value = rollNo;
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                continue;
            list.Add(new RollDetail
            {
                RollNo = Text(r, 0),
                ItemCode = Text(r, 1),
                ItemName = Text(r, 2),
                Quality = Text(r, 3),
                NetWt = Num(r, 4),
                Metre = Num(r, 5),
                Status = Text(r, 6).Length == 0 ? rollType : Text(r, 6),
                ReqGsm = Num(r, 7),
                RollType = Text(r, 8),
                Category = Text(r, 9),
                Mesh = Text(r, 10),
                Sector = Text(r, 11),
                GrossWt = Num(r, 12),
                TareWt = Num(r, 13),
                Marking = Text(r, 14),
                PartyName = Text(r, 15),
                MarketingOrderNo = Text(r, 16),
                Size = Text(r, 17),
                Color = Text(r, 18),
                ActualGpm = Num(r, 19),
                ActualGsm = Num(r, 20),
                Remarks = Text(r, 21),
            });
        }
        return list;
    }

    private static DataTable BuildRmdTable()
    {
        var dt = new DataTable();
        dt.Columns.Add("vcompanyname", typeof(string));
        dt.Columns.Add("iqty", typeof(double));
        dt.Columns.Add("vfromgodown", typeof(string));
        dt.Columns.Add("vtogodown", typeof(string));
        dt.Columns.Add("vitemcode", typeof(string));
        dt.Columns.Add("vitemname", typeof(string));
        dt.Columns.Add("dsysdate", typeof(DateTime));
        dt.Columns.Add("iactualgsm", typeof(double));
        dt.Columns.Add("imeter", typeof(double));
        dt.Columns.Add("vusername", typeof(string));
        dt.Columns.Add("vType", typeof(string));
        dt.Columns.Add("vCategory", typeof(string));
        dt.Columns.Add("vRollType", typeof(string));
        dt.Columns.Add("vStatus", typeof(string));
        dt.Columns.Add("fPendingQty", typeof(double));
        dt.Columns.Add("FGITEMCODE", typeof(string));
        return dt;
    }

    private static DataTable BuildDespatchTable() => BuildDespatchTableSchema();
    private static DataTable BuildLoomIssueTable() => BuildLoomIssueTableSchema();
    private static DataTable BuildNeedleIssueTable() => BuildNeedleIssueTableSchema();

    private sealed class RollDetail
    {
        public string RollNo { get; set; } = "";
        public string ItemCode { get; set; } = "";
        public string ItemName { get; set; } = "";
        public string Quality { get; set; } = "";
        public decimal NetWt { get; set; }
        public decimal Metre { get; set; }
        public string Status { get; set; } = "";
        public decimal ReqGsm { get; set; }
        public string RollType { get; set; } = "";
        public string Category { get; set; } = "";
        public string Mesh { get; set; } = "";
        public string Sector { get; set; } = "";
        public decimal GrossWt { get; set; }
        public decimal TareWt { get; set; }
        public string Marking { get; set; } = "";
        public string PartyName { get; set; } = "";
        public string MarketingOrderNo { get; set; } = "";
        public string Size { get; set; } = "";
        public string Color { get; set; } = "";
        public decimal ActualGpm { get; set; }
        public decimal ActualGsm { get; set; }
        public string Remarks { get; set; } = "";
    }
}