using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Caching.Memory;
using POApprovalAPI.Documents;
using POApprovalAPI.Models;
using QuestPDF.Fluent;

namespace POApprovalAPI.Services;

public class SalesInvoiceViewerService
{
    private const string CompaniesCacheKey = "sales-invoice-viewer:companies";
    private const int DefaultDays = 90;

    private readonly DatabaseService _db;
    private readonly DomesticInvoiceService _domestic;
    private readonly IMemoryCache _cache;

    public SalesInvoiceViewerService(DatabaseService db, DomesticInvoiceService domestic, IMemoryCache cache)
    {
        _db = db;
        _domestic = domestic;
        _cache = cache;
    }

    public async Task<List<SalesInvoiceCompany>> CompaniesAsync(CancellationToken ct)
    {
        if (_cache.TryGetValue(CompaniesCacheKey, out List<SalesInvoiceCompany>? cached) && cached != null)
            return cached;

        await using var con = _db.CreateConnection();
        var list = await Rows(con, """
            SELECT f.SrNo, f.Name, ISNULL(f.DispatchCode,'') DispatchCode
            FROM Despatch.dbo.FactoryInfo f WITH (NOLOCK)
            WHERE EXISTS (SELECT 1 FROM Despatch.dbo.DomesticInvoice d WITH (NOLOCK)
                          WHERE d.CompanyName = f.Name AND d.InvDate >= DATEADD(year, -2, GETDATE()))
               OR EXISTS (SELECT 1 FROM Despatch.dbo.ExportInvoice e WITH (NOLOCK)
                          WHERE e.CompanyName = f.Name AND e.InvDate >= DATEADD(year, -2, GETDATE()))
            ORDER BY f.OrderPosition, f.Name
            """, ct, r => new SalesInvoiceCompany
        {
            Id = r.IsDBNull(0) ? 0 : Convert.ToInt32(r.GetValue(0)),
            Name = S(r, "Name").Trim(),
            Code = S(r, "DispatchCode").Trim(),
        });

        _cache.Set(CompaniesCacheKey, list, TimeSpan.FromMinutes(15));
        return list;
    }

