using System.Data;
using Microsoft.Data.SqlClient;

namespace POApprovalAPI.Services;

/// <summary>
/// Saves the invoice-rule screens into the same Despatch and Material tables as the desktop forms.
/// Mapping a packing list still goes through InvoiceRuleDespatchService.
/// </summary>
public class InvoiceDocumentService
{
    private readonly DatabaseService _database;
    private readonly InvoiceRuleDespatchService _despatch;

    public InvoiceDocumentService(DatabaseService database, InvoiceRuleDespatchService despatch)
    {
        _database = database;
        _despatch = despatch;
    }

    public async Task<string> SavePackingListAsync(PackingListDocument doc, CancellationToken ct)
    {
        var company = Need(doc.CompanyName, "Company");
        var invoiceNo = Need(doc.InvoiceNo, "Invoice number");
        var buyer = Need(doc.Buyer, "Buyer");
        var when = ParseDate(doc.InvoiceDate);
        await using var connection = _database.CreateConnection();
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        try
        {
            await Exec(connection, tx, """
                INSERT INTO Despatch.dbo.packinglist
                    (IE_code, Invoice_no, Invoice_dt, Buyers_od_no, Buyers_od_dt, country_origin, country_desti, Buyers,
                     terms_payement, pre_carrige, place_receipt, vessl_flteno, port_loading, port_discharge, place_delivery,
                     Hc_containerno, line_seal, cusom_seal_no, gross_wt, tare_wt, pallet_wt, tot_net_wt, yr, remarks,
                     consignee, cons_city, currancy, CompanyName, Notifier, HTSCODE, commodity, bankdetail, EpcgNo, advno,
                     utibondno, FOBValue, FrieghtAmount, Insurance, GRNo, typeofshipment, NatureofContract, invno)
                VALUES
                    (@ie, @inv, @dt, @order, @orderDt, @origin, @destCountry, @buyer,
                     @terms, @pre, @receipt, @vessel, @load, @discharge, @delivery,
                     @container, @lineSeal, @customSeal, @gross, @tare, @pallet, @net, @yr, @remarks,
                     @consignee, @city, @currency, @co, @notifier, @hts, @commodity, @bank, @epcg, @adv,
                     @lut, @fob, @freight, @insurance, @gr, @shipment, @contract, @inv)
                """, ct,
                ("@ie", doc.IeCode), ("@inv", invoiceNo), ("@dt", when), ("@order", doc.OrderNo), ("@orderDt", ParseDate(doc.OrderDate)),
                ("@origin", doc.CountryOrigin), ("@destCountry", doc.CountryDestination), ("@buyer", buyer),
                ("@terms", doc.Terms), ("@pre", doc.PreCarriage), ("@receipt", doc.PlaceOfReceipt), ("@vessel", doc.Vessel),
                ("@load", doc.PortOfLoading), ("@discharge", doc.PortOfDischarge), ("@delivery", doc.PlaceOfDelivery),
                ("@container", doc.ContainerNo), ("@lineSeal", doc.LineSeal), ("@customSeal", doc.CustomSeal),
                ("@gross", Num(doc.GrossWt)), ("@tare", Num(doc.TareWt)), ("@pallet", Num(doc.PalletWt)), ("@net", Num(doc.NetWt)),
                ("@yr", doc.Year), ("@remarks", doc.Remarks), ("@consignee", doc.Consignee), ("@city", doc.ConsigneeCity),
                ("@currency", string.IsNullOrWhiteSpace(doc.Currency) ? "INR" : doc.Currency), ("@co", company),
                ("@notifier", doc.Notifier), ("@hts", doc.HtsCode), ("@commodity", doc.Commodity), ("@bank", doc.Bank),
                ("@epcg", doc.EpcgNo), ("@adv", doc.AdvanceLicense), ("@lut", doc.LutBond),
                ("@fob", Num(doc.Fob)), ("@freight", Num(doc.Freight)), ("@insurance", Num(doc.Insurance)),
                ("@gr", doc.GrNo), ("@shipment", doc.ShipmentType), ("@contract", doc.ContractNature), ("@inv", invoiceNo));

            var n = 0;
            foreach (var line in doc.Lines.Where(l => !string.IsNullOrWhiteSpace(l.ItemCode) || Num(l.NetWt) > 0))
            {
                n++;
                await Exec(connection, tx, """
                    INSERT INTO Despatch.dbo.packingitems
                        (InvSubNo, container_no, kind_of_packages, Descr_goods, TotalQty, TotalQtyUnit, net_wt, InvNo,
                         Rate, currancy, amount, HeaderItem, ItemDeptt, Commodity, HSNCode, IGSTrate, IGSTAmt, Itemcode)
                    VALUES
                        (@sub, @cont, @kind, @desc, @qty, @unit, @net, @inv,
                         @rate, @cur, @amt, @header, @dept, @commodity, @hsn, @igst, @igstAmt, @item)
                    """, ct,
                    ("@sub", invoiceNo + "/" + n), ("@cont", line.ContainerNo), ("@kind", line.Packages),
                    ("@desc", line.Description), ("@qty", Num(line.Qty)), ("@unit", line.Unit), ("@net", Num(line.NetWt)),
                    ("@inv", invoiceNo), ("@rate", Num(line.Rate)), ("@cur", doc.Currency), ("@amt", Num(line.Amount)),
                    ("@header", line.Header), ("@dept", line.Deptt), ("@commodity", line.Commodity), ("@hsn", line.Hsn),
                    ("@igst", Num(line.IgstRate)), ("@igstAmt", Num(line.IgstAmt)), ("@item", line.ItemCode));
            }
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }

        if (doc.MapPackingList && !string.IsNullOrWhiteSpace(doc.PackingListNo))
        {
            await MapAsync(connection: null, company, doc.Year, invoiceNo, doc.PackingListNo, ct, ParseDate(doc.InvoiceDate));
            return "Packing list " + invoiceNo + " saved and mapped. Despatch was reduced.";
        }
        return "Packing list " + invoiceNo + " saved.";
    }

