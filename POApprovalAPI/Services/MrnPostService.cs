using System.Data;
using Microsoft.Data.SqlClient;
using POApprovalAPI.Models;

namespace POApprovalAPI.Services;

/// <summary>
/// Posts one store-inward the way the MM forms do: header, lines, godown stock,
/// and a warehouse-store row. Roll Material then follows the vendor.
/// </summary>
public class MrnPostService
{
    private readonly DatabaseService _database;

    public MrnPostService(DatabaseService database) => _database = database;

    public async Task<MrnEntryLookups> LookupsAsync(string companyName, CancellationToken ct = default)
    {
        var company = (companyName ?? "").Trim();
        if (company.Length == 0)
            throw new ArgumentException("Company is required.");

        var result = new MrnEntryLookups();
        await using var connection = _database.CreateConnection();

        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"
SELECT v.FirmName, CASE WHEN i.FirmName IS NULL THEN 0 ELSE 1 END, ISNULL(v.NewGSTNo, '')
FROM Vendor v WITH (NOLOCK)
LEFT JOIN InternalVendor i WITH (NOLOCK) ON i.FirmName = v.FirmName
WHERE ISNULL(v.IsClosed, 0) = 0
ORDER BY v.FirmName";
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                result.Vendors.Add(new MrnVendorOption
                {
                    FirmName = r.GetString(0).Trim(),
                    IsInternal = r.GetInt32(1) == 1,
                    Gstin = r.GetString(2).Trim(),
                });
            }
        }

        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"
SELECT ItemCode, ItemName, ISNULL(Unit, ''), ISNULL(CAST(hsncode AS varchar(50)), ''), CAST(ISNULL(Rate, 0) AS decimal(18,2))
FROM Item WITH (NOLOCK)
WHERE CompanyName = @co
ORDER BY ItemCode";
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var code = r.GetString(0).Trim();
                result.Items.Add(new MrnItemOption
                {
                    ItemCode = code,
                    ItemName = r.GetString(1).Trim(),
                    Unit = r.GetString(2).Trim(),
                    LoomType = LoomTypeFor(code),
                    Hsn = r.GetString(3).Trim(),
                    Rate = r.GetDecimal(4),
                });
            }
        }

        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"