    public async Task<SalesInvoiceSearchResult> SearchAsync(
        string? type, string? companyId, string? search, string? fromDate, string? toDate, int limit, CancellationToken ct)
    {
        var kind = NormalizeType(type, allowAll: true);
        limit = limit <= 0 ? 100 : Math.Min(limit, 500);
        var term = (search ?? "").Trim();
        var from = ParseDate(fromDate);
        var to = ParseDate(toDate);
        var allTime = false;
        if (from == null && to == null)
        {
            if (term.Length == 0)
            {
                to = DateTime.Today;
                from = DateTime.Today.AddDays(-DefaultDays);
            }
            else
            {
                allTime = true;
            }
        }
        if (from != null && to != null && from > to) (from, to) = (to, from);

        var companies = await CompaniesAsync(ct);
        string? company = null;
        if (!string.IsNullOrWhiteSpace(companyId))
        {
            company = ResolveCompany(companies, companyId)?.Name
                ?? throw new ArgumentException("Unknown company.");
        }

        var items = new List<SalesInvoiceSearchRow>();
        await using var con = _db.CreateConnection();
        if (kind is "all" or "domestic")
            items.AddRange(await SearchDomestic(con, company, term, from, to, limit + 1, ct));
        if (kind is "all" or "export")
            items.AddRange(await SearchExport(con, company, term, from, to, limit + 1, ct));

        foreach (var row in items)
            row.CompanyId = ResolveCompany(companies, row.CompanyName)?.Id ?? 0;

        var ordered = items
            .OrderByDescending(r => r.InvDate)
            .ThenByDescending(r => r.DisplayNo, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new SalesInvoiceSearchResult
        {
            Items = ordered.Take(limit).ToList(),
            FromDate = from?.ToString("yyyy-MM-dd") ?? "",
            ToDate = to?.ToString("yyyy-MM-dd") ?? "",
            AllTime = allTime,
            Limit = limit,
            Truncated = ordered.Count > limit,
        };
    }

    public async Task<SalesInvoiceDetail?> DetailAsync(
        string? type, string? invNo, string? companyId, string? suffix, bool? merchant, CancellationToken ct)
    {
        var kind = NormalizeType(type, allowAll: false);
        if (kind == "domestic")
        {
            var loaded = await LoadDomestic(invNo, companyId, suffix, merchant, ct);
            return loaded?.Detail;
        }
        return await LoadExport(invNo, companyId, suffix, ct);
    }

    public async Task<(byte[] Pdf, string FileName)?> PdfAsync(
        string? type, string? invNo, string? companyId, string? suffix, bool? merchant, CancellationToken ct)
    {
        var kind = NormalizeType(type, allowAll: false);
        if (kind == "domestic")
        {
            var loaded = await LoadDomestic(invNo, companyId, suffix, merchant, ct);
            if (loaded == null) return null;
            var copy = string.IsNullOrWhiteSpace(loaded.Print.CopyTitle) ? "ORIGINAL FOR RECIPIENT" : loaded.Print.CopyTitle;
            var pdf = new DomesticInvoicePdfDocument(loaded.Print.Invoice, loaded.Print.Rows, copy).GeneratePdf();
            return (pdf, FileName("domestic", loaded.Detail));
        }

        var detail = await LoadExport(invNo, companyId, suffix, ct);
        if (detail == null) return null;
        return (new ExportInvoicePdfDocument(detail).GeneratePdf(), FileName("export", detail));
    }

    private sealed record DomesticLoaded(DomesticPrintDocument Print, SalesInvoiceDetail Detail);

    private async Task<DomesticLoaded?> LoadDomestic(
        string? invNo, string? companyId, string? suffix, bool? merchant, CancellationToken ct)
    {
        var key = (invNo ?? "").Trim();
        if (key.Length == 0) throw new ArgumentException("Invoice number is required.");
        var companies = await CompaniesAsync(ct);
        var company = string.IsNullOrWhiteSpace(companyId) ? null : ResolveCompany(companies, companyId)?.Name
            ?? throw new ArgumentException("Unknown company.");

        var filters = new StringBuilder();
        var ps = new List<SqlParameter> { P("@s", key) };
        if (double.TryParse(key, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            filters.Append(" AND (InvType=@s OR InvNo=@num)");
            ps.Add(P("@num", number));
        }
        else
        {
            filters.Append(" AND InvType=@s");
        }
        if (company != null) { filters.Append(" AND CompanyName=@c"); ps.Add(P("@c", company)); }
        if (!string.IsNullOrWhiteSpace(suffix)) { filters.Append(" AND Suffix=@y"); ps.Add(P("@y", suffix.Trim())); }
        if (merchant == true) filters.Append(" AND MerchantExport='yes'");
        if (merchant == false) filters.Append(" AND ISNULL(MerchantExport,'no')<>'yes'");

        string foundCompany, foundSuffix;
        int foundNo;
        bool foundMerchant, cancelled;
        await using (var con = _db.CreateConnection())
        await using (var cmd = new SqlCommand($"""
            SELECT TOP 1 InvNo, ISNULL(Suffix,'') Suffix, CompanyName, ISNULL(MerchantExport,'no') MerchantExport, ISNULL(IsCancel,'') IsCancel
            FROM Despatch.dbo.DomesticInvoice WITH (NOLOCK)
            WHERE 1=1 {filters}
            ORDER BY InvDate DESC
            """, con))
        {
            cmd.Parameters.AddRange(ps.ToArray());
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) return null;
            foundNo = Convert.ToInt32(reader.GetValue(0));
            foundSuffix = S(reader, "Suffix");
            foundCompany = S(reader, "CompanyName");
            foundMerchant = Yes(S(reader, "MerchantExport"));
            cancelled = Yes(S(reader, "IsCancel"));
        }

        DomesticPrintDocument print;
        try
        {
            print = await _domestic.PrintAsync(foundCompany, foundSuffix, foundNo, foundMerchant, false, "", ct);
        }
        catch (ArgumentException)
        {
            return null;
        }

        var factory = await FactoryAsync(foundCompany, ct);
        var detail = MapDomestic(print, factory, cancelled);
        detail.CompanyId = ResolveCompany(companies, foundCompany)?.Id ?? 0;
        return new DomesticLoaded(print, detail);
    }

    private static SalesInvoiceDetail MapDomestic(DomesticPrintDocument print, Dictionary<string, string> factory, bool cancelled)
    {
        var inv = print.Invoice;
        var row = print.Rows.FirstOrDefault() ?? new Dictionary<string, string?>();
        string R(string key) => V(row, key);

        var lines = inv.Lines
            .Where(l => !string.IsNullOrWhiteSpace(l.Commodity) || !string.IsNullOrWhiteSpace(l.ItemDesc))
            .Select((l, i) => new SalesInvoiceLine
            {
                SrNo = i + 1,
                Packages = l.NoOfPkg,
                Commodity = l.Commodity,
                Description = l.ItemDesc,
                Hsn = l.Hsn,
                Uom = l.Uom,
                Qty = l.Qty,
                Rate = l.Rate,
                Amount = l.Amount,
                NetWt = l.NetWt,
                GrossWt = l.GrossWt,
                CgstRate = l.CgstRate,
                CgstAmt = l.CgstAmt,
                SgstRate = l.SgstRate,
                SgstAmt = l.SgstAmt,
                IgstRate = l.IgstRate,
                IgstAmt = l.IgstAmt,
            }).ToList();

        var totals = Totals(lines);
        totals.Freight = inv.Freight;
        totals.TcsPercent = inv.TcsPercent;
        totals.Tcs = Num(R("TCSAmt"));
        totals.GrandTotal = inv.GrandTotal;
        totals.AmountInWords = First(R("TotalAmtWord"), DomesticInvoiceMath.RupeesInWords(inv.GrandTotal));

        var display = First(inv.GstInvNo, R("GSTInvNo"), inv.InvType, inv.InvNo.ToString(CultureInfo.InvariantCulture));
        return new SalesInvoiceDetail
        {
            Type = "domestic",
            InvNo = inv.InvNo.ToString(CultureInfo.InvariantCulture),
            DisplayNo = display,
            Suffix = inv.Suffix,
            Merchant = inv.MerchantExport,
            CompanyName = inv.CompanyName,
            CompanyAddress = First(R("DispatchAddress"), Get(factory, "DispatchAddress")),
            CompanyGstNo = Get(factory, "NewGSTNo"),
            CompanyIec = First(R("CompanyIECCode"), Get(factory, "importerscode")),
            GroupTag = First(R("GroupTag"), Get(factory, "GroupTag")),
            InvDate = IsoDate(inv.InvDate),
            TypeOfInvoice = First(inv.TypeOfInvoice, "Tax Invoice"),
            Cancelled = cancelled,
            Currency = First(inv.Currency, "INR"),
            CurrencySymbol = First(inv.CurrencyValue, "Rs."),
            ExchangeRate = 1,
            Buyer = new SalesInvoiceParty
            {
                Name = inv.BuyerName,
                Address = Join(R("Address"), R("City"), R("State"), R("PinCode"), R("Country")),
                GstNo = R("NewGSTNo"),
                PanNo = R("BuyerPanNo"),
            },
            Consignee = new SalesInvoiceParty
            {
                Name = inv.ConsigneeName,
                Address = First(inv.ConsigneeAddress, R("Consignee")),
                GstNo = R("ConsigneeGSTNo"),
            },
            Notifier = inv.Notifier,
            Shipping = Fields(
                ("Transporter", inv.TransportName),
                ("LR No.", inv.LrNo),
                ("LR Date", DisplayDate(inv.LrDate)),
                ("Vehicle No.", inv.VehicleNo),
                ("Destination", inv.Destination),
                ("Place of Supply", inv.State),
                ("Terms of Delivery", inv.TermsOfDelivery),
                ("Despatch Doc. No.", inv.DespatchNo),
                ("Despatch Date", DisplayDate(inv.DespatchDate)),
                ("E-Way Bill No.", inv.EwayNo),
                ("Packing List No.", inv.PackingListNo),
                ("Dispatched From", inv.DispatchFrom ? Join(inv.DispatchFromName, inv.DispatchFromAddress) : "")),
            References = Fields(
                ("Buyer's Order No.", inv.BuyerOrderNo),
                ("Buyer's Order Date", DisplayDate(inv.BuyerOrderDate)),
                ("Terms of Payment", inv.TermsOfPayment),
                ("Delivery Challan", inv.DelChallanNo),
                ("Department", inv.Department),
                ("Account Head", inv.AccountHead),
                ("Tariff Heading", inv.TariffHeading),
                ("Insurance Policy", inv.InsurancePolicyNo),
                ("Notification", inv.Notification),
                ("Advance Licence", inv.AdvanceLicense),
                ("Merchant Export", inv.MerchantExport ? "Yes" : ""),
                ("Copy", print.CopyTitle)),
            Lines = lines,
            Totals = totals,
            Remarks = inv.Remarks,
            Declaration = First(R("InvoiceDecl"), Get(factory, "InvoiceDecl")),
            Terms = First(R("TermsNCondition"), Get(factory, "TermsNCondition")),
            BankDetails = First(R("nBankdetail"), Get(factory, "nBankdetail")),
        };
    }

    private async Task<SalesInvoiceDetail?> LoadExport(string? invNo, string? companyId, string? suffix, CancellationToken ct)
    {
        var key = (invNo ?? "").Trim();
        if (key.Length == 0) throw new ArgumentException("Invoice number is required.");
        var companies = await CompaniesAsync(ct);
        var company = string.IsNullOrWhiteSpace(companyId) ? null : ResolveCompany(companies, companyId)?.Name
            ?? throw new ArgumentException("Unknown company.");

        await using var con = _db.CreateConnection();
        var filters = new StringBuilder();
        var ps = new List<SqlParameter> { P("@n", key) };
        if (company != null) { filters.Append(" AND CompanyName=@c"); ps.Add(P("@c", company)); }
        if (!string.IsNullOrWhiteSpace(suffix)) { filters.Append(" AND ARESuffix=@y"); ps.Add(P("@y", suffix.Trim())); }
        var headers = await DictRows(con, $"""
            SELECT TOP 1 * FROM Despatch.dbo.ExportInvoice WITH (NOLOCK)
            WHERE InvNo=@n {filters}
            ORDER BY InvDate DESC
            """, ct, ps.ToArray());
        if (headers.Count == 0) return null;
        var h = headers[0];
        string H(string k) => Get(h, k);

        var companyName = H("CompanyName").Trim();
        var year = H("ARESuffix");
        var lineRows = await DictRows(con, """
            SELECT * FROM Despatch.dbo.ExportInvItem WITH (NOLOCK)
            WHERE InvNo=@n AND CompanyName=@c AND Yr=@y
            """, ct, P("@n", H("InvNo")), P("@c", H("CompanyName")), P("@y", year));

        var view = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var rows = await DictRows(con, """
                SELECT TOP 1 DispatchAddress, firmname, Address, City, State, Country, NewGSTNo, NEWGSTINVNO,
                       InvoiceDecl, InvoiceDecl1, importerscode, CompanyIECCode, GroupTag, CurrencyConv
                FROM Despatch.dbo.Vw_ExportInvoice WITH (NOLOCK)
                WHERE InvNo=@n AND CompanyName=@c AND ARESuffix=@y
                """, ct, P("@n", H("InvNo")), P("@c", H("CompanyName")), P("@y", year));
            if (rows.Count > 0) view = rows[0];
        }
        catch (SqlException)
        {
        }
        string W(string k) => Get(view, k);

        var factory = await FactoryAsync(companyName, ct);

        var consigneeName = "";
        var consigneeAddress = H("Consignee");
        if (H("ConsigneeCode").Length > 0)
        {
            var cons = await DictRows(con, """
                SELECT TOP 1 consigneename, City, ConsigneeAdd FROM Despatch.dbo.consignee WITH (NOLOCK)
                WHERE Consigneecode=@code
                """, ct, P("@code", H("ConsigneeCode")));
            if (cons.Count > 0)
            {
                consigneeName = Get(cons[0], "consigneename");
                if (consigneeAddress.Length == 0)
                    consigneeAddress = Join(Get(cons[0], "ConsigneeAdd"), Get(cons[0], "City"));
            }
        }

        var lines = lineRows.Select((l, i) => new SalesInvoiceLine
        {
            SrNo = i + 1,
            Packages = Get(l, "NoofPkg"),
            Commodity = Get(l, "Commodity"),
            Description = Join(Get(l, "ItemDesc"), Get(l, "CommodityRemarks")),
            Hsn = Get(l, "HSNCode"),
            Uom = Get(l, "Unit"),
            Qty = Num(Get(l, "Qty")),
            Rate = Num(Get(l, "Rate")),
            Amount = Num(Get(l, "Amount")),
            NetWt = Num(Get(l, "NetWt")),
            GrossWt = Num(Get(l, "GrossWt")),
            CgstRate = Num(Get(l, "CGSTrate")),
            CgstAmt = Num(Get(l, "CGSTamt")),
            SgstRate = Num(Get(l, "SGSTRate")),
            SgstAmt = Num(Get(l, "SGSTAmt")),
            IgstRate = Num(Get(l, "IGSTrate")),
            IgstAmt = Num(Get(l, "IGSTAmt")),
        }).ToList();

        var totals = Totals(lines);
        totals.Freight = Num(H("Frieght"));
        totals.TcsPercent = Num(H("TCSPer"));
        totals.Tcs = Num(H("TCSAmt"));
        totals.GrandTotal = Num(H("TotalAmt"));
        if (totals.GrandTotal == 0) totals.GrandTotal = totals.Taxable + totals.Cgst + totals.Sgst + totals.Igst + totals.Freight + totals.Tcs;
        var gst = totals.Cgst + totals.Sgst + totals.Igst;
        totals.TaxIncluded = gst == 0 || Math.Abs(totals.GrandTotal - (totals.Taxable + totals.Freight + totals.Tcs)) > 1;
        var currency = First(H("Currency"), "INR");
        totals.AmountInWords = First(H("TotalAmtWord"),
            currency.Equals("INR", StringComparison.OrdinalIgnoreCase) ? DomesticInvoiceMath.RupeesInWords(totals.GrandTotal) : "");

        var rate = Num(W("CurrencyConv"));
        var advance = Yes(H("AdvanceLic")) || Yes(H("IsDFIA"));
        return new SalesInvoiceDetail
        {
            Type = "export",
            InvNo = H("InvNo"),
            DisplayNo = H("InvNo"),
            Suffix = year,
            CompanyId = ResolveCompany(companies, companyName)?.Id ?? 0,
            CompanyName = companyName,
            CompanyAddress = First(W("DispatchAddress"), Get(factory, "DispatchAddress")),
            CompanyGstNo = Get(factory, "NewGSTNo"),
            CompanyIec = First(W("importerscode"), Get(factory, "importerscode")),
            GroupTag = First(W("GroupTag"), Get(factory, "GroupTag")),
            InvDate = IsoDate(H("InvDate")),
            TypeOfInvoice = First(H("TypeOfInvoice"), "Export Invoice"),
            Cancelled = Yes(H("IsCancel")),
            Currency = currency,
            CurrencySymbol = First(H("CurrencyValue"), currency),
            ExchangeRate = rate > 0 ? rate : 1,
            Buyer = new SalesInvoiceParty
            {
                Name = First(H("BuyerName"), W("firmname")),
                Address = Join(W("Address"), W("City"), W("State"), W("Country")),
                GstNo = W("NewGSTNo"),
            },
            Consignee = new SalesInvoiceParty { Name = consigneeName, Address = consigneeAddress },
            Notifier = H("Notifier"),
            Shipping = Fields(
                ("Mode of Transport", H("ModeTransport")),
                ("Vehicle / Vessel No.", H("VehicalNo")),
                ("Port Code", H("PORTCode")),
                ("Place of Discharge", H("Destination")),
                ("Final Destination", H("DestPlace")),
                ("Terms of Delivery", H("TermsOfDelivery")),
                ("Transporter", H("TransportName")),
                ("LR No.", H("LRNo")),
                ("LR Date", DisplayDate(H("LRDate"))),
                ("Despatch Doc. No.", H("DespatchNo")),
                ("Despatch Date", DisplayDate(H("DespatchDate"))),
                ("Container No.", H("ContainerNo")),
                ("Bottle Seal No.", H("BottleSealNo")),
                ("Packing List No.", H("PackingListNo")),
                ("Packages", H("PackageNo")),
                ("Shipping Bill No.", H("ShippingBillNo")),
                ("Shipping Bill Date", DisplayDate(H("ShippingBDTE"))),
                ("EGM No.", H("EGMNumber")),
                ("EGM Date", DisplayDate(H("EGMdt")))),
            References = Fields(
                ("Buyer's Order No.", H("BuyerOrderNo")),
                ("Buyer's Order Date", DisplayDate(H("BuyerDate"))),
                ("Terms of Payment", H("TermsOfPayment")),
                ("Being Export", H("BeingExport")),
                ("LUT / UT-1 Bond", H("UT1BondNo")),
                ("ARE No.", H("ARENo")),
                ("Advance Licence", advance ? H("AdvNo") : ""),
                ("EPCG No.", Yes(H("EPCGLic")) ? H("EPCGNo") : ""),
                ("Bill of Export No.", H("BillofExportNo")),
                ("Delivery Challan", H("DelChallanNo")),
                ("Tariff Heading", H("THeading")),
                ("Department", H("Deptt")),
                ("Account Head", H("AccountHead")),
                ("Commercial Invoice", Yes(H("iscommercial")) ? H("commercialInvno") : ""),
                ("Insurance Policy", Yes(H("CheckInsurance")) ? H("Insurance") : ""),
                ("Certificate", H("AREDetails"))),
            Lines = lines,
            Totals = totals,
            Remarks = JoinLines(H("Remarks"), H("PkgsDetails"), H("Note")),
            Declaration = JoinLines(First(W("InvoiceDecl"), Get(factory, "InvoiceDecl")), W("InvoiceDecl1")),
            Terms = Get(factory, "TermsNCondition"),
            BankDetails = First(Get(factory, "SEZBankdtl"), Get(factory, "nBankdetail")),
        };
    }