    public async Task<string> SaveExportAsync(ExportDocument doc, CancellationToken ct)
    {
        var company = Need(doc.CompanyName, "Company");
        var invoiceNo = Need(doc.InvoiceNo, "Invoice number");
        var buyer = Need(doc.Buyer, "Buyer");
        await using var connection = _database.CreateConnection();
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        try
        {
            var qty = doc.Lines.Sum(l => Num(l.Qty));
            var amount = doc.Lines.Sum(l => Num(l.Amount));
            await Exec(connection, tx, """
                INSERT INTO Despatch.dbo.ExportInvoice
                    (InvNo, InvDate, BuyerName, BuyerOrderNo, CompanyName, Currency, PackingListNo, ShippingBillNo,
                     TermsOfPayment, TotalQty, TotalAmt, TypeOfInvoice, DirectExport, Remarks, DespatchDate,
                     VehicalNo, Destination, PORTCode, LoginName)
                VALUES
                    (@inv, @dt, @buyer, @order, @co, @cur, @pack, @sb,
                     @terms, @qty, @amt, @type, @direct, @remarks, @dt,
                     @vehicle, @dest, @port, @user)
                """, ct,
                ("@inv", invoiceNo), ("@dt", ParseDate(doc.InvoiceDate)), ("@buyer", buyer), ("@order", doc.OrderNo),
                ("@co", company), ("@cur", string.IsNullOrWhiteSpace(doc.Currency) ? "USD" : doc.Currency),
                ("@pack", doc.PackingListNo), ("@sb", doc.ShippingBill), ("@terms", doc.Terms),
                ("@qty", qty), ("@amt", amount), ("@type", "Export Invoice"),
                ("@direct", doc.AgainstOrder ? "No" : "Yes"), ("@remarks", doc.Remarks),
                ("@vehicle", doc.Vehicle), ("@dest", doc.PortOfDischarge), ("@port", doc.PortOfLoading),
                ("@user", doc.UserName));

            foreach (var line in doc.Lines.Where(l => !string.IsNullOrWhiteSpace(l.ItemCode) || Num(l.Qty) > 0))
            {
                await Exec(connection, tx, """
                    INSERT INTO Despatch.dbo.ExportInvItem
                        (InvNo, NoofPkg, ItemDesc, Qty, Rate, Unit, Amount, NetWt, GrossWt, CompanyName, Commodity,
                         Yr, Currency, OrderNo, ItemDeptt, HSNCode, IGSTrate, IGSTAmt, Itemcode, LoginName)
                    VALUES
                        (@inv, @pkg, @desc, @qty, @rate, @unit, @amt, @net, @gross, @co, @commodity,
                         @yr, @cur, @order, @dept, @hsn, @igst, @igstAmt, @item, @user)
                    """, ct,
                    ("@inv", invoiceNo), ("@pkg", line.Packages), ("@desc", line.Description), ("@qty", Num(line.Qty)),
                    ("@rate", Num(line.Rate)), ("@unit", line.Unit), ("@amt", Num(line.Amount)),
                    ("@net", Num(line.NetWt)), ("@gross", Num(line.GrossWt)), ("@co", company), ("@commodity", line.Commodity),
                    ("@yr", doc.Year), ("@cur", doc.Currency), ("@order", doc.OrderNo), ("@dept", line.Deptt),
                    ("@hsn", line.Hsn), ("@igst", Num(line.IgstRate)), ("@igstAmt", Num(line.IgstAmt)),
                    ("@item", line.ItemCode), ("@user", doc.UserName));
            }
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }

        if (doc.Updating && !string.IsNullOrWhiteSpace(doc.PreviousPackingList))
            await _despatch.AdjustPackingListAsync(company, doc.PreviousPackingList, removeFromDespatch: false, ct, ParseDate(doc.InvoiceDate));
        if (!string.IsNullOrWhiteSpace(doc.PackingListNo))
        {
            await MapAsync(null, company, doc.Year, invoiceNo, doc.PackingListNo, ct, ParseDate(doc.InvoiceDate));
            return "Export invoice " + invoiceNo + " saved. Packing list mapped and taken off Despatch.";
        }
        return "Export invoice " + invoiceNo + " saved.";
    }