SELECT DISTINCT WareHouseName
FROM WareHouse WITH (NOLOCK)
WHERE CompanyName = @co AND ISNULL(WareHouseName, '') <> ''
ORDER BY WareHouseName";
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                result.Godowns.Add(r.GetString(0).Trim());
        }

        await TryListAsync(connection, "SELECT DISTINCT depttname FROM ItemDeptt WITH (NOLOCK) WHERE ISNULL(depttname,'')<>'' ORDER BY depttname", result.Departments, ct);
        await TryListAsync(connection, "SELECT DISTINCT ReportType FROM CategoryMaster WITH (NOLOCK) WHERE ISNULL(ReportType,'')<>'' ORDER BY ReportType", result.ReportTypes, ct);
        await TryListAsync(connection, "SELECT DISTINCT PaymentTermName FROM paymenttermsmaster WITH (NOLOCK) WHERE Type='Purchase' AND ISNULL(PaymentTermName,'')<>'' ORDER BY PaymentTermName", result.PaymentTerms, ct);
        await TryListAsync(connection, "SELECT DISTINCT category FROM categorymaster WITH (NOLOCK) WHERE ISNULL(category,'')<>'' ORDER BY category", result.Categories, ct);
        try
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT DISTINCT category, subcategory FROM categorymaster WITH (NOLOCK) WHERE ISNULL(subcategory,'')<>''";
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                result.SubCategories.Add(new MrnSubCategoryOption
                {
                    Category = r.IsDBNull(0) ? "" : r.GetString(0).Trim(),
                    SubCategory = r.IsDBNull(1) ? "" : r.GetString(1).Trim(),
                });
        }
        catch
        {
            // Category list is optional on a database that has no category master.
        }

        return result;
    }

    public async Task<(List<MrnPostRoll> Rolls, string Message)> InternalRollsAsync(
        string companyName, string billNo, string itemCode, string loomType, CancellationToken ct = default)
    {
        var company = (companyName ?? "").Trim();
        var bill = (billNo ?? "").Trim();
        var item = (itemCode ?? "").Trim();
        var loom = (loomType ?? "").Trim();
        if (company.Length == 0 || bill.Length == 0 || item.Length == 0)
            return ([], "Company, bill number, and item are required.");
        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
SELECT RollNo, CAST(ISNULL(NetWt, 0) AS float)
FROM vw_Prod_OutsideRollInternal WITH (NOLOCK)
WHERE RTRIM(ReceivingCompany) = RTRIM(@co)
  AND RTRIM(Invno) = RTRIM(@bill)
  AND FGItemCode = @item
  AND LoomType = @loom";
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 200).Value = company;
        cmd.Parameters.Add("@bill", SqlDbType.VarChar, 80).Value = bill;
        cmd.Parameters.Add("@item", SqlDbType.VarChar, 50).Value = item;
        cmd.Parameters.Add("@loom", SqlDbType.VarChar, 20).Value = loom;
        var rolls = new List<MrnPostRoll>();
        try
        {
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var roll = reader.IsDBNull(0) ? "" : reader.GetString(0).Trim();
                var net = reader.IsDBNull(1) ? 0 : reader.GetDouble(1);
                if (roll.Length > 0 && net > 0)
                    rolls.Add(new MrnPostRoll { ItemCode = item, RollNo = roll, NetWt = net });
            }
        }
        catch (Exception ex)
        {
            return ([], ex.Message);
        }
        return (rolls, rolls.Count == 0 ? $"No rolls found for {item} on bill {bill}." : "");
    }

    public async Task<MrnPostResult> PostAsync(MrnPostRequest request, CancellationToken ct = default)
    {
        var form = (request.Form ?? "").Trim();
        var company = (request.CompanyName ?? "").Trim();
        var party = (request.PartyName ?? "").Trim();
        var document = (request.DocumentNo ?? "").Trim();
        var headerGodown = (request.GodownName ?? "").Trim();
        var bill = (request.BillNo ?? "").Trim();
        var challan = (request.ChallanNo ?? "").Trim();
        var user = string.IsNullOrWhiteSpace(request.UserName) ? "tester" : request.UserName.Trim();
        var billDate = (request.BillDate ?? DateTime.Today).Date;
        var spec = SpecFor(form);

        if (company.Length == 0 || party.Length == 0)
            return Fail("Company and party are required.");
        if (bill.Length == 0 || challan.Length == 0)
            return Fail("Bill number and challan number are required.");
        if (spec.NeedsDocument && document.Length == 0)
            return Fail(spec.DocumentLabel + " is required on this form.");

        var lines = request.Lines
            .Where(l => !string.IsNullOrWhiteSpace(l.ItemCode) && l.Qty > 0)
            .Select(l => new MrnPostLine
            {
                ItemCode = l.ItemCode!.Trim(),
                Qty = l.Qty,
                ChallanQty = l.ChallanQty,
                RecdQty = l.RecdQty,
                NetWt = l.NetWt,
                Rate = l.Rate,
                IndentSubCode = string.IsNullOrWhiteSpace(l.IndentSubCode) ? spec.IndentSubCode : l.IndentSubCode.Trim(),
                JobworkCode = l.JobworkCode,
                GodownName = string.IsNullOrWhiteSpace(l.GodownName) ? headerGodown : l.GodownName.Trim(),
                Purpose = l.Purpose,
                LineRemarks = l.LineRemarks,
                HsnCode = l.HsnCode,
                QtyPcs = l.QtyPcs,
                CgstPer = l.CgstPer,
                CgstAmount = l.CgstAmount,
                SgstPer = l.SgstPer,
                SgstAmount = l.SgstAmount,
                IgstPer = l.IgstPer,
                IgstAmount = l.IgstAmount,
                PurchaseTransId = l.PurchaseTransId,
            })
            .ToList();
        if (lines.Count == 0)
            return Fail("Add at least one item with a quantity.");
        if (lines.Any(l => string.IsNullOrWhiteSpace(l.GodownName)))
            return Fail("Each line needs a godown.");
        var godown = lines[0].GodownName!;

        await using var connection = _database.CreateConnection();

        if (!await PartyOpenAsync(connection, party, ct))
            return Fail("Party is missing or closed in Vendor.");
        if (!await MsmeSetAsync(connection, party, ct))
            return Fail("MSME is not set on this vendor. The MRN form stops until Vendor Master has MSME.");
        if (!await LedgerExistsAsync(connection, company, party, ct))
            return Fail("No account ledger for this vendor on this company.");

        var internalVendor = await IsInternalAsync(connection, party, ct);
        var loomLines = lines
            .Where(l => l.GodownName!.Contains("Roll Material", StringComparison.OrdinalIgnoreCase) && LoomTypeFor(l.ItemCode!).Length > 0)
            .ToList();

        var rolls = request.Rolls
            .Where(r => !string.IsNullOrWhiteSpace(r.RollNo) && r.NetWt > 0)
            .ToList();
        var rollMode = "none";
        if (loomLines.Count > 0)
        {
            rollMode = internalVendor ? "internal" : "outside";
            if (rolls.Count == 0)
                return Fail(internalVendor
                    ? "Internal vendor on Roll Material needs the despatch rolls ticked. Ticked kg must equal the MRN kg."
                    : "Outside vendor on Roll Material needs each roll typed, or imported from the sheet. Entered kg must equal the MRN kg.");
            foreach (var line in loomLines)
            {
                var tick = rolls.Where(r => string.Equals(r.ItemCode?.Trim(), line.ItemCode, StringComparison.OrdinalIgnoreCase))
                    .Sum(r => r.NetWt);
                if (Math.Abs(tick - line.Qty) > 0.05)
                    return Fail($"Roll kg for {line.ItemCode} is {tick:0.###}. It must match the MRN kg {line.Qty}.");
            }
        }

        var poNo = spec.PoNo(document);
        var indentNo = spec.IndentNo(document);
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        try
        {
            var sr = await NextSrNoAsync(connection, tx, ct);
            var mr = sr;
            await InsertPaymentAsync(connection, tx, sr, mr, poNo, indentNo, spec.ReportType, company, party, godown, bill, challan, user, billDate, request, ct);
            var index = 1;
            foreach (var line in lines)
            {
                var item = await ItemAsync(connection, tx, company, line.ItemCode!, ct);
                if (item == null)
                {
                    await tx.RollbackAsync(ct);
                    return Fail($"Item {line.ItemCode} is not on this company.");
                }
                await InsertLineAsync(connection, tx, sr, poNo, company, user, billDate, item, line, index, ct);
                await MrnGodownStock.ApplyStockDeltaAsync(connection, tx, company, line.ItemCode!, item.Unit, line.GodownName!, line.Qty, ct);
                await InsertStoreMovementAsync(connection, tx, company, item, line.GodownName!, line, billDate, ct);
                await MrnGodownStock.EnsureMrnLineGodownTableAsync(connection, tx, ct);
                await SaveLineGodownAsync(connection, tx, sr, line.ItemCode!, line.IndentSubCode ?? "No Subcode", line.GodownName!, ct);
                await InsertJobInSelfReturnAsync(connection, tx, company, party, sr, billDate, request, item, line, ct);
                index++;
            }

            if (rollMode is "outside" or "internal")
            {
                foreach (var roll in rolls)
                {
                    var code = (roll.ItemCode ?? "").Trim();
                    var loom = LoomTypeFor(code);
                    if (loom.Length == 0)
                        continue;
                    var rollGodown = lines.FirstOrDefault(l => string.Equals(l.ItemCode, code, StringComparison.OrdinalIgnoreCase))?.GodownName ?? godown;
                    await InsertOutsideRollAsync(connection, tx, loom, company, party, bill, sr, user, billDate, code, roll, ct);
                    await InsertRollMoveAsync(connection, tx, company, roll.RollNo!.Trim(), code, loom, rollGodown, roll.NetWt, user, billDate, ct);
                }
            }

            await tx.CommitAsync(ct);
            var modeNote = rollMode switch
            {
                "internal" => " Ticked despatch rolls were written.",
                "outside" => " Outside rolls were written.",
                _ => "",
            };
            return new MrnPostResult
            {
                Success = true,
                SrNo = sr,
                MrNo = mr,
                IsInternalVendor = internalVendor,
                RollMode = rollMode,
                Message = spec.Title + " saved. Inward " + sr + "." + modeNote,
            };
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<MrnPostResult> CancelAsync(string srNo, MrnCancelRequest request, CancellationToken ct = default)
    {
        var sr = (srNo ?? "").Trim();
        var company = (request.CompanyName ?? "").Trim();
        if (sr.Length == 0 || company.Length == 0)
            return Fail("MRN number and company are required.");

        await using var connection = _database.CreateConnection();
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        try
        {
            string godown;
            DateTime receiptDate;
            await using (var cmd = connection.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"
SELECT TOP 1 ISNULL(GodownName, ''), ISNULL(Cancel, ''), CAST(ISNULL(BillDate, sysdate) AS date)
FROM storeinwardspayment WITH (UPDLOCK)
WHERE SrNo = @sr AND CompanyName = @co";
                cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
                cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct))
                {
                    await tx.RollbackAsync(ct);
                    return Fail("MRN not found for this company.");
                }
                if (r.GetString(1).Equals("Cancelled", StringComparison.OrdinalIgnoreCase))
                {
                    await tx.RollbackAsync(ct);
                    return Fail("This MRN is already cancelled.");
                }
                godown = r.GetString(0).Trim();
                receiptDate = r.GetDateTime(2).Date;
            }

            var lines = new List<(string Code, string Unit, double Qty, string Name)>();
            await using (var cmd = connection.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"
SELECT ItemCode, ISNULL(Unit, ''), ISNULL(AcceptedQty, 0), ISNULL(ItemName, '')
FROM storeinwards WHERE SrNo = @sr AND companyname = @co";
                cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
                cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                    lines.Add((r.GetString(0).Trim(), r.GetString(1).Trim(), Convert.ToDouble(r.GetValue(2)), r.GetString(3).Trim()));
            }

            foreach (var line in lines)
            {
                if (!MrnGodownStock.IsStoreBook(godown))
                {
                    try
                    {
                        await GodownStockAsOf.EnsureCanIssueAsync(
                            connection, tx, company, godown, line.Code, (decimal)line.Qty, receiptDate, ct, line.Name);
                    }
                    catch (InvalidOperationException ex)
                    {
                        await tx.RollbackAsync(ct);
                        return Fail(ex.Message);
                    }
                }
                await MrnGodownStock.ApplyStockDeltaAsync(connection, tx, company, line.Code, line.Unit, godown, -line.Qty, ct);
                await using var cmd = connection.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = @"
INSERT INTO WarehouseStoreoutwards (itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
VALUES (@ic, @name, @qty, 0, @dt, @co, @from, 'Stock Adjustment')";
                cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = line.Code;
                cmd.Parameters.Add("@name", SqlDbType.VarChar, 600).Value = line.Name;
                cmd.Parameters.Add("@qty", SqlDbType.Float).Value = line.Qty;
                cmd.Parameters.Add("@dt", SqlDbType.DateTime).Value = receiptDate;
                cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                cmd.Parameters.Add("@from", SqlDbType.VarChar, 100).Value = godown;
                await cmd.ExecuteNonQueryAsync(ct);
            }

            await using (var cmd = connection.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE storeinwardspayment SET Cancel = 'Cancelled' WHERE SrNo = @sr AND CompanyName = @co";
                cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
                cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                await cmd.ExecuteNonQueryAsync(ct);
            }

            await tx.CommitAsync(ct);
            return new MrnPostResult { Success = true, SrNo = sr, Message = "MRN " + sr + " cancelled. Stock was reversed." };
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<MrnPostResult> ChangeBillDateAsync(string srNo, MrnBillDateRequest request, CancellationToken ct = default)
    {
        var sr = (srNo ?? "").Trim();
        var company = (request.CompanyName ?? "").Trim();
        if (sr.Length == 0 || company.Length == 0 || request.BillDate == null)
            return Fail("MRN number, company, and bill date are required.");

        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = request.ChallanDate == null
            ? "UPDATE storeinwardspayment SET BillDate = @d WHERE SrNo = @sr AND CompanyName = @co"
            : "UPDATE storeinwardspayment SET BillDate = @d, ChallanDate = @c WHERE SrNo = @sr AND CompanyName = @co";
        cmd.Parameters.Add("@d", SqlDbType.DateTime).Value = request.BillDate.Value.Date;
        if (request.ChallanDate != null)
            cmd.Parameters.Add("@c", SqlDbType.DateTime).Value = request.ChallanDate.Value.Date;
        cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        var n = await cmd.ExecuteNonQueryAsync(ct);
        if (n == 0)
            return Fail("MRN not found for this company.");
        return new MrnPostResult { Success = true, SrNo = sr, Message = "Bill date and challan date updated on " + sr + "." };
    }

    public async Task<MrnPostResult> UncancelAsync(string srNo, MrnCancelRequest request, CancellationToken ct = default)
    {
        var sr = (srNo ?? "").Trim();
        var company = (request.CompanyName ?? "").Trim();
        if (sr.Length == 0 || company.Length == 0)
            return Fail("MRN number and company are required.");

        await using var connection = _database.CreateConnection();
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        try
        {
            string godown;
            DateTime receiptDate;
            await using (var cmd = connection.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"
SELECT TOP 1 ISNULL(GodownName, ''), ISNULL(Cancel, ''), CAST(ISNULL(BillDate, sysdate) AS date)
FROM storeinwardspayment WITH (UPDLOCK)
WHERE SrNo = @sr AND CompanyName = @co";
                cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
                cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct))
                {
                    await tx.RollbackAsync(ct);
                    return Fail("MRN not found for this company.");
                }
                if (!r.GetString(1).Equals("Cancelled", StringComparison.OrdinalIgnoreCase))
                {
                    await tx.RollbackAsync(ct);
                    return Fail("This MRN is not cancelled.");
                }
                godown = r.GetString(0).Trim();
                receiptDate = r.GetDateTime(2).Date;
            }

            var lines = new List<(string Code, string Unit, double Qty, string Name)>();
            await using (var cmd = connection.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"
SELECT ItemCode, ISNULL(Unit, ''), ISNULL(AcceptedQty, 0), ISNULL(ItemName, '')
FROM storeinwards WHERE SrNo = @sr AND companyname = @co";
                cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
                cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                    lines.Add((r.GetString(0).Trim(), r.GetString(1).Trim(), Convert.ToDouble(r.GetValue(2)), r.GetString(3).Trim()));
            }

            foreach (var line in lines)
            {
                await MrnGodownStock.ApplyStockDeltaAsync(connection, tx, company, line.Code, line.Unit, godown, line.Qty, ct);
                await using var cmd = connection.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = @"
INSERT INTO WarehouseStoreoutwards (itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
VALUES (@ic, @name, @qty, 0, @dt, @co, 'Stock Adjustment', @to)";
                cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = line.Code;
                cmd.Parameters.Add("@name", SqlDbType.VarChar, 600).Value = line.Name;
                cmd.Parameters.Add("@qty", SqlDbType.Float).Value = line.Qty;
                cmd.Parameters.Add("@dt", SqlDbType.DateTime).Value = receiptDate;
                cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                cmd.Parameters.Add("@to", SqlDbType.VarChar, 100).Value = godown;
                await cmd.ExecuteNonQueryAsync(ct);
            }

            await using (var cmd = connection.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE storeinwardspayment SET Cancel = '' WHERE SrNo = @sr AND CompanyName = @co";
                cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
                cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                await cmd.ExecuteNonQueryAsync(ct);
            }

            await tx.CommitAsync(ct);
            return new MrnPostResult { Success = true, SrNo = sr, Message = "MRN " + sr + " uncancelled. Stock was put back." };
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    private static MrnPostResult Fail(string message) => new() { Success = false, Message = message };

    private static string LoomTypeFor(string itemCode)
    {
        var code = itemCode.Trim();
        if (code is "WIP00023" or "WIP00024" or "WIP00025" or "WIP00026" or "WIPTEST01")
            return "Loom";
        if (code is "WIP00032" or "WIP00033" or "WIP00034" or "SMFOO161" or "WIPTEST02")
            return "NeedleLoom";
        return "";
    }

    private sealed record FormSpec(string Title, string DocumentLabel, bool NeedsDocument, string ReportType, string IndentSubCode, Func<string, string> PoNo, Func<string, string> IndentNo);

    private static FormSpec SpecFor(string form) => form switch
    {
        "withPo" => new("Store Inwards with PO", "PO number", true, "PO", "No Subcode", d => d, _ => ""),
        "withPoNoIndent" => new("Store Inwards with PO w/o Indent", "PO number", true, "PO w/o Indent", "No Subcode", d => d, _ => ""),
        "withIndent" => new("Store Inwards with Indent", "Indent number", true, "Indent", "No Subcode", _ => "Indent", d => d),
        "purchaseInvoice" => new("Store Inwards with Purchase Invoice", "Purchase invoice number", true, "Purchase Invoice", "No Subcode", d => d, _ => ""),
        "jobwork" => new("Store Inwards Against Jobwork", "Jobwork order number", true, "Jobwork", "No Subcode", d => d, _ => ""),
        "jro" => new("Store Inwards Against Job Receipt Order", "Job receipt order number", true, "JRO", "No Subcode", d => d, _ => ""),
        "salesReturn" => new("Store Inwards for Sales Return", "Sales invoice number", true, "Sales Return", "No Subcode", d => d, _ => ""),
        "withoutPo" => new("Store Inwards without PO", "Jobwork order (optional)", false, "Without PO", "No Subcode", d => d.Length == 0 ? "No PO" : d, _ => ""),
        _ => throw new ArgumentException("Unknown MRN form."),
    };

    private static async Task<bool> PartyOpenAsync(SqlConnection connection, string party, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Vendor WITH (NOLOCK) WHERE FirmName = @p AND ISNULL(IsClosed, 0) = 0";
        cmd.Parameters.Add("@p", SqlDbType.VarChar, 100).Value = party;
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) > 0;
    }

    private static async Task<bool> MsmeSetAsync(SqlConnection connection, string party, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT TOP 1 ISNULL(ISMSME, '') FROM Vendor WITH (NOLOCK) WHERE FirmName = @p";
        cmd.Parameters.Add("@p", SqlDbType.VarChar, 100).Value = party;
        var value = Convert.ToString(await cmd.ExecuteScalarAsync(ct)) ?? "";
        return value.Equals("Yes", StringComparison.OrdinalIgnoreCase) || value.Equals("Y", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<bool> LedgerExistsAsync(SqlConnection connection, string company, string party, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM LedgerMaster WITH (NOLOCK) WHERE CompanyName = @co AND LedgerName = @p";
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@p", SqlDbType.VarChar, 100).Value = party;
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) > 0;
    }

    private static async Task<bool> IsInternalAsync(SqlConnection connection, string party, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM InternalVendor WITH (NOLOCK) WHERE FirmName = @p";
        cmd.Parameters.Add("@p", SqlDbType.NVarChar, 255).Value = party;
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) > 0;
    }

    private static async Task<(string Series, int SeriesNo)> JobInSeriesAsync(
        SqlConnection connection, SqlTransaction tx, string company, string category, string subCategory, DateTime billDate, CancellationToken ct)
    {
        if (category.Length == 0 || subCategory.Length == 0)
            return ("", 0);
        await using var read = connection.CreateCommand();
        read.Transaction = tx;
        read.CommandText = @"
SELECT TOP 1 Series
FROM categorymaster WITH (UPDLOCK, HOLDLOCK)
WHERE category = @c AND subcategory = @s AND Series IN ('JBIN-SE', 'JBIN-OT')";
        read.Parameters.Add("@c", SqlDbType.VarChar, 100).Value = category;
        read.Parameters.Add("@s", SqlDbType.VarChar, 100).Value = subCategory;
        var series = Convert.ToString(await read.ExecuteScalarAsync(ct))?.Trim() ?? "";
        if (series.Length == 0)
            return ("", 0);

        var yearStart = billDate.Month >= 4 ? billDate.Year : billDate.Year - 1;
        var year = $"{yearStart % 100:00}-{(yearStart + 1) % 100:00}";
        await using var next = connection.CreateCommand();
        next.Transaction = tx;
        next.CommandText = @"
SELECT ISNULL(MAX(categorySeriesNo), 0) + 1
FROM storeinwardspayment WITH (UPDLOCK, HOLDLOCK)
WHERE CompanyName = @co AND category = @c AND subcategory = @s AND Yr = @y";
        next.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        next.Parameters.Add("@c", SqlDbType.VarChar, 100).Value = category;
        next.Parameters.Add("@s", SqlDbType.VarChar, 100).Value = subCategory;
        next.Parameters.Add("@y", SqlDbType.VarChar, 20).Value = year;
        var number = Convert.ToInt32(await next.ExecuteScalarAsync(ct));
        return (series, number);
    }

    private static async Task<string> NextSrNoAsync(SqlConnection connection, SqlTransaction tx, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
SELECT ISNULL(MAX(TRY_CONVERT(int, SUBSTRING(SrNo, 4, 10))), 0) + 1
FROM storeinwardspayment WITH (UPDLOCK, HOLDLOCK)
WHERE SrNo LIKE 'ZZT[0-9]%'";
        var n = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        return "ZZT" + n.ToString("0000");
    }

    private sealed record ItemRow(string Code, string Name, string Unit);

    private static async Task<ItemRow?> ItemAsync(SqlConnection connection, SqlTransaction tx, string company, string code, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT TOP 1 ItemCode, ItemName, ISNULL(Unit, '') FROM Item WHERE CompanyName = @co AND ItemCode = @ic";
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = code;
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            return null;
        return new ItemRow(r.GetString(0).Trim(), r.GetString(1).Trim(), r.GetString(2).Trim());
    }

    private static async Task InsertPaymentAsync(
        SqlConnection connection, SqlTransaction tx, string sr, string mr, string poNo, string indentNo, string report,
        string company, string party, string godown, string bill, string challan, string user, DateTime billDate, MrnPostRequest request, CancellationToken ct)
    {
        var category = (request.Category ?? "").Trim();
        var subCategory = (request.SubCategory ?? "").Trim();
        var (series, seriesNo) = await JobInSeriesAsync(connection, tx, company, category, subCategory, billDate, ct);
        var mrNo = series.Length > 0 ? $"{series} {seriesNo}" : mr;
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
INSERT INTO storeinwardspayment
    (SrNo, PONo, PartyName, Deptt, sysdate, BillNo, ChallanNo, MRNo, Remarks, CompanyName, LoginName, Yr,
     ChallanDate, BillDate, BillAMount, SupplierName, ReportType, IndentNo, Cancel, TaxInvoice, GodownName,
     VehicalNo, TransportName, LRNoDate, PaymentTerms, EWayNo, EWayDt, Gate_Inward_No, Gate_Inward_Date,
     Category, SubCategory, Categoryseries, categorySeriesNo, purchasetype,
     Frieght, PkgFwd, OtherChg, DiscAmt, DiscAmt1, InsuranceAmt, SpDutyName, SpDutyAmt, additionalduty, servicetax, RoundOff,
     Note, BatchNo, FormToIssue, TypeofForm, FormNo, FormDate, Billofladingnumber, BillofEntryNumber, FOBValue, CIFValue, ExpenseHead)
VALUES
    (@sr, @po, @party, @dept, @dt, @bill, @challan, @mr, @remarks, @co, @user, @yr,
     @challanDt, @dt, @billAmt, @supplier, @report, @indent, '', @taxinv, @godown,
     @vehicle, @transport, @lr, @terms, @eway, @ewayDt, @gate, @gateDt, @category, @subcat, @series, @seriesNo, @ptype,
     @freight, @pkg, @other, @disc, @disc1, @ins, @dutyName, @dutyAmt, @addDuty, @svc, @round,
     @note, @batch, @formTo, @formType, @formNo, @formDt, @bl, @be, @fob, @cif, @expense)";
        cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
        cmd.Parameters.Add("@po", SqlDbType.VarChar, 500).Value = poNo;
        cmd.Parameters.Add("@party", SqlDbType.VarChar, 200).Value = party;
        cmd.Parameters.Add("@dept", SqlDbType.VarChar, 50).Value = string.IsNullOrWhiteSpace(request.Deptt) ? "SF" : request.Deptt.Trim();
        cmd.Parameters.Add("@supplier", SqlDbType.VarChar, 200).Value = string.IsNullOrWhiteSpace(request.SupplierName) ? party : request.SupplierName.Trim();
        cmd.Parameters.Add("@category", SqlDbType.VarChar, 50).Value = (request.Category ?? "").Trim();
        cmd.Parameters.Add("@subcat", SqlDbType.VarChar, 50).Value = (request.SubCategory ?? "").Trim();
        cmd.Parameters.Add("@ptype", SqlDbType.VarChar, 100).Value = (request.PurchaseType ?? "").Trim();
        cmd.Parameters.Add("@dt", SqlDbType.DateTime).Value = billDate;
        cmd.Parameters.Add("@challanDt", SqlDbType.DateTime).Value = (request.ChallanDate ?? billDate).Date;
        cmd.Parameters.Add("@bill", SqlDbType.VarChar, 50).Value = bill;
        cmd.Parameters.Add("@challan", SqlDbType.VarChar, 100).Value = challan;
        cmd.Parameters.Add("@mr", SqlDbType.VarChar, 50).Value = mrNo;
        cmd.Parameters.Add("@series", SqlDbType.VarChar, 50).Value = series.Length == 0 ? DBNull.Value : series;
        cmd.Parameters.Add("@seriesNo", SqlDbType.Int).Value = series.Length == 0 ? DBNull.Value : seriesNo;
        cmd.Parameters.Add("@remarks", SqlDbType.VarChar, 500).Value = (request.Remarks ?? "").Trim();
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@user", SqlDbType.VarChar, 50).Value = user;
        var yearStart = billDate.Month >= 4 ? billDate.Year : billDate.Year - 1;
        cmd.Parameters.Add("@yr", SqlDbType.VarChar, 20).Value = $"{yearStart % 100:00}-{(yearStart + 1) % 100:00}";
        cmd.Parameters.Add("@report", SqlDbType.VarChar, 50).Value = string.IsNullOrWhiteSpace(request.ReportType) ? report : request.ReportType.Trim();
        cmd.Parameters.Add("@indent", SqlDbType.VarChar, 50).Value = indentNo;
        cmd.Parameters.Add("@godown", SqlDbType.VarChar, 100).Value = godown;
        cmd.Parameters.Add("@vehicle", SqlDbType.VarChar, 200).Value = (request.VehicleNo ?? "").Trim();
        cmd.Parameters.Add("@transport", SqlDbType.VarChar, 100).Value = (request.TransportName ?? "").Trim();
        cmd.Parameters.Add("@lr", SqlDbType.VarChar, 50).Value = (request.LrNoDate ?? "").Trim();
        cmd.Parameters.Add("@terms", SqlDbType.VarChar, 200).Value = (request.PaymentTerms ?? "").Trim();
        cmd.Parameters.Add("@eway", SqlDbType.VarChar, 50).Value = (request.EwayNo ?? "").Trim();
        cmd.Parameters.Add("@ewayDt", SqlDbType.DateTime).Value = request.EwayDate.HasValue ? request.EwayDate.Value.Date : DBNull.Value;
        cmd.Parameters.Add("@gate", SqlDbType.VarChar, 100).Value = (request.GateInwardNo ?? "").Trim();
        cmd.Parameters.Add("@gateDt", SqlDbType.Date).Value = request.GateInwardDate.HasValue ? request.GateInwardDate.Value.Date : DBNull.Value;
        var charges = request.Charges ?? new MrnCharges();
        cmd.Parameters.Add("@billAmt", SqlDbType.Float).Value = charges.BillAmount;
        cmd.Parameters.Add("@taxinv", SqlDbType.VarChar, 50).Value = string.IsNullOrWhiteSpace(charges.TaxInvoice) ? "yes" : charges.TaxInvoice.Trim();
        cmd.Parameters.Add("@freight", SqlDbType.Float).Value = charges.Freight;
        cmd.Parameters.Add("@pkg", SqlDbType.Float).Value = charges.PkgFwd;
        cmd.Parameters.Add("@other", SqlDbType.Float).Value = charges.OtherChg;
        cmd.Parameters.Add("@disc", SqlDbType.Float).Value = charges.DiscAmt;
        cmd.Parameters.Add("@disc1", SqlDbType.Float).Value = charges.DiscAmt1;
        cmd.Parameters.Add("@ins", SqlDbType.Float).Value = charges.InsuranceAmt;
        cmd.Parameters.Add("@dutyName", SqlDbType.VarChar, 200).Value = (charges.SpDutyName ?? "").Trim();
        cmd.Parameters.Add("@dutyAmt", SqlDbType.Float).Value = charges.SpDutyAmt;
        cmd.Parameters.Add("@addDuty", SqlDbType.Float).Value = charges.AdditionalDuty;
        cmd.Parameters.Add("@svc", SqlDbType.Float).Value = charges.ServiceTax;
        cmd.Parameters.Add("@round", SqlDbType.Float).Value = charges.RoundOff;
        cmd.Parameters.Add("@note", SqlDbType.VarChar, 3000).Value = (charges.Note ?? "").Trim();
        cmd.Parameters.Add("@batch", SqlDbType.VarChar, 4000).Value = (charges.BatchNo ?? "").Trim();
        cmd.Parameters.Add("@formTo", SqlDbType.VarChar, 50).Value = (charges.FormToIssue ?? "").Trim();
        cmd.Parameters.Add("@formType", SqlDbType.VarChar, 50).Value = (charges.TypeOfForm ?? "").Trim();
        cmd.Parameters.Add("@formNo", SqlDbType.VarChar, 50).Value = (charges.FormNo ?? "").Trim();
        cmd.Parameters.Add("@formDt", SqlDbType.DateTime).Value = charges.FormDate.HasValue ? charges.FormDate.Value.Date : DBNull.Value;
        cmd.Parameters.Add("@bl", SqlDbType.VarChar, 50).Value = (charges.BillOfLading ?? "").Trim();
        cmd.Parameters.Add("@be", SqlDbType.VarChar, 50).Value = (charges.BillOfEntry ?? "").Trim();
        cmd.Parameters.Add("@fob", SqlDbType.VarChar, 50).Value = (charges.FobValue ?? "").Trim();
        cmd.Parameters.Add("@cif", SqlDbType.VarChar, 50).Value = (charges.CifValue ?? "").Trim();
        cmd.Parameters.Add("@expense", SqlDbType.VarChar, 200).Value = (charges.ExpenseHead ?? "").Trim();
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task InsertLineAsync(
        SqlConnection connection, SqlTransaction tx, string sr, string poNo, string company, string user, DateTime billDate,
        ItemRow item, MrnPostLine line, int index, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
INSERT INTO storeinwards
    (SrNo, PONo, SysDate, ItemName, ItemCode, ChallanQty, RecdQty, Unit, OrderQty, PendingQty, SIIndex,
     IndentSubCode, Rate, Amount, LoginName, IssuedQty, AcceptedQty, companyname, Purchasetransid, Qtypcs, NetWt,
     purpose, remarks, HSNCODE, CGSTPer, CGSTAmount, SGSTPer, SGSTAmount, IGSTPer, IGSTAmount)
VALUES
    (@sr, @po, @dt, @name, @ic, @challanQty, @recd, @unit, 0, 0, @idx,
     @sub, @rate, @amt, @user, @qty, @qty, @co, @ptrans, @pcs, @net,
     @purpose, @lremarks, @hsn, @cgstP, @cgstA, @sgstP, @sgstA, @igstP, @igstA)";
        cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
        cmd.Parameters.Add("@po", SqlDbType.VarChar, 500).Value = poNo;
        cmd.Parameters.Add("@dt", SqlDbType.DateTime).Value = billDate;
        cmd.Parameters.Add("@name", SqlDbType.VarChar, 600).Value = item.Name;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = item.Code;
        cmd.Parameters.Add("@qty", SqlDbType.Float).Value = line.Qty;
        cmd.Parameters.Add("@challanQty", SqlDbType.Float).Value = line.ChallanQty > 0 ? line.ChallanQty : line.Qty;
        cmd.Parameters.Add("@recd", SqlDbType.Float).Value = line.RecdQty > 0 ? line.RecdQty : line.Qty;
        cmd.Parameters.Add("@net", SqlDbType.Float).Value = line.NetWt > 0 ? line.NetWt : line.Qty;
        cmd.Parameters.Add("@unit", SqlDbType.VarChar, 50).Value = item.Unit;
        cmd.Parameters.Add("@idx", SqlDbType.Int).Value = index;
        cmd.Parameters.Add("@sub", SqlDbType.VarChar, 80).Value = line.IndentSubCode ?? "No Subcode";
        cmd.Parameters.Add("@rate", SqlDbType.Float).Value = line.Rate;
        cmd.Parameters.Add("@amt", SqlDbType.Float).Value = line.Rate * line.Qty;
        cmd.Parameters.Add("@user", SqlDbType.VarChar, 50).Value = user;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@ptrans", SqlDbType.Int).Value = line.PurchaseTransId;
        cmd.Parameters.Add("@pcs", SqlDbType.Float).Value = line.QtyPcs;
        cmd.Parameters.Add("@purpose", SqlDbType.VarChar, 200).Value = (line.Purpose ?? "").Trim();
        cmd.Parameters.Add("@lremarks", SqlDbType.VarChar, 500).Value = (line.LineRemarks ?? "").Trim();
        cmd.Parameters.Add("@hsn", SqlDbType.Int).Value = int.TryParse((line.HsnCode ?? "").Trim(), out var hsn) ? hsn : 0;
        cmd.Parameters.Add("@cgstP", SqlDbType.Float).Value = line.CgstPer;
        cmd.Parameters.Add("@cgstA", SqlDbType.Float).Value = line.CgstAmount;
        cmd.Parameters.Add("@sgstP", SqlDbType.Float).Value = line.SgstPer;
        cmd.Parameters.Add("@sgstA", SqlDbType.Float).Value = line.SgstAmount;
        cmd.Parameters.Add("@igstP", SqlDbType.Float).Value = line.IgstPer;
        cmd.Parameters.Add("@igstA", SqlDbType.Float).Value = line.IgstAmount;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task TryListAsync(SqlConnection connection, string sql, List<string> target, CancellationToken ct)
    {
        try
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = sql;
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var value = r.IsDBNull(0) ? "" : r.GetString(0).Trim();
                if (value.Length > 0)
                    target.Add(value);
            }
        }
        catch
        {
            // Optional lookup. A missing master table leaves the box empty.
        }
    }

    private static async Task InsertJobInSelfReturnAsync(
        SqlConnection connection, SqlTransaction tx, string company, string party, string sr, DateTime billDate, MrnPostRequest request, ItemRow item, MrnPostLine line, CancellationToken ct)
    {
        if (!string.Equals((request.Category ?? "").Trim(), "Job In", StringComparison.OrdinalIgnoreCase))
            return;
        if (!string.Equals((request.SubCategory ?? "").Trim(), "Self", StringComparison.OrdinalIgnoreCase))
            return;
        var challan = (line.JobworkCode ?? "").Trim();
        if (challan.Length == 0)
            return;
        var sub = (line.IndentSubCode ?? "").Trim();
        var subCode = challan.Contains('/') ? challan : challan + "/" + (sub.Length == 0 ? "1" : sub);
        var yearStart = billDate.Month >= 4 ? billDate.Year : billDate.Year - 1;
        var year = $"{yearStart % 100:00}-{(yearStart + 1) % 100:00}";
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
INSERT INTO Challan5AInward
    (companyname, sysdate, SrNO, yr, BuyerName, AcceptedQty, OrderQty, ChallanSubCode, InwardNo, Itemcode, Unit, DescOfGoods)
VALUES
    (@co, @dt, (SELECT ISNULL(MAX(SrNO), 0) + 1 FROM Challan5AInward), @yr, @buyer, @qty, @qty, @sub, @inward, @ic, @unit, @name)";
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@dt", SqlDbType.DateTime).Value = billDate;
        cmd.Parameters.Add("@yr", SqlDbType.VarChar, 20).Value = year;
        cmd.Parameters.Add("@buyer", SqlDbType.VarChar, 200).Value = party;
        cmd.Parameters.Add("@qty", SqlDbType.Float).Value = line.Qty;
        cmd.Parameters.Add("@sub", SqlDbType.VarChar, 80).Value = subCode;
        cmd.Parameters.Add("@inward", SqlDbType.VarChar, 50).Value = sr;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = item.Code;
        cmd.Parameters.Add("@unit", SqlDbType.VarChar, 20).Value = item.Unit;
        cmd.Parameters.Add("@name", SqlDbType.VarChar, 600).Value = item.Name;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task InsertStoreMovementAsync(
        SqlConnection connection, SqlTransaction tx, string company, ItemRow item, string godown, MrnPostLine line, DateTime billDate, CancellationToken ct)
    {
        var raw = godown.Contains("Raw Material", StringComparison.OrdinalIgnoreCase);
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
INSERT INTO WarehouseStoreinwards (Itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
VALUES (@ic, @name, @qty, @rate, @dt, @co, @from, @to)";
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = item.Code;
        cmd.Parameters.Add("@name", SqlDbType.VarChar, 600).Value = item.Name;
        cmd.Parameters.Add("@qty", SqlDbType.Float).Value = line.Qty;
        cmd.Parameters.Add("@rate", SqlDbType.Float).Value = line.Rate;
        cmd.Parameters.Add("@dt", SqlDbType.DateTime).Value = billDate;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@from", SqlDbType.VarChar, 100).Value = raw ? godown : "";
        cmd.Parameters.Add("@to", SqlDbType.VarChar, 100).Value = raw ? (object)DBNull.Value : godown;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task SaveLineGodownAsync(
        SqlConnection connection, SqlTransaction tx, string sr, string item, string sub, string godown, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
INSERT INTO MRNLineGodown (SrNo, ItemCode, IndentSubCode, GodownName) VALUES (@sr, @ic, @sub, @g)";
        cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = item;
        cmd.Parameters.Add("@sub", SqlDbType.VarChar, 80).Value = sub;
        cmd.Parameters.Add("@g", SqlDbType.VarChar, 100).Value = godown;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task InsertOutsideRollAsync(
        SqlConnection connection, SqlTransaction tx, string loom, string company, string party, string bill, string sr,
        string user, DateTime billDate, string item, MrnPostRoll roll, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        if (loom == "NeedleLoom")
        {
            cmd.CommandText = @"
INSERT INTO MISNeedleOutsideRollEntry
    (RollNo, NetWt, Companyname, sysdate, Partyname, Invno, FGITEMCODE, StoreInwardNo, vUserName)
VALUES (@roll, @net, @co, @dt, @party, @bill, @ic, @sr, @user)";
        }
        else
        {
            cmd.CommandText = @"
INSERT INTO MISOutsideRollEntry
    (RollNo, NetWt, Companyname, Sysdate, PartyName, InvNo, FGItemCode, StoreInwardNo, UserName)
VALUES (@roll, @net, @co, @dt, @party, @bill, @ic, @sr, @user)";
        }
        cmd.Parameters.Add("@roll", SqlDbType.VarChar, 200).Value = roll.RollNo!.Trim();
        cmd.Parameters.Add("@net", SqlDbType.Float).Value = roll.NetWt;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 200).Value = company;
        cmd.Parameters.Add("@dt", SqlDbType.DateTime).Value = billDate;
        cmd.Parameters.Add("@party", SqlDbType.VarChar, 200).Value = party;
        cmd.Parameters.Add("@bill", SqlDbType.VarChar, 80).Value = bill;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = item;
        cmd.Parameters.Add("@sr", SqlDbType.VarChar, 50).Value = sr;
        cmd.Parameters.Add("@user", SqlDbType.VarChar, 50).Value = user;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task InsertRollMoveAsync(
        SqlConnection connection, SqlTransaction tx, string company, string roll, string item, string loom, string godown, double net, string user, DateTime billDate, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
INSERT INTO Prod_RMD_InOut
    (vCompanyName, iQty, vFromGodown, vToGodown, vItemCode, vItemName, dSysdate, vUserName, vType, vStatus, fPendingQty, dModifyDate, FGITEMCODE)
VALUES (@co, @net, '', @to, @roll, @roll, @dt, @user, @loom, 'Approved', @net, @dt, @ic)";
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@net", SqlDbType.Float).Value = net;
        cmd.Parameters.Add("@to", SqlDbType.VarChar, 100).Value = godown;
        cmd.Parameters.Add("@roll", SqlDbType.VarChar, 200).Value = roll;
        cmd.Parameters.Add("@user", SqlDbType.VarChar, 50).Value = user;
        cmd.Parameters.Add("@loom", SqlDbType.VarChar, 20).Value = loom;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = item;
        cmd.Parameters.Add("@dt", SqlDbType.DateTime).Value = billDate.Date;
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
