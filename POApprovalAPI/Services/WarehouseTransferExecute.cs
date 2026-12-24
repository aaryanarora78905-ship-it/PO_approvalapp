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
            foreach (var group in rolls.GroupBy(r => r.ItemCode.Trim(), StringComparer.OrdinalIgnoreCase))
            {
                if (group.Key.Length == 0) continue;
                await GodownStockAsOf.EnsureCanIssueAsync(
                    connection, tx, company, from, group.Key, group.Sum(r => r.NetWt), transferDate, ct, group.Key);
            }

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

    public async Task<object> GetFibcBailSetupAsync(
        string companyName, string? buyerOrderNo, string? partyName, DateTime? searchDate, CancellationToken ct)
    {
        var company = (companyName ?? "").Trim();
        if (company.Length == 0) throw new ArgumentException("Company is required.");
        var order = (buyerOrderNo ?? "").Trim();
        var party = (partyName ?? "").Trim();

        await using var connection = _database.CreateConnection();
        var parties = new Dictionary<string, Dictionary<string, HashSet<string>>>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"
SELECT buyername, buyerorderno, ItemNO
FROM Despatch.dbo.vw_ProductionCompAndMarkInvNo WITH (NOLOCK)
WHERE ProductionCompanyName = @co
  AND buyername IS NOT NULL AND LTRIM(RTRIM(buyername)) <> ''";
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var name = reader.GetString(0).Trim();
                var buyerOrder = reader.IsDBNull(1) ? "" : reader.GetString(1).Trim();
                var invoice = reader.IsDBNull(2) ? "" : reader.GetString(2).Trim();
                if (!parties.TryGetValue(name, out var orders))
                    parties[name] = orders = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
                if (!orders.TryGetValue(buyerOrder, out var invoices))
                    orders[buyerOrder] = invoices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (invoice.Length > 0) invoices.Add(invoice);
            }
        }

        var indent = "";
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "SELECT TOP 1 ISNULL(IndentCode, '') FROM FactoryInfo WHERE Name = @co";
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            indent = Convert.ToString(await cmd.ExecuteScalarAsync(ct))?.Trim() ?? "";
        }

        var nextIndex = 1;
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"
SELECT ISNULL(MAX(IndexNo), 0) + 1
FROM FIBCBailingEntry
WHERE CompanyName = @co AND (@bo = '' OR BuyerOrdNo = @bo)";
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            cmd.Parameters.Add("@bo", SqlDbType.VarChar, 100).Value = order;
            nextIndex = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
            if (nextIndex < 1) nextIndex = 1;
        }

        var recent = new List<object>();
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"
SELECT TOP 50 BailNo, BailPcs, BailWt, PalatWt, AvgBagWt, PartyBailNo, PartyName, BuyerOrdNo, MarketingOrdNo,
       CONVERT(varchar(10), SysDate, 23), vShift, Deptt, SalesReturnNo, TransId
FROM FIBCBailingEntry
WHERE CompanyName = @co
  AND (@party = '' OR PartyName = @party)
  AND (@bo = '' OR BuyerOrdNo = @bo)
  AND (@day IS NULL OR CAST(SysDate AS date) = @day)