    private async Task<Dictionary<string, string>> FactoryAsync(string company, CancellationToken ct)
    {
        await using var con = _db.CreateConnection();
        var rows = await DictRows(con, """
            SELECT TOP 1 DispatchAddress, NewGSTNo, importerscode, nBankdetail, SEZBankdtl, InvoiceDecl, TermsNCondition, GroupTag
            FROM Despatch.dbo.FactoryInfo WITH (NOLOCK) WHERE Name=@c
            """, ct, P("@c", company));
        return rows.Count > 0 ? rows[0] : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    private static async Task<List<SalesInvoiceSearchRow>> SearchDomestic(
        SqlConnection con, string? company, string term, DateTime? from, DateTime? to, int top, CancellationToken ct)
    {
        var (filters, ps) = Filters("d.CompanyName", "d.InvDate", company, from, to, top);
        if (term.Length > 0)
        {
            ps.Add(P("@like", "%" + EscapeLike(term) + "%"));
            if (double.TryParse(term, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            {
                filters.Append(" AND (d.BuyerName LIKE @like OR d.InvType LIKE @like OR d.InvNo=@num)");
                ps.Add(P("@num", number));
            }
            else
            {
                filters.Append(" AND (d.BuyerName LIKE @like OR d.InvType LIKE @like)");
            }
        }

        return await Rows(con, $"""
            SELECT TOP (@top) d.InvNo, ISNULL(d.InvType,'') InvType, ISNULL(d.Suffix,'') Suffix, d.CompanyName, d.InvDate,
                   ISNULL(d.BuyerName,'') BuyerName, ISNULL(d.TypeOfInvoice,'') TypeOfInvoice, ISNULL(d.TotalAmt,0) TotalAmt,
                   ISNULL(d.Currency,'') Currency, ISNULL(d.Currencyvalue,'') Currencyvalue,
                   ISNULL(d.MerchantExport,'no') MerchantExport, ISNULL(d.IsCancel,'') IsCancel
            FROM Despatch.dbo.DomesticInvoice d WITH (NOLOCK)
            WHERE 1=1 {filters}
            ORDER BY d.InvDate DESC, d.InvNo DESC
            """, ct, r =>
        {
            var no = Convert.ToInt64(r.GetValue(r.GetOrdinal("InvNo"))).ToString(CultureInfo.InvariantCulture);
            return new SalesInvoiceSearchRow
            {
                Type = "domestic",
                InvNo = no,
                DisplayNo = First(S(r, "InvType"), no),
                Suffix = S(r, "Suffix"),
                CompanyName = S(r, "CompanyName").Trim(),
                InvDate = IsoDate(r, "InvDate"),
                BuyerName = S(r, "BuyerName"),
                TypeOfInvoice = S(r, "TypeOfInvoice"),
                Amount = DecValue(r, "TotalAmt"),
                Currency = First(S(r, "Currency"), "INR"),
                CurrencySymbol = First(S(r, "Currencyvalue"), "Rs."),
                Merchant = Yes(S(r, "MerchantExport")),
                Cancelled = Yes(S(r, "IsCancel")),
            };
        }, ps.ToArray());
    }

    private static async Task<List<SalesInvoiceSearchRow>> SearchExport(
        SqlConnection con, string? company, string term, DateTime? from, DateTime? to, int top, CancellationToken ct)
    {
        var (filters, ps) = Filters("e.CompanyName", "e.InvDate", company, from, to, top);
        if (term.Length > 0)
        {
            ps.Add(P("@like", "%" + EscapeLike(term) + "%"));
            filters.Append(" AND (e.BuyerName LIKE @like OR e.InvNo LIKE @like)");
        }

        return await Rows(con, $"""
            SELECT TOP (@top) e.InvNo, ISNULL(e.ARESuffix,'') ARESuffix, e.CompanyName, e.InvDate,
                   ISNULL(e.BuyerName,'') BuyerName, ISNULL(e.TypeOfInvoice,'') TypeOfInvoice, ISNULL(e.TotalAmt,0) TotalAmt,
                   ISNULL(e.Currency,'') Currency, ISNULL(e.CurrencyValue,'') CurrencyValue, ISNULL(e.IsCancel,'') IsCancel
            FROM Despatch.dbo.ExportInvoice e WITH (NOLOCK)
            WHERE 1=1 {filters}
            ORDER BY e.InvDate DESC, e.InvNo DESC
            """, ct, r => new SalesInvoiceSearchRow
        {
            Type = "export",
            InvNo = S(r, "InvNo"),
            DisplayNo = S(r, "InvNo"),
            Suffix = S(r, "ARESuffix"),
            CompanyName = S(r, "CompanyName").Trim(),
            InvDate = IsoDate(r, "InvDate"),
            BuyerName = S(r, "BuyerName"),
            TypeOfInvoice = S(r, "TypeOfInvoice"),
            Amount = DecValue(r, "TotalAmt"),
            Currency = First(S(r, "Currency"), "INR"),
            CurrencySymbol = First(S(r, "CurrencyValue"), "Rs."),
            Cancelled = Yes(S(r, "IsCancel")),
        }, ps.ToArray());
    }

    private static (StringBuilder Filters, List<SqlParameter> Params) Filters(
        string companyColumn, string dateColumn, string? company, DateTime? from, DateTime? to, int top)
    {
        var sb = new StringBuilder();
        var ps = new List<SqlParameter> { P("@top", top) };
        if (company != null) { sb.Append($" AND {companyColumn}=@c"); ps.Add(P("@c", company)); }
        if (from != null) { sb.Append($" AND {dateColumn}>=@from"); ps.Add(P("@from", from.Value.Date)); }
        if (to != null) { sb.Append($" AND {dateColumn}<@to"); ps.Add(P("@to", to.Value.Date.AddDays(1))); }
        return (sb, ps);
    }

    private static SalesInvoiceTotals Totals(List<SalesInvoiceLine> lines) => new()
    {
        TotalQty = lines.Sum(l => l.Qty),
        NetWt = lines.Sum(l => l.NetWt),
        GrossWt = lines.Sum(l => l.GrossWt),
        Taxable = Math.Round(lines.Sum(l => l.Amount), 2),
        Cgst = Math.Round(lines.Sum(l => l.CgstAmt), 2),
        Sgst = Math.Round(lines.Sum(l => l.SgstAmt), 2),
        Igst = Math.Round(lines.Sum(l => l.IgstAmt), 2),
    };

    private static SalesInvoiceCompany? ResolveCompany(List<SalesInvoiceCompany> companies, string? idOrName)
    {
        var value = (idOrName ?? "").Trim();
        if (value.Length == 0) return null;
        if (int.TryParse(value, out var id))
            return companies.FirstOrDefault(c => c.Id == id);
        return companies.FirstOrDefault(c => c.Name.Equals(value, StringComparison.OrdinalIgnoreCase));
    }

    private static string NormalizeType(string? type, bool allowAll)
    {
        var t = (type ?? "").Trim().ToLowerInvariant();
        if (t.Length == 0 && allowAll) return "all";
        if (t is "domestic" or "export") return t;
        if (t == "all" && allowAll) return t;
        throw new ArgumentException(allowAll ? "Type must be all, domestic or export." : "Type must be domestic or export.");
    }

    private static string FileName(string type, SalesInvoiceDetail detail)
    {
        var raw = $"{type}-invoice-{detail.DisplayNo}";
        if (!detail.DisplayNo.Contains(detail.Suffix, StringComparison.OrdinalIgnoreCase) && detail.Suffix.Length > 0)
            raw += "-" + detail.Suffix;
        var safe = new string(raw.Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' or '.' ? ch : '-').ToArray());
        while (safe.Contains("--")) safe = safe.Replace("--", "-");
        return safe.Trim('-') + ".pdf";
    }

    private static List<SalesInvoiceField> Fields(params (string Label, string Value)[] pairs) =>
        pairs
            .Select(p => new SalesInvoiceField { Label = p.Label, Value = (p.Value ?? "").Trim() })
            .Where(f => f.Value.Length > 0 && f.Value != ".")
            .ToList();

    private static async Task<List<T>> Rows<T>(SqlConnection con, string sql, CancellationToken ct, Func<SqlDataReader, T> map, params SqlParameter[] ps)
    {
        await using var cmd = new SqlCommand(sql, con);
        if (ps.Length > 0) cmd.Parameters.AddRange(ps);
        var list = new List<T>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) list.Add(map(reader));
        return list;
    }

    private static async Task<List<Dictionary<string, string>>> DictRows(SqlConnection con, string sql, CancellationToken ct, params SqlParameter[] ps)
    {
        await using var cmd = new SqlCommand(sql, con);
        if (ps.Length > 0) cmd.Parameters.AddRange(ps);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var rows = new List<Dictionary<string, string>>();
        while (await reader.ReadAsync(ct))
        {
            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < reader.FieldCount; i++)
            {
                if (reader.IsDBNull(i)) { row[reader.GetName(i)] = ""; continue; }
                var value = reader.GetValue(i);
                row[reader.GetName(i)] = value is DateTime dt
                    ? dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
            }
            rows.Add(row);
        }
        return rows;
    }

    private static SqlParameter P(string name, object? value) => new(name, value ?? DBNull.Value);

    private static string S(SqlDataReader r, string name)
    {
        var i = r.GetOrdinal(name);
        return r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture) ?? "";
    }

    private static decimal DecValue(SqlDataReader r, string name)
    {
        var i = r.GetOrdinal(name);
        return r.IsDBNull(i) ? 0 : Math.Round(Convert.ToDecimal(r.GetValue(i)), 2);
    }

    private static string IsoDate(SqlDataReader r, string name)
    {
        var i = r.GetOrdinal(name);
        return !r.IsDBNull(i) && r.GetValue(i) is DateTime dt ? dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
    }

    private static string IsoDate(string raw) =>
        DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) || DateTime.TryParse(raw, out dt)
            ? dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : raw ?? "";

    private static string DisplayDate(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        if (!DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) && !DateTime.TryParse(raw, out dt))
            return raw;
        return dt.Year <= 1900 ? "" : dt.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
    }

    private static DateTime? ParseDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        return DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) ? dt.Date : null;
    }

    private static decimal Num(string? raw) =>
        decimal.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var n) ? n : 0;

    private static bool Yes(string? raw) => string.Equals(raw?.Trim(), "yes", StringComparison.OrdinalIgnoreCase);

    private static string Get(Dictionary<string, string> row, string key) =>
        row.TryGetValue(key, out var value) ? value.Trim() : "";

    private static string V(Dictionary<string, string?> row, string key)
    {
        foreach (var pair in row)
            if (pair.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                return pair.Value?.Trim() ?? "";
        return "";
    }

    private static string First(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? "";

    private static string Join(params string?[] parts) =>
        string.Join(", ", parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));

    private static string JoinLines(params string?[] parts) =>
        string.Join("\n", parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));

    private static string EscapeLike(string value) =>
        value.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");
}