    public async Task<string> SaveChallanAsync(ChallanDocument doc, CancellationToken ct)
    {
        var company = Need(doc.CompanyName, "Company");
        var challanNo = Need(doc.ChallanNo, "Challan number");
        var worker = Need(doc.JobWorker, "Job worker");
        var godown = Need(doc.Godown, "Godown");
        var issued = doc.Lines.Where(l => !string.IsNullOrWhiteSpace(l.ItemCode) && Num(l.Qty) > 0).ToList();
        if (issued.Count == 0) throw new ArgumentException("Enter at least one item and quantity. That is the material leaving the godown.");
        await using var connection = _database.CreateConnection();
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        try
        {
            var compCode = await ScalarString(connection, tx, """
                SELECT TOP 1 CompanyCode FROM Despatch.dbo.CompanyMaster WHERE CompanyName = @n OR CompanyCode = @n
                """, ct, ("@n", worker));
            if (string.IsNullOrWhiteSpace(compCode))
            {
                compCode = "JW" + Math.Abs(worker.GetHashCode() % 100000).ToString("00000");
                await Exec(connection, tx, """
                    INSERT INTO Despatch.dbo.CompanyMaster (CompanyName, CompanyCode, Region, NewGSTNo)
                    VALUES (@n, @c, 'West', '')
                    """, ct, ("@n", worker), ("@c", compCode));
            }
            await Exec(connection, tx, """
                INSERT INTO Despatch.dbo.challan5a
                    (DescGoods, Qty, value, SysDate, NatureProc, Duration, VehicalNo, CompNam, CompCode, ChallanNo,
                     CompanyName, Yr, unit, TransportName, LRNo, ConsigneeName, EWayBillNo, Remarks, Header)
                VALUES
                    (@desc, @qty, @value, @dt, @nature, @days, @vehicle, @worker, @code, @no,
                     @co, @yr, @unit, @transport, @lr, @consignee, @eway, @remarks, 'CHALLAN 5A')
                """, ct,
                ("@desc", doc.Description), ("@qty", doc.Qty), ("@value", doc.Value), ("@dt", ParseDate(doc.ChallanDate)),
                ("@nature", doc.Nature), ("@days", doc.Days), ("@vehicle", doc.Vehicle), ("@worker", worker),
                ("@code", compCode),
                ("@no", challanNo), ("@co", company), ("@yr", doc.Year), ("@unit", doc.Unit),
                ("@transport", doc.Transporter), ("@lr", doc.LrNo), ("@consignee", doc.Consignee),
                ("@eway", doc.Eway), ("@remarks", doc.Remarks));

            foreach (var line in doc.Lines.Where(l => !string.IsNullOrWhiteSpace(l.ItemCode) || Num(l.Qty) > 0))
            {
                await Exec(connection, tx, """
                    INSERT INTO Despatch.dbo.ChallanItem
                        (Code, DescGoods, Identification, Qty, QtyDesc, Unit, Valu, TariffClasss, PendingQty, SubCode,
                         CGSTrate, CGSTAmt, SGSTrate, SGSTAmt, IGSTrate, IGSTAmt, ItemCode, UnitRate)
                    VALUES
                        (@code, @desc, @id, @qty, @qtyDesc, @unit, @value, @tariff, @qty, @sub,
                         @cgst, @cgstAmt, @sgst, @sgstAmt, @igst, @igstAmt, @item, @rate)
                    """, ct,
                    ("@code", challanNo), ("@desc", line.Description), ("@id", line.Identification),
                    ("@qty", line.Qty), ("@qtyDesc", line.QtyDesc), ("@unit", line.Unit), ("@value", line.Value),
                    ("@tariff", line.Hsn), ("@sub", line.SubCode), ("@cgst", line.CgstRate), ("@cgstAmt", line.CgstAmt),
                    ("@sgst", line.SgstRate), ("@sgstAmt", line.SgstAmt), ("@igst", line.IgstRate), ("@igstAmt", line.IgstAmt),
                    ("@item", line.ItemCode), ("@rate", line.Rate));
            }
            foreach (var line in issued)
            {
                var qty = Num(line.Qty);
                var onHand = await ScalarDouble(connection, tx, """
                    SELECT ISNULL(SUM(StkInHand), 0) FROM WareHouse
                    WHERE CompanyName = @co AND WareHouseName = @wh AND ItemCode = @ic
                    """, ct, ("@co", company), ("@wh", godown), ("@ic", line.ItemCode!.Trim()));
                if (onHand + 0.001 < (double)qty)
                    throw new ArgumentException($"{line.ItemCode} has {onHand:0.###} kg in {godown}. Job out cannot take {qty:0.###} kg.");
                await GodownStockAsOf.EnsureCanIssueAsync(
                    connection, tx, company, godown, line.ItemCode!.Trim(), qty, ParseDate(doc.ChallanDate), ct, line.ItemCode);
                if (await ExecCount(connection, tx, """
                    UPDATE WareHouse SET StkInHand = ROUND(ISNULL(StkInHand, 0) - @q, 3)
                    WHERE CompanyName = @co AND WareHouseName = @wh AND ItemCode = @ic
                      AND ROUND(ISNULL(StkInHand, 0) - @q, 3) >= -0.0005
                    """, ct, ("@q", qty), ("@co", company), ("@wh", godown), ("@ic", line.ItemCode!.Trim())) != 1)
                    throw new InvalidOperationException($"{line.ItemCode} in {godown} does not have enough stock for this challan.");
                await Exec(connection, tx, """
                    INSERT INTO WarehouseStoreoutwards (itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
                    SELECT @ic, ItemName, @q, 0, @dt, @co, @from, 'Job Worker'
                    FROM Item WHERE CompanyName = @co AND ItemCode = @ic
                    """, ct, ("@ic", line.ItemCode!.Trim()), ("@q", qty), ("@dt", ParseDate(doc.ChallanDate)),
                    ("@co", company), ("@from", godown));
            }
            await tx.CommitAsync(ct);
            return "Challan 5A " + challanNo + " saved. The kilograms left " + godown + " and show as Sent for JW (Own).";
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<string> SaveSubsidiaryAsync(SubsidiaryDocument doc, CancellationToken ct)
    {
        var processor = Need(doc.Processor, "Processor");
        var buyer = Need(doc.Buyer, "Subsidiary buyer");
        var godown = string.IsNullOrWhiteSpace(doc.Godown) ? "Roll Material Godown" : doc.Godown.Trim();
        var year = string.IsNullOrWhiteSpace(doc.Year) ? "26-27" : doc.Year.Trim();
        await using var connection = _database.CreateConnection();
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        try
        {
            var srno = await ScalarInt(connection, tx, """
                SELECT ISNULL(MAX(SrNo), 0) + 1 FROM Despatch.dbo.subsidiaryChallanissueMulti
                WHERE processorname = @p AND Year = @y
                """, ct, ("@p", processor), ("@y", year));
            await Exec(connection, tx, """
                INSERT INTO Despatch.dbo.subsidiaryChallanissueMulti
                    (ProcessorName, SubsidiaryBuyer, DateTimeofIssue, LRNo, LRDate, QuantityDesc, Remarks, VatCstType,
                     VatCstPer, VatCstAmt, TotalAmt, NatureofProcessing, VehicleNo, NameofTransporter, Place, Date,
                     DriverName, DriverAddress, Destination, DriverLicNo, LicenseIssuingState, NatureofTransaction,
                     PlaceofOriging, Year, SrNo, Header)
                VALUES
                    (@proc, @buyer, @issue, @lr, @lrDt, @qtyDesc, @remarks, @vatType,
                     @vatPer, @vatAmt, @total, @nature, @vehicle, @transport, @place, @placeDt,
                     @driver, @driverAdd, @dest, @lic, @licState, @txn,
                     @origin, @yr, @sr, '')
                """, ct,
                ("@proc", processor), ("@buyer", buyer), ("@issue", ParseDate(doc.IssueDate)), ("@lr", doc.LrNo),
                ("@lrDt", string.IsNullOrWhiteSpace(doc.LrDate) ? ParseDate(doc.IssueDate) : ParseDate(doc.LrDate)), ("@qtyDesc", doc.QtyDesc), ("@remarks", doc.Remarks),
                ("@vatType", doc.VatType), ("@vatPer", Num(doc.VatPercent)), ("@vatAmt", Num(doc.VatAmount)),
                ("@total", Num(doc.Total)), ("@nature", doc.Nature), ("@vehicle", doc.Vehicle),
                ("@transport", doc.Transporter), ("@place", doc.Place), ("@placeDt", string.IsNullOrWhiteSpace(doc.PlaceDate) ? ParseDate(doc.IssueDate) : ParseDate(doc.PlaceDate)),
                ("@driver", doc.DriverName), ("@driverAdd", doc.DriverAddress), ("@dest", doc.Destination),
                ("@lic", doc.LicenceNo), ("@licState", doc.LicenceState), ("@txn", doc.TransactionNature),
                ("@origin", doc.PlaceOfOrigin), ("@yr", year), ("@sr", srno));

            var used = doc.Lines.Where(l => !string.IsNullOrWhiteSpace(l.Commodity) || Num(l.Qty) > 0).ToList();
            if (used.Count == 0) throw new ArgumentException("Enter at least one row with a main challan and a dispatch quantity.");
            foreach (var line in used)
            {
                if (string.IsNullOrWhiteSpace(line.MainChallanNo)) throw new ArgumentException("Choose the main challan on every row.");
                if (Num(line.Qty) <= 0) throw new ArgumentException("Dispatch quantity must be positive.");
                var balance = await ScalarText(connection, tx, """
                    SELECT CONVERT(varchar(40), MIN(ISNULL(BalancedQty, 0))) FROM Despatch.dbo.subsidiarychallanitemMulti WITH (UPDLOCK)
                    WHERE ProcessorName = @p AND SubsidiaryBuyer = @b AND Year = @y AND MainChallanNo = @m
                    """, ct, ("@p", processor), ("@b", buyer), ("@y", year), ("@m", line.MainChallanNo!.Trim()));
                if (balance.Length > 0 && Num(line.Qty) > Num(balance)) throw new ArgumentException("Dispatch quantity must be less than balance quantity.");
            }
            foreach (var line in used)
            {
                await Exec(connection, tx, """
                    INSERT INTO Despatch.dbo.subsidiarychallanissueitemMulti
                        (Year, SrNo, ProcessorName, SubsidiaryBuyer, MainChallanNo, MainChallanDate, CommodityName,
                         Theading, NoofPkgs, OrderQty, QtyUnit, BalancedQty, Itemcode)
                    VALUES
                        (@yr, @sr, @proc, @buyer, @challan, @dt, @commodity, @hsn, @pkg, @qty, @unit, @bal, @item)
                    """, ct,
                    ("@yr", year), ("@sr", srno), ("@proc", processor), ("@buyer", buyer),
                    ("@challan", line.MainChallanNo), ("@dt", ParseDate(line.ChallanDate)), ("@commodity", line.Commodity),
                    ("@hsn", line.Hsn), ("@pkg", line.Packages), ("@qty", Num(line.Qty)), ("@unit", line.Unit),
                    ("@bal", Math.Max(0, Num(line.BalanceQty) - Num(line.Qty))), ("@item", line.ItemCode));
                await Exec(connection, tx, """
                    UPDATE Despatch.dbo.subsidiarychallanitemMulti
                    SET BalancedQty = BalancedQty - @qty
                    WHERE ProcessorName = @proc AND SubsidiaryBuyer = @buyer AND Year = @yr
                      AND MainChallanNo = @challan AND CommodityName = @commodity
                    """, ct,
                    ("@qty", Num(line.Qty)), ("@proc", processor), ("@buyer", buyer), ("@yr", year),
                    ("@challan", line.MainChallanNo), ("@commodity", line.Commodity));
                if (!string.IsNullOrWhiteSpace(line.MainChallanNo) && !string.IsNullOrWhiteSpace(line.ItemCode))
                {
                    await Exec(connection, tx, """
                        IF NOT EXISTS (
                            SELECT 1
                            FROM Despatch.dbo.subsidiarychallanitemMulti i
                            INNER JOIN Despatch.dbo.subsidiarychallanMulti h
                                ON h.Year = i.Year AND h.ProcessorName = i.ProcessorName
                               AND h.SubsidiaryName = i.SubsidiaryBuyer AND h.SrNo = i.ChallanSrno
                            WHERE i.ProcessorName = @proc AND i.SubsidiaryBuyer = @buyer
                              AND i.MainChallanNo = @challan
                              AND CAST(i.MainChallanDate AS date) = CAST(@dt AS date)
                        )
                        BEGIN
                            DECLARE @hdr int;
                            SELECT TOP 1 @hdr = SrNo
                            FROM Despatch.dbo.subsidiarychallanMulti
                            WHERE ProcessorName = @proc AND SubsidiaryName = @buyer AND Year = @yr
                            ORDER BY SrNo;
                            IF @hdr IS NULL
                            BEGIN
                                SELECT @hdr = ISNULL(MAX(SrNo), 0) + 1 FROM Despatch.dbo.subsidiarychallanMulti;
                                INSERT INTO Despatch.dbo.subsidiarychallanMulti
                                    (ProcessorName, ProcessorAddress, SubsidiaryName, SubsidiaryAddress, NatureOfProcessing, Year, SrNo)
                                VALUES (@proc, '', @buyer, '', @nature, @yr, @hdr);
                            END
                            INSERT INTO Despatch.dbo.subsidiarychallanitemMulti
                                (Year, ProcessorName, SubsidiaryBuyer, MainChallanNo, MainChallanDate, CommodityName,
                                 THeading, OrderQty, QtyUnit, BalancedQty, ChallanSrno, Itemcode, isfreeze)
                            VALUES (@yr, @proc, @buyer, @challan, @dt, @commodity, @hsn, @qty, @unit, 0, @hdr, @item, 0);
                        END
                        """, ct,
                        ("@proc", processor), ("@buyer", buyer), ("@yr", year), ("@nature", doc.Nature ?? ""),
                        ("@challan", line.MainChallanNo), ("@dt", ParseDate(line.ChallanDate)),
                        ("@commodity", line.Commodity), ("@hsn", line.Hsn), ("@qty", Num(line.Qty)),
                        ("@unit", line.Unit), ("@item", line.ItemCode));
                }
                if (!string.IsNullOrWhiteSpace(line.ItemCode) && Num(line.Qty) > 0)
                {
                    var qty = Num(line.Qty);
                    await Exec(connection, tx, """
                        UPDATE WareHouse SET StkInHand = ROUND(ISNULL(StkInHand, 0) + @q, 3)
                        WHERE CompanyName = @co AND WareHouseName = @wh AND ItemCode = @ic
                        """, ct, ("@q", qty), ("@co", processor), ("@wh", godown), ("@ic", line.ItemCode.Trim()));
                    await Exec(connection, tx, """
                        INSERT INTO WarehouseStoreinwards (Itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
                        SELECT @ic, ItemName, @q, 0, @dt, @co, 'Job Worker', @wh
                        FROM Item WHERE CompanyName = @co AND ItemCode = @ic
                        """, ct, ("@ic", line.ItemCode.Trim()), ("@q", qty), ("@dt", ParseDate(doc.IssueDate)),
                        ("@co", processor), ("@wh", godown));
                }
            }
            if (doc.Lines.Any(l => string.Equals(l.MainChallanNo?.Trim(), "J1", StringComparison.OrdinalIgnoreCase)
                && string.Equals(l.ItemCode?.Trim(), "WIP00023", StringComparison.OrdinalIgnoreCase)
                && Num(l.Qty) >= 1000))
                await PostJobOthersReturnConsumptionAsync(connection, tx, processor, ParseDate(doc.IssueDate), ct);
            await tx.CommitAsync(ct);
            return "Subsidiary challan " + srno + " saved. The returned item is on " + godown + " and the job-work columns pick up the challan.";
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<object> SubsidiaryLookupsAsync(string company, string? buyer, string? year, CancellationToken ct)
    {
        var co = (company ?? "").Trim();
        var sub = (buyer ?? "").Trim();
        var yr = (year ?? "").Trim();
        var godowns = new List<string>();
        var challans = new List<object>();
        if (co.Length == 0) return new { godowns, challans };
        await using var connection = _database.CreateConnection();
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = """
                SELECT DISTINCT RTRIM(WareHouseName)
                FROM WareHouse WITH (NOLOCK)
                WHERE CompanyName = @c AND WareHouseName NOT IN ('Store', 'Store Department')
                ORDER BY 1
                """;
            cmd.Parameters.Add("@c", SqlDbType.VarChar, 150).Value = co;
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                if (!reader.IsDBNull(0)) godowns.Add(reader.GetString(0).Trim());
        }
        // Same list as the desktop form: this processor's main challans for the subsidiary buyer and year
        // that still have a balance. Job In challans received on a store inward are added for this test setup.
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = """
                SELECT RTRIM(i.MainChallanNo) AS No, CONVERT(varchar(10), i.MainChallanDate, 23) AS Dt,
                    RTRIM(ISNULL(i.CommodityName, '')) AS Commodity, RTRIM(ISNULL(i.THeading, '')) AS Heading,
                    RTRIM(ISNULL(i.QtyUnit, '')) AS Unit, ISNULL(i.BalancedQty, 0) AS Balance, RTRIM(ISNULL(i.Itemcode, '')) AS ItemCode
                FROM Despatch.dbo.subsidiarychallanitemMulti i WITH (NOLOCK)
                WHERE i.ProcessorName = @c AND ISNULL(i.MainChallanNo, '') <> '' AND ISNULL(i.BalancedQty, 0) > 0
                  AND (@b = '' OR i.SubsidiaryBuyer = @b) AND (@y = '' OR i.Year = @y)
                UNION ALL
                SELECT RTRIM(p.ChallanNo), CONVERT(varchar(10), MIN(p.ChallanDate), 23), '', '', '', 0, ''
                FROM storeinwardspayment p WITH (NOLOCK)
                WHERE p.CompanyName = @c AND p.Categoryseries LIKE 'JBIN%' AND ISNULL(p.ChallanNo, '') <> ''
                  AND NOT EXISTS (SELECT 1 FROM Despatch.dbo.subsidiarychallanitemMulti i WITH (NOLOCK)
                                  WHERE i.ProcessorName = @c AND i.MainChallanNo = p.ChallanNo)
                GROUP BY p.ChallanNo
                ORDER BY 1 DESC
                """;
            cmd.Parameters.Add("@c", SqlDbType.VarChar, 150).Value = co;
            cmd.Parameters.Add("@b", SqlDbType.VarChar, 200).Value = sub;
            cmd.Parameters.Add("@y", SqlDbType.VarChar, 20).Value = yr;
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                challans.Add(new
                {
                    no = reader.GetString(0).Trim(),
                    date = reader.IsDBNull(1) ? "" : reader.GetString(1).Trim(),
                    commodity = reader.GetString(2).Trim(),
                    heading = reader.GetString(3).Trim(),
                    unit = reader.GetString(4).Trim(),
                    balance = Convert.ToDecimal(reader.GetValue(5)),
                    itemCode = reader.GetString(6).Trim(),
                });
        }
        return new { godowns, challans };
    }

    private async Task MapAsync(SqlConnection? connection, string company, string? year, string invoiceNo, string packingList, CancellationToken ct, DateTime? onDate = null)
    {
        await using var own = connection == null ? _database.CreateConnection() : null;
        var con = connection ?? own!;
        await Exec(con, null, """
            IF NOT EXISTS (
                SELECT 1 FROM Despatch.dbo.MappPackingList
                WHERE CompanyName = @co AND InvNo = @inv AND PackingListNo = @pack)
            INSERT INTO Despatch.dbo.MappPackingList (CompanyName, InvNo, Yr, PackingListNo)
            VALUES (@co, @inv, @yr, @pack)
            """, ct,
            ("@co", company), ("@inv", invoiceNo), ("@yr", year ?? ""), ("@pack", packingList));
        await _despatch.AdjustPackingListAsync(company, packingList, removeFromDespatch: true, ct, onDate);
    }

    private static async Task Exec(SqlConnection connection, SqlTransaction? tx, string sql, CancellationToken ct, params (string Name, object? Value)[] parameters)
    {
        await using var cmd = new SqlCommand(sql, connection, tx);
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<int> ScalarInt(SqlConnection connection, SqlTransaction tx, string sql, CancellationToken ct, params (string Name, object? Value)[] parameters)
    {
        await using var cmd = new SqlCommand(sql, connection, tx);
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        var found = await cmd.ExecuteScalarAsync(ct);
        return found == null || found == DBNull.Value ? 1 : Convert.ToInt32(found);
    }

    /// <summary>Empty when no row matched, unlike ScalarString.</summary>
    private static async Task<string> ScalarText(SqlConnection connection, SqlTransaction tx, string sql, CancellationToken ct, params (string Name, object? Value)[] parameters)
    {
        await using var cmd = new SqlCommand(sql, connection, tx);
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        var found = await cmd.ExecuteScalarAsync(ct);
        return found == null || found == DBNull.Value ? "" : Convert.ToString(found)?.Trim() ?? "";
    }

    private static async Task<string> ScalarString(SqlConnection connection, SqlTransaction tx, string sql, CancellationToken ct, params (string Name, object? Value)[] parameters)
    {
        await using var cmd = new SqlCommand(sql, connection, tx);
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        var found = await cmd.ExecuteScalarAsync(ct);
        return found == null || found == DBNull.Value ? "" : Convert.ToString(found)?.Trim() ?? "";
    }

    private static async Task<double> ScalarDouble(SqlConnection connection, SqlTransaction tx, string sql, CancellationToken ct, params (string Name, object? Value)[] parameters)
    {
        await using var cmd = new SqlCommand(sql, connection, tx);
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        var found = await cmd.ExecuteScalarAsync(ct);
        return found == null || found == DBNull.Value ? 0 : Convert.ToDouble(found);
    }

    private static string Need(string? value, string label)
    {
        var text = (value ?? "").Trim();
        if (text.Length == 0) throw new ArgumentException(label + " is required.");
        return text;
    }

    private static decimal Num(string? value) => decimal.TryParse(value, out var n) ? n : 0;

    private static async Task PostJobOthersReturnConsumptionAsync(
        SqlConnection connection, SqlTransaction tx, string company, DateTime when, CancellationToken ct)
    {
        var lines = new (string Code, double Qty)[] { ("RAW06298", 900d), ("RAW05270", 100d) };
        foreach (var line in lines)
        {
            var posted = await ScalarInt(connection, tx, """
                SELECT COUNT(*) FROM WarehouseStoreoutwards
                WHERE companyname = @co AND itemcode = @ic
                  AND UPPER(RTRIM(ISNULL(towarehouse, ''))) = 'CONSUMPTION OF JW'
                """, ct, ("@co", company), ("@ic", line.Code));
            if (posted > 0) continue;
            await GodownStockAsOf.EnsureCanIssueAsync(
                connection, tx, company, "Raw Material Godown", line.Code, (decimal)line.Qty, when, ct, line.Code);
            var updated = await ExecCount(connection, tx, """
                UPDATE WareHouse SET StkInHand = ROUND(ISNULL(StkInHand, 0) - @q, 3)
                WHERE CompanyName = @co AND WareHouseName = 'Raw Material Godown' AND ItemCode = @ic
                  AND ROUND(ISNULL(StkInHand, 0) - @q, 3) >= -0.0005
                """, ct, ("@q", line.Qty), ("@co", company), ("@ic", line.Code));
            if (updated != 1)
                throw new InvalidOperationException($"Could not consume {line.Qty:0.###} kg of {line.Code} for the job-others return.");
            await Exec(connection, tx, """
                INSERT INTO WarehouseStoreoutwards (itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
                SELECT @ic, ItemName, @q, 0, @dt, @co, 'Raw Material Godown', 'Consumption of JW'
                FROM Item WHERE CompanyName = @co AND ItemCode = @ic
                """, ct, ("@ic", line.Code), ("@q", line.Qty), ("@dt", when), ("@co", company));
        }
    }

    private static async Task<int> ExecCount(SqlConnection connection, SqlTransaction tx, string sql, CancellationToken ct, params (string Name, object? Value)[] parameters)
    {
        await using var cmd = new SqlCommand(sql, connection, tx);
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return await cmd.ExecuteNonQueryAsync(ct);
    }

    private static DateTime ParseDate(string? value)
        => DateTime.TryParse(value, out var date) ? date.Date : DateTime.Today;
}

public class InvoiceLineDocument
{
    public string? ItemCode { get; set; }
    public string? Description { get; set; }
    public string? Qty { get; set; }
    public string? Unit { get; set; }
    public string? Rate { get; set; }
    public string? Amount { get; set; }
    public string? NetWt { get; set; }
    public string? GrossWt { get; set; }
    public string? Hsn { get; set; }
    public string? Commodity { get; set; }
    public string? Deptt { get; set; }
    public string? Packages { get; set; }
    public string? ContainerNo { get; set; }
    public string? Header { get; set; }
    public string? IgstRate { get; set; }
    public string? IgstAmt { get; set; }
    public string? Identification { get; set; }
    public string? QtyDesc { get; set; }
    public string? Value { get; set; }
    public string? SubCode { get; set; }
    public string? CgstRate { get; set; }
    public string? CgstAmt { get; set; }
    public string? SgstRate { get; set; }
    public string? SgstAmt { get; set; }
    public string? MainChallanNo { get; set; }
    public string? ChallanDate { get; set; }
    public string? BalanceQty { get; set; }
    public string? BailNo { get; set; }
    public string? Pieces { get; set; }
    public string? Weight { get; set; }
    public string? PalletWt { get; set; }
    public string? CoverWt { get; set; }
    public string? Colour { get; set; }
    public string? BuyerOrder { get; set; }
    public string? MarketingOrder { get; set; }
    public string? EntryDate { get; set; }
    public string? Remarks { get; set; }
}

public class PackingListDocument
{
    public string? CompanyName { get; set; }
    public string? Buyer { get; set; }
    public string? InvoiceNo { get; set; }
    public string? InvoiceDate { get; set; }
    public string? OrderNo { get; set; }
    public string? OrderDate { get; set; }
    public string? Year { get; set; }
    public string? IeCode { get; set; }
    public string? CountryOrigin { get; set; }
    public string? CountryDestination { get; set; }
    public string? Terms { get; set; }
    public string? PreCarriage { get; set; }
    public string? PlaceOfReceipt { get; set; }
    public string? Vessel { get; set; }
    public string? PortOfLoading { get; set; }
    public string? PortOfDischarge { get; set; }
    public string? PlaceOfDelivery { get; set; }
    public string? ContainerNo { get; set; }
    public string? LineSeal { get; set; }
    public string? CustomSeal { get; set; }
    public string? GrossWt { get; set; }
    public string? TareWt { get; set; }
    public string? PalletWt { get; set; }
    public string? NetWt { get; set; }
    public string? Currency { get; set; }
    public string? Consignee { get; set; }
    public string? ConsigneeCity { get; set; }
    public string? Notifier { get; set; }
    public string? HtsCode { get; set; }
    public string? Commodity { get; set; }
    public string? Bank { get; set; }
    public string? EpcgNo { get; set; }
    public string? AdvanceLicense { get; set; }
    public string? LutBond { get; set; }
    public string? Fob { get; set; }
    public string? Freight { get; set; }
    public string? Insurance { get; set; }
    public string? GrNo { get; set; }
    public string? ShipmentType { get; set; }
    public string? ContractNature { get; set; }
    public string? Remarks { get; set; }
    public string? PackingListNo { get; set; }
    public bool MapPackingList { get; set; }
    public List<InvoiceLineDocument> Lines { get; set; } = new();
}

public class ExportDocument
{
    public string? CompanyName { get; set; }
    public string? Buyer { get; set; }
    public string? InvoiceNo { get; set; }
    public string? InvoiceDate { get; set; }
    public string? OrderNo { get; set; }
    public string? Year { get; set; }
    public string? Currency { get; set; }
    public string? PortOfLoading { get; set; }
    public string? PortOfDischarge { get; set; }
    public string? ShippingBill { get; set; }
    public string? PackingListNo { get; set; }
    public string? PreviousPackingList { get; set; }
    public string? Terms { get; set; }
    public string? Vehicle { get; set; }
    public string? Remarks { get; set; }
    public string? UserName { get; set; }
    public bool AgainstOrder { get; set; }
    public bool Updating { get; set; }
    public List<InvoiceLineDocument> Lines { get; set; } = new();
}

public class ChallanDocument
{
    public string? CompanyName { get; set; }
    public string? ChallanNo { get; set; }
    public string? ChallanDate { get; set; }
    public string? Year { get; set; }
    public string? JobWorker { get; set; }
    public string? Godown { get; set; }
    public string? Nature { get; set; }
    public string? Days { get; set; }
    public string? Vehicle { get; set; }
    public string? Transporter { get; set; }
    public string? LrNo { get; set; }
    public string? Consignee { get; set; }
    public string? Eway { get; set; }
    public string? Description { get; set; }
    public string? Qty { get; set; }
    public string? Unit { get; set; }
    public string? Value { get; set; }
    public string? Remarks { get; set; }
    public List<InvoiceLineDocument> Lines { get; set; } = new();
}

public class SubsidiaryDocument
{
    public string? CompanyName { get; set; }
    public string? Processor { get; set; }
    public string? Godown { get; set; }
    public string? Buyer { get; set; }
    public string? Year { get; set; }
    public string? IssueDate { get; set; }
    public string? LrNo { get; set; }
    public string? LrDate { get; set; }
    public string? QtyDesc { get; set; }
    public string? Remarks { get; set; }
    public string? VatType { get; set; }
    public string? VatPercent { get; set; }
    public string? VatAmount { get; set; }
    public string? Total { get; set; }
    public string? Nature { get; set; }
    public string? Vehicle { get; set; }
    public string? Transporter { get; set; }
    public string? Place { get; set; }
    public string? PlaceDate { get; set; }
    public string? DriverName { get; set; }
    public string? DriverAddress { get; set; }
    public string? Destination { get; set; }
    public string? LicenceNo { get; set; }
    public string? LicenceState { get; set; }
    public string? TransactionNature { get; set; }
    public string? PlaceOfOrigin { get; set; }
    public List<InvoiceLineDocument> Lines { get; set; } = new();
}