ORDER BY TransId DESC";
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            cmd.Parameters.Add("@party", SqlDbType.VarChar, 150).Value = party;
            cmd.Parameters.Add("@bo", SqlDbType.VarChar, 100).Value = order;
            cmd.Parameters.Add("@day", SqlDbType.Date).Value = searchDate.HasValue ? searchDate.Value.Date : DBNull.Value;
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                recent.Add(new
                {
                    bailNo = reader.IsDBNull(0) ? "" : reader.GetString(0).Trim(),
                    bailPcs = reader.IsDBNull(1) ? 0 : Convert.ToDouble(reader.GetValue(1)),
                    bailWt = reader.IsDBNull(2) ? 0d : Convert.ToDouble(reader.GetValue(2)),
                    palletWt = reader.IsDBNull(3) ? 0d : Convert.ToDouble(reader.GetValue(3)),
                    avgBagWt = reader.IsDBNull(4) ? 0d : Convert.ToDouble(reader.GetValue(4)),
                    partyBailNo = reader.IsDBNull(5) ? "" : reader.GetString(5).Trim(),
                    partyName = reader.IsDBNull(6) ? "" : reader.GetString(6).Trim(),
                    buyerOrderNo = reader.IsDBNull(7) ? "" : reader.GetString(7).Trim(),
                    marketingOrderNo = reader.IsDBNull(8) ? "" : reader.GetString(8).Trim(),
                    date = reader.IsDBNull(9) ? "" : reader.GetString(9),
                    shift = reader.IsDBNull(10) ? "" : reader.GetString(10).Trim(),
                    deptt = reader.IsDBNull(11) ? "" : reader.GetString(11).Trim(),
                    salesReturnNo = reader.IsDBNull(12) ? "" : reader.GetString(12).Trim(),
                    transId = reader.IsDBNull(13) ? 0 : Convert.ToInt32(reader.GetValue(13)),
                });
            }
        }

        double wipKg = 0;
        await using (var wipCmd = connection.CreateCommand())
        {
            wipCmd.CommandText = @"
SELECT ISNULL(SUM(StkInHand), 0) FROM WareHouse
WHERE CompanyName = @co AND WareHouseName = 'FIBC Bag Godown' AND ItemCode = 'FIG00001'";
            wipCmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            wipKg = Convert.ToDouble(await wipCmd.ExecuteScalarAsync(ct));
        }

        return new
        {
            parties = parties.OrderBy(p => p.Key).Select(p => new
            {
                name = p.Key,
                orders = p.Value.OrderBy(o => o.Key).Select(o => new
                {
                    orderNo = o.Key,
                    invoices = o.Value.OrderBy(i => i).ToList(),
                }).ToList(),
            }).ToList(),
            nextBailNo = indent.Length == 0 ? "" : $"{indent}-BAIL-{nextIndex:00}",
            nextIndex,
            recent,
            wipKg,
        };
    }

    public byte[] FibcBailTemplate()
    {
        using var book = new ClosedXML.Excel.XLWorkbook();
        var sheet = book.AddWorksheet("Sheet1");
        var headers = new[]
        {
            "InwardCompanyName", "PartyName", "BuyerOrdNo", "MarketingOrdNo", "Bale No",
            "BailPcs", "BailWt", "PalatWt", "InvNo", "Shift", "OutWardComapnyName",
        };
        for (var i = 0; i < headers.Length; i++)
            sheet.Cell(1, i + 1).Value = headers[i];
        using var stream = new MemoryStream();
        book.SaveAs(stream);
        return stream.ToArray();
    }

    public List<object> ImportFibcBails(Stream file)
    {
        using var book = new ClosedXML.Excel.XLWorkbook(file);
        var sheet = book.Worksheets.First();
        var header = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var lastColumn = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
        for (var col = 1; col <= lastColumn; col++)
        {
            var name = sheet.Cell(1, col).GetString().Trim();
            if (name.Length > 0 && !header.ContainsKey(name)) header[name] = col;
        }
        string Cell(ClosedXML.Excel.IXLRow row, string name, int fallback)
        {
            var col = header.TryGetValue(name, out var found) ? found : fallback;
            if (col <= 0 || col > lastColumn) return "";
            var cell = row.Cell(col);
            return cell.DataType == ClosedXML.Excel.XLDataType.Number
                ? cell.GetDouble().ToString(System.Globalization.CultureInfo.InvariantCulture)
                : cell.GetString().Trim();
        }
        var lines = new List<object>();
        foreach (var row in sheet.RowsUsed().Skip(1))
        {
            var buyerOrder = Cell(row, "BuyerOrdNo", 3);
            if (buyerOrder.Length == 0) continue;
            var pcs = double.TryParse(Cell(row, "BailPcs", 6), out var pcsValue) ? pcsValue : 0;
            var weight = double.TryParse(Cell(row, "BailWt", 7), out var weightValue) ? weightValue : 0;
            var pallet = double.TryParse(Cell(row, "PalatWt", 8), out var palletValue) ? palletValue : 0;
            var bailNo = Cell(row, "Bale No", 5);
            lines.Add(new
            {
                companyName = Cell(row, "InwardCompanyName", 1),
                partyName = Cell(row, "PartyName", 2),
                buyerOrderNo = buyerOrder,
                marketingOrderNo = Cell(row, "MarketingOrdNo", 4),
                bailNo,
                bailPcs = pcs,
                bailWt = weight,
                palletWt = pallet,
                avgBagWt = pcs == 0 ? 0 : Math.Round(weight / pcs, 2),
                partyBailNo = bailNo,
                invoiceNo = Cell(row, "InvNo", 9),
                shift = Cell(row, "Shift", 10),
                fromCompany = Cell(row, "OutWardComapnyName", 11),
            });
        }
        return lines;
    }

    public async Task<WarehouseTransferExecuteResponse> ChangeFibcBailWeightAsync(
        string companyName, string buyerOrderNo, string bailNo, double bailWt, CancellationToken ct)
    {
        var company = (companyName ?? "").Trim();
        var order = (buyerOrderNo ?? "").Trim();
        var bail = (bailNo ?? "").Trim();
        if (company.Length == 0 || order.Length == 0) return Fail("Please enter value in buyerorder No");
        if (bail.Length == 0) return Fail("Please enter value in Bail No");
        if (bailWt <= 0) return Fail("Please enter value in Bail wt");
        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
UPDATE FIBCBailingEntry SET BailWt = @wt
WHERE CompanyName = @co AND BuyerOrdNo = @bo AND BailNo = @bail";
        cmd.Parameters.Add("@wt", SqlDbType.Float).Value = bailWt;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@bo", SqlDbType.VarChar, 100).Value = order;
        cmd.Parameters.Add("@bail", SqlDbType.VarChar, 50).Value = bail;
        var rows = await cmd.ExecuteNonQueryAsync(ct);
        return rows > 0
            ? new WarehouseTransferExecuteResponse { Success = true, Message = "updated succesfully" }
            : Fail("No bail matched that company, buyer order, and bail number.");
    }

    public async Task<WarehouseTransferExecuteResponse> ChangeFibcBailNumberAsync(
        string companyName, int transId, string bailNo, CancellationToken ct)
    {
        var company = (companyName ?? "").Trim();
        var bail = (bailNo ?? "").Trim();
        if (transId <= 0) return Fail("Please enter value in buyerorder No");
        if (bail.Length == 0) return Fail("Please enter value in Bail No");
        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
UPDATE FIBCBailingEntry SET BailNo = @bail
WHERE CompanyName = @co AND TransId = @id";
        cmd.Parameters.Add("@bail", SqlDbType.VarChar, 50).Value = bail;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@id", SqlDbType.Int).Value = transId;
        var rows = await cmd.ExecuteNonQueryAsync(ct);
        return rows > 0
            ? new WarehouseTransferExecuteResponse { Success = true, Message = "updated succesfully" }
            : Fail("No bail matched that company and trans id.");
    }

    public async Task<WarehouseTransferExecuteResponse> BailFibcAsync(FibcBailRequest request, CancellationToken ct)
    {
        var company = (request.CompanyName ?? "").Trim();
        var party = (request.PartyName ?? "").Trim();
        var buyerOrder = (request.BuyerOrderNo ?? "").Trim();
        var marketing = (request.MarketingOrderNo ?? "").Trim();
        var shift = string.IsNullOrWhiteSpace(request.Shift) ? "A" : request.Shift.Trim();
        var deptt = string.IsNullOrWhiteSpace(request.Deptt) ? "FIBC" : request.Deptt.Trim();
        var user = string.IsNullOrWhiteSpace(request.Username) ? "tester" : request.Username.Trim();
        var when = request.BailDate == default ? DateTime.Today : request.BailDate.Date;
        var inward = deptt.Equals("Inward", StringComparison.OrdinalIgnoreCase);
        var lines = request.Lines.Where(l => l.BailWt > 0 || l.BailPcs > 0 || !string.IsNullOrWhiteSpace(l.BailNo)).ToList();
        if (lines.Count == 0 && request.Qty > 0)
            lines.Add(new FibcBailLine { BailWt = request.Qty, BailPcs = 1 });
        if (company.Length == 0) return Fail("Company is required.");
        if (party.Length == 0) return Fail("Party name is required.");
        if (buyerOrder.Length == 0) return Fail("Buyer order no. is required.");
        if (!inward && marketing.Length == 0) return Fail("Marketing order no. is required.");
        if (lines.Count == 0) return Fail("Enter at least one bail.");
        var qty = lines.Sum(l => l.BailWt);
        if (qty <= 0) return Fail("Bail weight must be greater than zero.");
        var wastage = inward ? 0d : request.WastageKg;
        if (wastage < 0) return Fail("Wastage cannot be negative.");
        if (when > DateTime.Today) return Fail("Bail date cannot be after today.");

        await using var connection = _database.CreateConnection();
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        try
        {
            await using (var match = connection.CreateCommand())
            {
                match.Transaction = tx;
                match.CommandText = @"
SELECT COUNT(*) FROM Despatch.dbo.vw_ProductionCompAndMarkInvNo
WHERE ProductionCompanyName = @co AND buyername = @party AND buyerorderno = @bo
  AND (@mkt = '' OR ItemNO = @mkt)";
                match.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                match.Parameters.Add("@party", SqlDbType.VarChar, 150).Value = party;
                match.Parameters.Add("@bo", SqlDbType.VarChar, 100).Value = buyerOrder;
                match.Parameters.Add("@mkt", SqlDbType.VarChar, 100).Value = marketing;
                var found = Convert.ToInt32(await match.ExecuteScalarAsync(ct));
                if (found == 0)
                {
                    await tx.RollbackAsync(ct);
                    return Fail("Please select proper Marketing Ord No. and PO No. for Selected Party");
                }
            }

            var fg = "WIP00003";
            await using (var fgCmd = connection.CreateCommand())
            {
                fgCmd.Transaction = tx;
                fgCmd.CommandText = @"
SELECT TOP 1 MktItemCode FROM Despatch.dbo.Vw_MarketingInvoice
WHERE BuyerOrderNo = @bo AND ItemNO = @mkt AND ISNULL(MktItemCode, '') <> ''";
                fgCmd.Parameters.Add("@bo", SqlDbType.VarChar, 100).Value = buyerOrder;
                fgCmd.Parameters.Add("@mkt", SqlDbType.VarChar, 100).Value = marketing;
                var code = Convert.ToString(await fgCmd.ExecuteScalarAsync(ct))?.Trim();
                if (!string.IsNullOrWhiteSpace(code)) fg = code;
            }

            var indent = "";
            await using (var idCmd = connection.CreateCommand())
            {
                idCmd.Transaction = tx;
                idCmd.CommandText = "SELECT TOP 1 ISNULL(IndentCode, '') FROM FactoryInfo WHERE Name = @co";
                idCmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                indent = Convert.ToString(await idCmd.ExecuteScalarAsync(ct))?.Trim() ?? "";
            }
            if (indent.Length == 0)
            {
                await tx.RollbackAsync(ct);
                return Fail("This factory has no indent code, so a bail number cannot be formed.");
            }

            await using (var idxCmd = connection.CreateCommand())
            {
                idxCmd.Transaction = tx;
                idxCmd.CommandText = "SELECT ISNULL(MAX(IndexNo), 0) + 1 FROM FIBCBailingEntry WHERE CompanyName = @co AND BuyerOrdNo = @bo";
                idxCmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                idxCmd.Parameters.Add("@bo", SqlDbType.VarChar, 100).Value = buyerOrder;
                var next = Convert.ToInt32(await idxCmd.ExecuteScalarAsync(ct));
                if (next < 1) next = 1;
                foreach (var line in lines)
                {
                    if (string.IsNullOrWhiteSpace(line.BailNo))
                    {
                        line.BailNo = $"{indent}-BAIL-{next:00}";
                        next++;
                    }
                    if (line.BailPcs <= 0 || line.BailWt <= 0)
                    {
                        await tx.RollbackAsync(ct);
                        return Fail("Each bail needs pieces and a weight.");
                    }
                }
            }

            async Task<double> OnHand(string code)
            {
                await using var cmd = connection.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "SELECT ISNULL(SUM(StkInHand), 0) FROM WareHouse WHERE CompanyName = @co AND WareHouseName = 'FIBC Bag Godown' AND ItemCode = @ic";
                cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = code;
                return Convert.ToDouble(await cmd.ExecuteScalarAsync(ct));
            }
            if (!inward)
            {
                var yesterday = when.AddDays(-1);
                async Task<int> CountOn(string sql, DateTime day)
                {
                    await using var gate = connection.CreateCommand();
                    gate.Transaction = tx;
                    gate.CommandText = sql;
                    gate.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                    gate.Parameters.Add("@day", SqlDbType.Date).Value = day.Date;
                    return Convert.ToInt32(await gate.ExecuteScalarAsync(ct));
                }
                var todayWaste = await CountOn(@"
SELECT COUNT(*) FROM ConsumptionMaster
WHERE PlantName = 'FIBC' AND Companyname = @co AND CAST(Date AS date) = @day AND ItemName = 'Wastage'", when);
                if (todayWaste > 0)
                {
                    await tx.RollbackAsync(ct);
                    return Fail("You can't do entry, Consumption is already done for this date.");
                }
                var yesterdayWaste = await CountOn(@"
SELECT COUNT(*) FROM ConsumptionMaster
WHERE PlantName = 'FIBC' AND Companyname = @co AND CAST(Date AS date) = @day AND ItemName = 'Wastage'", yesterday);
                if (yesterdayWaste == 0)
                {
                    await tx.RollbackAsync(ct);
                    return Fail("You can't do entry, first of all do entry in consumption master for previous date for Wastage.");
                }
                var yesterdayProduction = await CountOn(@"
SELECT COUNT(*) FROM FIBCTeamWiseProduction
WHERE CompanyName = @co AND CAST(Sysdate AS date) = @day", yesterday);
                if (yesterdayProduction == 0)
                {
                    await tx.RollbackAsync(ct);
                    return Fail($"You can't do entry because You have not done entry on {yesterday:yyyy-MM-dd} date in FIBC Bag Production.");
                }

                var wip = await OnHand("FIG00001");
                if (wip + 0.001 < qty + wastage)
                {
                    await tx.RollbackAsync(ct);
                    return Fail($"FIBC WIP has {wip:0.###} kg in FIBC Bag Godown. Bailing and wastage need {qty + wastage:0.###} kg.");
                }
                try
                {
                    await GodownStockAsOf.EnsureCanIssueAsync(
                        connection, tx, company, "FIBC Bag Godown", "FIG00001", (decimal)(qty + wastage), when, ct, "FIBC WIP");
                }
                catch (InvalidOperationException ex)
                {
                    await tx.RollbackAsync(ct);
                    return Fail(ex.Message);
                }
            }

            foreach (var line in lines)
            {
                var index = 0;
                var parts = line.BailNo.Split('-');
                if (parts.Length > 0) int.TryParse(parts[^1], out index);
                await using var insert = connection.CreateCommand();
                insert.Transaction = tx;
                insert.CommandText = @"
INSERT INTO FIBCBailingEntry
    (CompanyName, SysDate, PartyName, MarketingOrdNo, BuyerOrdNo, BailNo, BailPcs, BailWt, PalatWt,
     Username, IndexNo, InvNo, AvgBagWt, vShift, PartyBailNo, FromComapnyName, SalesReturnNo, StoreInwardNo, FGItemCode, Deptt)
VALUES
    (@co, @dt, @party, @mkt, @bo, @bail, @pcs, @wt, @plt, @user, @idx, @inv, @avg, @shift, @pbail, @from, @sr, @inward, @fg, @deptt)";
                insert.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                insert.Parameters.Add("@dt", SqlDbType.DateTime).Value = when;
                insert.Parameters.Add("@party", SqlDbType.VarChar, 150).Value = party;
                insert.Parameters.Add("@mkt", SqlDbType.VarChar, 100).Value = marketing;
                insert.Parameters.Add("@bo", SqlDbType.VarChar, 100).Value = buyerOrder;
                insert.Parameters.Add("@bail", SqlDbType.VarChar, 50).Value = line.BailNo.Trim();
                insert.Parameters.Add("@pcs", SqlDbType.Int).Value = Convert.ToInt32(Math.Round(line.BailPcs));
                insert.Parameters.Add("@wt", SqlDbType.Float).Value = line.BailWt;
                insert.Parameters.Add("@plt", SqlDbType.Float).Value = line.PalletWt;
                insert.Parameters.Add("@user", SqlDbType.VarChar, 50).Value = user;
                insert.Parameters.Add("@idx", SqlDbType.Int).Value = index;
                insert.Parameters.Add("@inv", SqlDbType.VarChar, 50).Value = (request.InvoiceNo ?? "").Trim();
                insert.Parameters.Add("@avg", SqlDbType.Float).Value = line.AvgBagWt;
                insert.Parameters.Add("@shift", SqlDbType.VarChar, 10).Value = shift;
                insert.Parameters.Add("@pbail", SqlDbType.VarChar, 50).Value = (line.PartyBailNo ?? "").Trim();
                insert.Parameters.Add("@from", SqlDbType.VarChar, 150).Value = inward ? (request.FromCompany ?? "").Trim() : company;
                insert.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = (request.SalesReturnNo ?? "").Trim();
                insert.Parameters.Add("@inward", SqlDbType.VarChar, 50).Value = inward ? (request.StoreInwardNo ?? "").Trim() : "";
                insert.Parameters.Add("@fg", SqlDbType.VarChar, 50).Value = fg;
                insert.Parameters.Add("@deptt", SqlDbType.VarChar, 50).Value = deptt;
                await insert.ExecuteNonQueryAsync(ct);
            }

            if (!inward)
            {
                await using (var cons = connection.CreateCommand())
                {
                    cons.Transaction = tx;
                    cons.CommandText = @"
INSERT INTO ConsumptionMaster (ItemName, Consumption, GroupNo, Date, PlantName, Companyname, Username)
SELECT 'FIBC WIP', @q, ISNULL((SELECT MAX(GroupNo) FROM ConsumptionMaster WHERE Companyname = @co), 0) + 1, @dt, 'FIBC', @co, @user";
                    cons.Parameters.Add("@q", SqlDbType.Float).Value = qty;
                    cons.Parameters.Add("@dt", SqlDbType.DateTime).Value = when;
                    cons.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                    cons.Parameters.Add("@user", SqlDbType.VarChar, 50).Value = user;
                    await cons.ExecuteNonQueryAsync(ct);
                }
                await using (var cmd = connection.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = @"
UPDATE WareHouse SET StkInHand = ROUND(ISNULL(StkInHand, 0) - @q, 3)
WHERE CompanyName = @co AND WareHouseName = 'FIBC Bag Godown' AND ItemCode = 'FIG00001'
  AND ROUND(ISNULL(StkInHand, 0) - @q, 3) >= -0.0005;
IF @@ROWCOUNT <> 1
    THROW 50001, 'FIBC WIP in FIBC Bag Godown does not have enough stock for this bailing.', 1;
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

                if (wastage > 0)
                {
                    var wasteCode = "WIP00031";
                    var wasteName = "PP/HD Wastage/Scrap";
                    await using (var nameCmd = connection.CreateCommand())
                    {
                        nameCmd.Transaction = tx;
                        nameCmd.CommandText = "SELECT TOP 1 ItemName FROM item WHERE CompanyName = @co AND ItemCode = @ic";
                        nameCmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                        nameCmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = wasteCode;
                        var foundName = Convert.ToString(await nameCmd.ExecuteScalarAsync(ct))?.Trim();
                        if (!string.IsNullOrWhiteSpace(foundName)) wasteName = foundName;
                    }

                    await using (var wasteRow = connection.CreateCommand())
                    {
                        wasteRow.Transaction = tx;
                        wasteRow.CommandText = @"
INSERT INTO ConsumptionMaster (ItemName, Consumption, GroupNo, Date, PlantName, Companyname, Username)
SELECT 'Wastage', @q, ISNULL((SELECT MAX(GroupNo) FROM ConsumptionMaster WHERE Companyname = @co), 0) + 1, @dt, 'FIBC', @co, @user";
                        wasteRow.Parameters.Add("@q", SqlDbType.Float).Value = wastage;
                        wasteRow.Parameters.Add("@dt", SqlDbType.DateTime).Value = when;
                        wasteRow.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                        wasteRow.Parameters.Add("@user", SqlDbType.VarChar, 50).Value = user;
                        await wasteRow.ExecuteNonQueryAsync(ct);
                    }

                    await using (var wasteStock = connection.CreateCommand())
                    {
                        wasteStock.Transaction = tx;
                        wasteStock.CommandText = @"
UPDATE WareHouse SET StkInHand = ROUND(ISNULL(StkInHand, 0) - @q, 3)
WHERE CompanyName = @co AND WareHouseName = 'FIBC Bag Godown' AND ItemCode = 'FIG00001'
  AND ROUND(ISNULL(StkInHand, 0) - @q, 3) >= -0.0005;
IF @@ROWCOUNT <> 1
    THROW 50001, 'FIBC WIP in FIBC Bag Godown does not have enough stock for this wastage.', 1;
INSERT INTO WarehouseStoreoutwards (itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
SELECT 'FIG00001', ItemName, @q, 0, @dt, @co, 'FIBC Bag Godown', 'FIBC Plant' FROM Item WHERE CompanyName = @co AND ItemCode = 'FIG00001';
IF NOT EXISTS (SELECT 1 FROM WareHouse WHERE CompanyName = @co AND WareHouseName = 'Wastage Godown' AND ItemCode = @wc)
    INSERT INTO WareHouse (CompanyName, WareHouseName, ItemCode, ItemName, StkInHand)
    SELECT @co, 'Wastage Godown', ItemCode, ItemName, 0 FROM Item WHERE CompanyName = @co AND ItemCode = @wc;
UPDATE WareHouse SET StkInHand = ROUND(ISNULL(StkInHand, 0) + @q, 3)
WHERE CompanyName = @co AND WareHouseName = 'Wastage Godown' AND ItemCode = @wc;
INSERT INTO WarehouseStoreinwards (Itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
VALUES (@wc, @wn, @q, 0, @dt, @co, 'FIBC Plant', 'Wastage Godown');";
                        wasteStock.Parameters.Add("@q", SqlDbType.Float).Value = wastage;
                        wasteStock.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                        wasteStock.Parameters.Add("@dt", SqlDbType.DateTime).Value = when;
                        wasteStock.Parameters.Add("@wc", SqlDbType.VarChar, 50).Value = wasteCode;
                        wasteStock.Parameters.Add("@wn", SqlDbType.VarChar, 150).Value = wasteName;
                        await wasteStock.ExecuteNonQueryAsync(ct);
                    }
                }
            }

            await tx.CommitAsync(ct);
            return new WarehouseTransferExecuteResponse
            {
                Success = true,
                Message = inward
                    ? "Inward bails saved."
                    : wastage > 0
                        ? $"FIBC bailing posted. {qty:0.###} kg of FIBC WIP became bags and {wastage:0.###} kg went to Wastage Godown."
                        : "FIBC bailing posted. FIBC WIP was consumed and the bag was produced.",
                RollsTransferred = lines.Count,
            };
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
        if (t.Replace(" ", "").Equals("Needleloom", StringComparison.OrdinalIgnoreCase))
            return "NeedleLoom";
        return "Loom";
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
            cmd.CommandText = rollType.Equals("NeedleLoom", StringComparison.OrdinalIgnoreCase)
                ? @"
SELECT TOP 1 n.RollNo, n.FGITEMCODE, i.ItemName, n.Quality, r.fPendingQty, CAST(0 AS float), 'NeedleLoom',
       ISNULL(n.ReqGPM, 0), 'NeedleLoom', 'IN', '', '', CAST(0 AS float), CAST(0 AS float), n.RollNo,
       ISNULL(n.PartyName, ''), ISNULL(n.MarketingOrdNo, ''), ISNULL(CAST(n.Size AS varchar(50)), ''),
       ISNULL(n.Color, ''), CAST(0 AS float), CAST(0 AS float), ISNULL(n.Remarks, '')
FROM misneedleloomproductionentry n
INNER JOIN Prod_RMD_InOut r ON r.iSrNo = (
    SELECT MAX(isrno) FROM Prod_RMD_InOut
    WHERE vCompanyName = n.CompanyName AND vItemCode = n.RollNo AND vType = 'NeedleLoom')
INNER JOIN Item i ON i.CompanyName = n.CompanyName AND i.ItemCode = n.FGITEMCODE
WHERE n.CompanyName = @co AND n.RollNo = @roll AND r.vToGodown = @wh
  AND ROUND(ISNULL(r.fPendingQty, 0), 2) > 0"
                : @"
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