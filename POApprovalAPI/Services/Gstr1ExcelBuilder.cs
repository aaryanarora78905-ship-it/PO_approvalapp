using System.Globalization;
using ClosedXML.Excel;

namespace POApprovalAPI.Services;

/// <summary>
/// GSTR-1 workbook in the GST offline tool Excel template layout: rows 1–3 hold the section summary,
/// row 4 the template headers and data starts on row 5. Columns the template does not have (tax amounts,
/// company, ERP references) are appended to the right under grey headers so a copy of the template
/// columns pastes straight into the offline tool.
/// </summary>
internal static class Gstr1ExcelBuilder
{
    private static readonly XLColor TitleFill = XLColor.FromHtml("#1F6FB2");
    private static readonly XLColor HeaderFill = XLColor.FromHtml("#F8CBAD");
    private static readonly XLColor BlueWorkingFill = XLColor.FromHtml("#00B0F0");
    private static readonly XLColor ExtraFill = XLColor.FromHtml("#D9D9D9");
    private static readonly XLColor SummaryFill = XLColor.FromHtml("#DDEBF7");

    public static byte[] Build(Gstr1ReportDto r, EInvoiceCompareDto? einvoices = null)
    {
        using var wb = new XLWorkbook();

        // Main sheets in the exact order of the GSTR-1 working file.
        SummarySheet(wb, r);
        BuildB2bWorkingSheet(wb, r.B2b, einvoices);
        BuildCdnrWorkingSheet(wb, r.Cdnr, einvoices);
        BuildExpWorkingSheet(wb, r.Exp, einvoices);
        BuildHsnWorkingSheet(wb, r.HsnLines ?? []);
        BuildHsnPivotSheet(wb, "HSN B2B Pivot", r.HsnB2b);
        BuildHsnPivotSheet(wb, "HSN B2C Pivot", r.HsnB2c);
        SalesRegisterSheet(wb, r.SalesRegister ?? [], "sales register",
            "Sales Register — invoice lines (Gross Amount, TCS and Other Charges on the first line of each invoice)");
        SalesRegisterSheet(wb, r.BranchTransfers ?? [], "Branch Transfer",
            "Branch transfers within the same GSTIN — not reported in GSTR-1, not included in the other sales sheets");
        LedgerReconSheet(wb, r);
        TrialBalanceSheet(wb, r);

        BuildDocSheet(wb, r);

        // Additional GSTR-1 portal sheets & diagnostics
        var b2clInvoices = r.B2cl.GroupBy(x => (x.Company, x.ErpInvoiceNo)).ToList();
        Sheet(wb, "b2cl", "Summary For B2CL (5)",
            [
                ("No. of Invoices", b2clInvoices.Count),
                ("Total Invoice Value", b2clInvoices.Sum(g => g.First().InvoiceValue)),
                ("Total Taxable Value", r.B2cl.Sum(x => x.Taxable)),
                ("Total Cess", 0m),
            ],
            ["Invoice Number", "Invoice date", "Invoice Value", "Place Of Supply", "Applicable % of Tax Rate", "Rate",
             "Taxable Value", "Cess Amount", "E-Commerce GSTIN"],
            ["Integrated Tax", "Receiver Name", "Company", "ERP Invoice No", "ERP Voucher Type", "Approved"],
            r.B2cl.Select(x => new object?[]
            {
                x.InvoiceNo, Date(x.InvoiceDate), x.InvoiceValue, x.PlaceOfSupply, null, x.Rate, x.Taxable, x.Cess, null,
                x.Igst, x.ReceiverName, x.Company, x.ErpInvoiceNo, x.VoucherType, YesNo(x.Approved),
            }));

        Sheet(wb, "b2cs", "Summary For B2CS (7)",
            [
                ("Total Taxable Value", r.B2cs.Sum(x => x.Taxable)),
                ("Total Cess", 0m),
            ],
            ["Type", "Place Of Supply", "Applicable % of Tax Rate", "Rate", "Taxable Value", "Cess Amount", "E-Commerce GSTIN"],
            ["Integrated Tax", "Central Tax", "State/UT Tax", "Documents"],
            r.B2cs.Select(x => new object?[]
            {
                x.Type, x.PlaceOfSupply, null, x.Rate, x.Taxable, x.Cess, null, x.Igst, x.Cgst, x.Sgst, x.Documents,
            }));

        var cdnurNotes = r.Cdnur.GroupBy(x => (x.Company, x.ErpNoteNo)).ToList();
        Sheet(wb, "cdnur", "Summary For CDNUR (9B)",
            [
                ("No. of Notes", cdnurNotes.Count),
                ("Total Note Value", cdnurNotes.Sum(g => g.First().NoteValue)),
                ("Total Taxable Value", r.Cdnur.Sum(x => x.Taxable)),
                ("Total Cess", 0m),
            ],
            ["UR Type", "Note Number", "Note Date", "Note Type", "Place Of Supply", "Note Value", "Applicable % of Tax Rate",
             "Rate", "Taxable Value", "Cess Amount"],
            ["Integrated Tax", "Receiver Name", "Original Invoice No", "Original Invoice Date", "Company", "ERP Note No", "ERP Note Type", "Approved"],
            r.Cdnur.Select(x => new object?[]
            {
                x.SupplyType, x.NoteNo, Date(x.NoteDate), x.NoteType, x.PlaceOfSupply, x.NoteValue, null, x.Rate, x.Taxable, x.Cess,
                x.Igst, x.ReceiverName, x.OriginalInvoiceNo, Date(x.OriginalInvoiceDate), x.Company, x.ErpNoteNo, x.ErpType, YesNo(x.Approved),
            }));
        var cdnurSheet = wb.Worksheet("cdnur");
        var cdnurMarks = new EInvoiceMarks(cdnurSheet, einvoices, 4, 19);
        for (var i = 0; i < r.Cdnur.Count; i++)
        {
            var x = r.Cdnur[i];
            cdnurMarks.Row(5 + i, EInvoiceService.RowKey(EInvoiceService.Cdnur, x.Company, x.NoteNo, x.ErpNoteNo, x.NoteType), 2);
        }

        if (einvoices is { NotInErp.Count: > 0 })
            Sheet(wb, "einvoice-not-in-erp", $"E-invoices on the GST portal with no ERP document in this month ({einvoices.Gstin}, all units)",
                [("Documents", einvoices.NotInErp.Count), ("Total Taxable Value", einvoices.NotInErp.Sum(x => x.Taxable))],
                ["Section", "GSTIN", "Name", "Document No", "Document Date", "Taxable Value", "Total GST", "E-invoice Status"],
                [],
                einvoices.NotInErp.Select(x => new object?[]
                {
                    x.Section.ToUpperInvariant(), x.Gstin, x.Name, x.Number, x.Date, x.Taxable, x.Tax, x.Status,
                }));

        Sheet(wb, "exemp", "Summary For Nil rated, exempted and non GST outward supplies (8)",
            [
                ("Total Nil Rated Supplies", r.Nil.Sum(x => x.NilRated)),
                ("Total Exempted Supplies", r.Nil.Sum(x => x.Exempted)),
                ("Total Non-GST Supplies", r.Nil.Sum(x => x.NonGst)),
            ],
            ["Description", "Nil Rated Supplies", "Exempted(other than nil rated/non GST supply)", "Non-GST Supplies"],
            [],
            r.Nil.Select(x => new object?[] { x.Description, x.NilRated, x.Exempted, x.NonGst }));

        if (r.Icegate is { NotInErp.Count: > 0 } ice)
            Sheet(wb, "icegate-not-in-erp", "ICEGATE shipping bills with no ERP export invoice in this period",
                [("Shipping bills", ice.NotInErp.Count), ("Total FOB", ice.NotInErp.Sum(x => x.Fob ?? 0))],
                ["Company", "ICEGATE Company", "Port Code", "Shipping Bill No", "Shipping Bill Date", "Invoice No", "Invoice Date",
                 "FOB Value", "IGST Paid", "EGM No", "EGM Date"],
                [],
                ice.NotInErp.Select(x => new object?[]
                {
                    x.Company, x.CompanyLabel, x.PortCode, x.ShippingBillNo, x.ShippingBillDate, x.InvoiceNo, x.InvoiceDate,
                    x.Fob, x.IgstPaid, x.EgmNo, x.EgmDate,
                }));

        ExceptionsSheet(wb, r);

        using var stream = new MemoryStream();
        wb.SaveAs(stream);
        return stream.ToArray();
    }

    private static readonly XLColor ManualNoteFill = XLColor.FromHtml("#FFF2CC");

    /// <summary>Line-level HSN working (B..AF), credit / debit notes at the bottom in light yellow.</summary>
    private static void BuildHsnWorkingSheet(XLWorkbook wb, IReadOnlyList<Gstr1HsnLineDto> rows)
    {
        var ws = wb.Worksheets.Add("HSN Summary");
        var lastRow = Math.Max(5, 4 + rows.Count);

        string[] headers =
        [
            "HSN", "InvNo", "InvDate", "salesLedger", "Commodity", "Description", "RowNum", "per", "Qty", "BillAMount",
            "TaxableValue", "Gst Head", "TB Head", "Rate 1", "Invoice Value", "Taxable Value", "Total GST", "Other Charges",
            "TCS", "CGSTAmount", "SGSTAmount", "IGSTAmount", "CompanyName", "CESS", "freight", "TotalGSTRate", "TCS",
            "CustomDuty", "TDS", "Insurance", "OtherDtl",
        ];
        HashSet<int> blueCols = [7, 13, 14, 15, 16, 17, 18, 19, 20];
        for (var i = 0; i < headers.Length; i++)
        {
            var col = i + 2;
            var h = ws.Cell(4, col);
            h.Value = headers[i];
            h.Style.Font.Bold = true;
            if (blueCols.Contains(col))
                h.Style.Fill.BackgroundColor = BlueWorkingFill;
            h.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            h.Style.Alignment.WrapText = true;
        }

        int[] subtotalCols = [10, 11, 12, 16, 17, 18, 19, 20, 21, 22, 23];
        foreach (var col in subtotalCols)
        {
            var letter = XLHelper.GetColumnLetterFromNumber(col);
            var cell = ws.Cell(3, col);
            if (rows.Count > 0)
                cell.FormulaA1 = $"=SUBTOTAL(9,{letter}5:{letter}{lastRow})";
            else
                cell.Value = 0m;
            cell.Style.Font.Bold = true;
            cell.Style.NumberFormat.Format = "#,##0.00";
            cell.Style.Fill.BackgroundColor = SummaryFill;
        }

        for (var idx = 0; idx < rows.Count; idx++)
        {
            var x = rows[idx];
            var r = 5 + idx;
            ws.Cell(r, 2).Value = x.Hsn;
            ws.Cell(r, 3).Value = x.InvoiceNo;
            SetValue(ws.Cell(r, 4), Date(x.InvoiceDate));
            ws.Cell(r, 5).Value = x.SalesLedger;
            ws.Cell(r, 6).Value = x.Commodity;
            ws.Cell(r, 7).Value = x.Description;
            SetValue(ws.Cell(r, 8), x.RowNum);
            ws.Cell(r, 9).Value = x.Uqc;
            SetValue(ws.Cell(r, 10), x.Quantity);
            SetValue(ws.Cell(r, 11), x.BillAmount);
            SetValue(ws.Cell(r, 12), x.Taxable);
            ws.Cell(r, 13).Value = x.GstHead;
            ws.Cell(r, 14).FormulaA1 = $"=E{r}";
            ws.Cell(r, 15).FormulaA1 = $"=IFERROR(R{r}/Q{r}*100,0)";
            ws.Cell(r, 16).FormulaA1 = $"=SUM(Q{r}:T{r})";
            ws.Cell(r, 17).FormulaA1 = $"=L{r}";
            ws.Cell(r, 18).FormulaA1 = $"=SUM(U{r}:W{r})";
            ws.Cell(r, 19).FormulaA1 = $"=Z{r}+AF{r}";
            ws.Cell(r, 20).FormulaA1 = $"=AB{r}";
            SetValue(ws.Cell(r, 21), x.Cgst);
            SetValue(ws.Cell(r, 22), x.Sgst);
            SetValue(ws.Cell(r, 23), x.Igst);
            ws.Cell(r, 24).Value = x.Company;
            SetValue(ws.Cell(r, 25), 0m);
            var ch = x.Charges ?? Gstr1ErpChargesDto.Empty;
            SetValue(ws.Cell(r, 26), x.OtherCharges - ch.OtherDtl);
            SetValue(ws.Cell(r, 27), x.Rate);
            SetValue(ws.Cell(r, 28), x.Tcs);
            SetValue(ws.Cell(r, 29), ch.CustomDuty);
            SetValue(ws.Cell(r, 30), ch.Tds);
            SetValue(ws.Cell(r, 31), ch.Insurance);
            SetValue(ws.Cell(r, 32), ch.OtherDtl);
            foreach (var col in new[] { 15, 16, 17, 18, 19, 20 })
                ws.Cell(r, col).Style.NumberFormat.Format = "#,##0.00";
            if (x.Editable)
                ws.Range(r, 2, r, 32).Style.Fill.BackgroundColor = ManualNoteFill;
        }

        ws.SheetView.FreezeRows(4);
        ws.Columns(2, 32).AdjustToContents(8, 36);
    }

    /// <summary>Pivot-style HSN sheet (HSN, Description, per, rate) with a Grand Total row, as in the working.</summary>
    private static void BuildHsnPivotSheet(XLWorkbook wb, string name, IReadOnlyList<Gstr1HsnRowDto> rows)
    {
        var ws = wb.Worksheets.Add(name);
        string[] headers =
        [
            "HSN", "Description", "per", "TotalGSTRate", "Sum of Qty", "Sum of Invoice Value", "Sum of Taxable Value",
            "Sum of IGSTAmount", "Sum of CGSTAmount", "Sum of SGSTAmount",
        ];
        for (var i = 0; i < headers.Length; i++)
        {
            var h = ws.Cell(4, i + 1);
            h.Value = headers[i];
            h.Style.Font.Bold = true;
            h.Style.Fill.BackgroundColor = HeaderFill;
            h.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        }

        var r = 5;
        foreach (var x in rows)
        {
            ws.Cell(r, 1).Value = x.Hsn;
            ws.Cell(r, 2).Value = x.Description;
            ws.Cell(r, 3).Value = x.Uqc;
            SetValue(ws.Cell(r, 4), x.Rate);
            SetValue(ws.Cell(r, 5), x.Quantity);
            SetValue(ws.Cell(r, 6), x.TotalValue);
            SetValue(ws.Cell(r, 7), x.Taxable);
            SetValue(ws.Cell(r, 8), x.Igst);
            SetValue(ws.Cell(r, 9), x.Cgst);
            SetValue(ws.Cell(r, 10), x.Sgst);
            r++;
        }

        ws.Cell(r, 1).Value = "Grand Total";
        SetValue(ws.Cell(r, 5), rows.Sum(x => x.Quantity));
        SetValue(ws.Cell(r, 6), rows.Sum(x => x.TotalValue));
        SetValue(ws.Cell(r, 7), rows.Sum(x => x.Taxable));
        SetValue(ws.Cell(r, 8), rows.Sum(x => x.Igst));
        SetValue(ws.Cell(r, 9), rows.Sum(x => x.Cgst));
        SetValue(ws.Cell(r, 10), rows.Sum(x => x.Sgst));
        ws.Range(r, 1, r, 10).Style.Font.SetBold().Fill.SetBackgroundColor(SummaryFill)
            .Border.SetTopBorder(XLBorderStyleValues.Thin);

        ws.SheetView.FreezeRows(4);
        ws.Columns(1, 10).AdjustToContents(8, 36);
    }

    private static void Sheet(XLWorkbook wb, string name, string title, (string Label, object Value)[] summary,
        string[] headers, string[] extraHeaders, IEnumerable<object?[]> rows, string[]? leadingHeaders = null)
    {
        var leading = leadingHeaders ?? [];
        var ws = wb.Worksheets.Add(name);
        var width = Math.Max(leading.Length + headers.Length + extraHeaders.Length, summary.Length);

        ws.Cell(1, 1).Value = title;
        ws.Range(1, 1, 1, Math.Max(width, 1)).Style.Fill.SetBackgroundColor(TitleFill)
            .Font.SetFontColor(XLColor.White).Font.SetBold();
        for (var i = 0; i < summary.Length; i++)
        {
            ws.Cell(2, i + 1).Value = summary[i].Label;
            SetValue(ws.Cell(3, i + 1), summary[i].Value);
        }
        ws.Range(2, 1, 3, Math.Max(summary.Length, 1)).Style.Fill.SetBackgroundColor(SummaryFill);
        ws.Range(2, 1, 2, Math.Max(summary.Length, 1)).Style.Font.SetBold();

        if (leading.Length > 0)
        {
            for (var i = 0; i < leading.Length; i++)
                ws.Cell(4, i + 1).Value = leading[i];
            ws.Range(4, 1, 4, leading.Length).Style.Fill.SetBackgroundColor(ExtraFill).Font.SetBold().Font.SetItalic();
        }
        var offset = leading.Length;
        for (var i = 0; i < headers.Length; i++)
            ws.Cell(4, offset + i + 1).Value = headers[i];
        ws.Range(4, offset + 1, 4, offset + headers.Length).Style.Fill.SetBackgroundColor(HeaderFill).Font.SetBold();
        if (extraHeaders.Length > 0)
        {
            for (var i = 0; i < extraHeaders.Length; i++)
                ws.Cell(4, offset + headers.Length + i + 1).Value = extraHeaders[i];
            ws.Range(4, offset + headers.Length + 1, 4, offset + headers.Length + extraHeaders.Length).Style
                .Fill.SetBackgroundColor(ExtraFill).Font.SetBold().Font.SetItalic();
        }

        var r = 5;
        foreach (var row in rows)
        {
            for (var c = 0; c < row.Length; c++)
                SetValue(ws.Cell(r, c + 1), row[c]);
            r++;
        }

        ws.SheetView.FreezeRows(4);
        if (r > 5)
            ws.Range(4, 1, r - 1, leading.Length + headers.Length + extraHeaders.Length).SetAutoFilter();
        ws.Columns(1, Math.Max(width, 1)).AdjustToContents(4, Math.Min(r, 400));
        foreach (var col in ws.ColumnsUsed())
            if (col.Width > 48) col.Width = 48;
    }

    private static void SummarySheet(XLWorkbook wb, Gstr1ReportDto r)
    {
        var ws = wb.Worksheets.Add("Summary");
        ws.Cell(1, 1).Value = $"GSTR-1 — {r.ScopeLabel}";
        ws.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(14);
        ws.Cell(2, 1).Value = $"Period {r.From:dd-MMM-yyyy} to {r.To:dd-MMM-yyyy}"
                              + (r.Gstins.Count > 0 ? $" · GSTIN {string.Join(", ", r.Gstins)}" : "")
                              + $" · Unapproved vouchers {(r.IncludeUnapproved ? "included" : "excluded")}";
        ws.Cell(3, 1).Value = $"Generated {r.GeneratedAtUtc.ToLocalTime():dd-MMM-yyyy HH:mm}";

        string[] head = ["Section", "Documents", "Invoice / Note Value", "Taxable Value", "Integrated Tax", "Central Tax", "State/UT Tax", "Cess"];
        var row = 5;
        for (var i = 0; i < head.Length; i++) ws.Cell(row, i + 1).Value = head[i];
        ws.Range(row, 1, row, head.Length).Style.Fill.SetBackgroundColor(HeaderFill).Font.SetBold();
        row++;
        foreach (var s in r.Summary)
        {
            ws.Cell(row, 1).Value = s.Label;
            SetValue(ws.Cell(row, 2), s.Documents);
            SetValue(ws.Cell(row, 3), s.InvoiceValue);
            SetValue(ws.Cell(row, 4), s.Taxable);
            SetValue(ws.Cell(row, 5), s.Igst);
            SetValue(ws.Cell(row, 6), s.Cgst);
            SetValue(ws.Cell(row, 7), s.Sgst);
            SetValue(ws.Cell(row, 8), s.Cess);
            if (s.Section == "NET") ws.Range(row, 1, row, head.Length).Style.Font.SetBold().Fill.SetBackgroundColor(SummaryFill);
            row++;
        }

        row += 2;
        ws.Cell(row, 1).Value = "Reconciliation with ERP sales lines (invoices)";
        ws.Cell(row, 1).Style.Font.SetBold();
        row++;
        string[] rhead = ["", "Taxable Value", "Integrated Tax", "Central Tax", "State/UT Tax"];
        for (var i = 0; i < rhead.Length; i++) ws.Cell(row, i + 1).Value = rhead[i];
        ws.Range(row, 1, row, rhead.Length).Style.Fill.SetBackgroundColor(HeaderFill).Font.SetBold();
        row++;
        foreach (var x in r.Reconciliation)
        {
            ws.Cell(row, 1).Value = x.Label;
            SetValue(ws.Cell(row, 2), x.Taxable);
            SetValue(ws.Cell(row, 3), x.Igst);
            SetValue(ws.Cell(row, 4), x.Cgst);
            SetValue(ws.Cell(row, 5), x.Sgst);
            if (x.Label is "Expected in return" or "Difference") ws.Range(row, 1, row, rhead.Length).Style.Font.SetBold();
            row++;
        }

        ws.Column(1).Width = 62;
        ws.Columns(2, 8).Width = 18;
    }

    private static void ExceptionsSheet(XLWorkbook wb, Gstr1ReportDto r)
    {
        var ws = wb.Worksheets.Add("Exceptions");
        string[] head = ["Severity", "Check", "Company", "Document No", "Date", "Party", "Detail", "Amount"];
        ws.Cell(1, 1).Value = $"Exceptions — {r.Exceptions.Count}";
        ws.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(13);
        for (var i = 0; i < head.Length; i++) ws.Cell(3, i + 1).Value = head[i];
        ws.Range(3, 1, 3, head.Length).Style.Fill.SetBackgroundColor(HeaderFill).Font.SetBold();
        var row = 4;
        foreach (var e in r.Exceptions)
        {
            ws.Cell(row, 1).Value = e.Severity;
            ws.Cell(row, 2).Value = e.Title;
            ws.Cell(row, 3).Value = e.Company;
            ws.Cell(row, 4).Value = e.DocumentNo;
            ws.Cell(row, 5).Value = Date(e.DocumentDate) ?? "";
            ws.Cell(row, 6).Value = e.Party;
            ws.Cell(row, 7).Value = e.Detail;
            SetValue(ws.Cell(row, 8), e.Amount);
            if (e.Severity == "error") ws.Cell(row, 1).Style.Font.SetFontColor(XLColor.FromHtml("#B91C1C")).Font.SetBold();
            else if (e.Severity == "warning") ws.Cell(row, 1).Style.Font.SetFontColor(XLColor.FromHtml("#B45309"));
            row++;
        }
        ws.SheetView.FreezeRows(3);
        if (row > 4) ws.Range(3, 1, row - 1, head.Length).SetAutoFilter();
        ws.Column(1).Width = 10;
        ws.Column(2).Width = 34;
        ws.Column(3).Width = 34;
        ws.Column(4).Width = 20;
        ws.Column(5).Width = 13;
        ws.Column(6).Width = 34;
        ws.Column(7).Width = 90;
        ws.Column(8).Width = 15;
        ws.Column(7).Style.Alignment.SetWrapText();
    }

    private const string IndianNumber = "#,##,##0.00";
    private static readonly XLColor DiffFill = XLColor.FromHtml("#FFF2A8");

    private static void TotalRow(IXLWorksheet ws, int row, int lastCol, string label, params (int Col, decimal Value)[] values)
    {
        ws.Cell(row, 1).Value = label;
        foreach (var (col, value) in values) SetValue(ws.Cell(row, col), value);
        ws.Range(row, 1, row, lastCol).Style.Font.SetBold().Fill.SetBackgroundColor(SummaryFill)
            .Border.SetTopBorder(XLBorderStyleValues.Thin);
    }

    private static void SalesRegisterSheet(XLWorkbook wb, IReadOnlyList<Gstr1SalesRegisterRowDto> rows, string name, string title)
    {
        var invoices = rows.Select(x => (x.Company, x.ErpInvoiceNo, x.InvoiceDate)).Distinct().Count();
        Sheet(wb, name, title,
            [
                ("No. of Invoices", invoices),
                ("Sum of GrossAmount", rows.Sum(x => x.GrossAmount)),
                ("Sum of Value", rows.Sum(x => x.Value)),
                ("IGST", rows.Sum(x => x.Igst)),
                ("CGST", rows.Sum(x => x.Cgst)),
                ("SGST", rows.Sum(x => x.Sgst)),
                ("TCS", rows.Sum(x => x.Tcs)),
                ("Other Charges", rows.Sum(x => x.OtherCharges)),
            ],
            ["Sales Ledger", "Voucher Type", "Invoice No", "Date", "Party", "GSTIN", "POS", "HSN", "Commodity", "Qty", "UQC", "Rate",
             "Value", "IGST", "CGST", "SGST", "TCS", "Other Charges", "GrossAmount"],
            ["GSTR-1 Status", "Company", "ERP Invoice No"],
            rows.Select(x => new object?[]
            {
                x.SalesLedger, x.VoucherType, x.InvoiceNo, x.InvoiceDate, x.Party, x.Gstin, x.PlaceOfSupply, x.Hsn, x.Commodity,
                x.Quantity, x.Uqc, x.Rate, x.Value, x.Igst, x.Cgst, x.Sgst, x.Tcs, x.OtherCharges, x.GrossAmount,
                x.Gstr1Status, x.Company, x.ErpInvoiceNo,
            }));
        if (rows.Count == 0) return;
        var ws = wb.Worksheet(name);
        TotalRow(ws, 5 + rows.Count, 22, "Total",
            (13, rows.Sum(x => x.Value)), (14, rows.Sum(x => x.Igst)), (15, rows.Sum(x => x.Cgst)), (16, rows.Sum(x => x.Sgst)),
            (17, rows.Sum(x => x.Tcs)), (18, rows.Sum(x => x.OtherCharges)), (19, rows.Sum(x => x.GrossAmount)));
        ws.Range(5, 13, 5 + rows.Count, 19).Style.NumberFormat.Format = IndianNumber;
    }

    private static readonly XLColor GroupFill = XLColor.FromHtml("#EEF3FA");

    /// <summary>Full trial balance grouped by primary head › group, with group subtotals and grand totals.</summary>
    /// <summary>
    /// DOC as in the working file: current month (A–E) beside the previous month (H–L), one block per company,
    /// then every serial of the month with the running-number check (TRUE/FALSE) and the cancelled numbers marked.
    /// </summary>
    private static void BuildDocSheet(XLWorkbook wb, Gstr1ReportDto r)
    {
        var ws = wb.Worksheets.Add("DOC");
        var headerBlue = XLColor.FromHtml("#0070C0");
        var peach = XLColor.FromHtml("#F8CBAD");
        var prevFrom = r.PrevDocsFrom ?? new DateTime(r.From.Year, r.From.Month, 1).AddMonths(-1);
        var prev = r.PrevDocs ?? [];

        void Block(int top, int col, DateTime month, string company, IReadOnlyList<GstDocumentSeriesDto> rows)
        {
            var first = top + 4;
            var last = first + Math.Max(rows.Count, 1) - 1;
            var c = (int offset) => ws.Cell(top, col + offset);
            c(0).Value = month;
            c(0).Style.NumberFormat.Format = "mmm-yy";
            c(0).Style.Font.SetBold().Font.SetUnderline();
            c(1).Value = company;
            c(1).Style.Font.SetBold();
            ws.Cell(top, col + 4).FormulaA1 = $"={Col(col + 3)}{top + 2}-{Col(col + 4)}{top + 2}";
            ws.Cell(top, col + 4).Style.Font.SetBold();

            ws.Range(top + 1, col, top + 1, col + 4).Style.Fill.SetBackgroundColor(headerBlue);
            ws.Cell(top + 1, col + 3).Value = "Total Number";
            ws.Cell(top + 1, col + 4).Value = "Total Cancelled";
            ws.Range(top + 1, col + 3, top + 1, col + 4).Style.Font.SetBold().Font.SetFontColor(XLColor.White);
            ws.Cell(top + 2, col + 3).FormulaA1 = $"=SUM({Col(col + 3)}{first}:{Col(col + 3)}{last})";
            ws.Cell(top + 2, col + 4).FormulaA1 = $"=SUM({Col(col + 4)}{first}:{Col(col + 4)}{last})";

            string[] head = ["Nature of Document", "Sr. No. From", "Sr. No. To", "Total Number", "Cancelled"];
            for (var i = 0; i < head.Length; i++) ws.Cell(top + 3, col + i).Value = head[i];
            ws.Range(top + 3, col, top + 3, col + 4).Style.Font.SetBold().Fill.SetBackgroundColor(peach);

            var row = first;
            foreach (var x in rows)
            {
                ws.Cell(row, col).Value = x.Nature;
                ws.Cell(row, col + 1).Value = x.FromNo;
                ws.Cell(row, col + 2).Value = x.ToNo;
                ws.Cell(row, col + 3).Value = x.TotalNumber;
                ws.Cell(row, col + 4).Value = x.Cancelled;
                if (x.Cancelled > 0) ws.Cell(row, col + 4).Style.Font.SetFontColor(XLColor.Red).Font.SetBold();
                row++;
            }
            if (rows.Count == 0) ws.Cell(first, col).Value = "No documents";
            ws.Range(top + 1, col, last, col + 4).Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin);
            ws.Range(top + 3, col, last, col + 4).Style.Border.SetInsideBorder(XLBorderStyleValues.Thin);
        }

        var top = 1;
        if (r.Docs.Count > 0 || prev.Count > 0)
        {
            Block(top, 1, new DateTime(r.From.Year, r.From.Month, 1), r.ScopeLabel, r.Docs);
            Block(top, 8, prevFrom, r.ScopeLabel, prev);
            top += 4 + Math.Max(Math.Max(r.Docs.Count, prev.Count), 1) + 2;
        }
        else
        {
            ws.Cell(1, 1).Value = "No documents in this period";
            top = 3;
        }

        // Running-number check as in the working file: InvNo split on "/" into B..E, F = expected serial
        // (first serial, then previous + 1), G = serial = expected, H = Cancel.
        var listTop = top + 4;
        string[] listHead = ["InvNo", "InvNo", "X", "XX", "XXX", "XXXX", "TRUE/FALSE", "Cancel Invoice"];
        for (var i = 0; i < listHead.Length; i++) ws.Cell(listTop, i + 1).Value = listHead[i];
        ws.Range(listTop, 1, listTop, listHead.Length).Style.Font.SetBold().Fill.SetBackgroundColor(peach)
            .Border.SetBottomBorder(XLBorderStyleValues.Thin);

        var lr = listTop + 1;
        var skipped = new List<string>();
        foreach (var s in r.Docs.Where(x => x.Nature != GstDocumentSummaryService.NatureRcmSelfInvoice)
                     .OrderBy(x => x.Company, StringComparer.OrdinalIgnoreCase)
                     .ThenBy(x => x.FromNo, StringComparer.OrdinalIgnoreCase))
        {
            if (s.Numbers is not { Count: > 0 } numbers)
            {
                skipped.Add($"{s.Series} ({s.Company})");
                continue;
            }
            var seriesStart = lr;
            foreach (var n in numbers)
            {
                ws.Cell(lr, 1).Value = n.DocNo;
                var parts = n.DocNo.Split('/');
                var serialCol = 0;
                for (var i = 0; i < Math.Min(parts.Length, 4); i++)
                {
                    var cell = ws.Cell(lr, 2 + i);
                    if (long.TryParse(parts[i], out var v) && v == n.Serial && serialCol == 0)
                    {
                        cell.Value = v;
                        serialCol = 2 + i;
                    }
                    else cell.Value = parts[i];
                }
                if (serialCol == 0)
                {
                    serialCol = 5;
                    ws.Cell(lr, 5).Value = n.Serial;
                }
                var serialRef = $"{Col(serialCol)}{lr}";
                ws.Cell(lr, 6).FormulaA1 = lr == seriesStart ? $"={serialRef}" : $"=F{lr - 1}+1";
                ws.Cell(lr, 7).FormulaA1 = $"={serialRef}=F{lr}";
                if (n.Cancelled)
                {
                    ws.Cell(lr, 8).Value = "Cancel";
                    ws.Range(lr, 1, lr, 8).Style.Fill.SetBackgroundColor(DiffFill);
                    ws.Cell(lr, 8).Style.Font.SetFontColor(XLColor.Red).Font.SetBold();
                }
                lr++;
            }
        }
        if (lr > listTop + 1)
        {
            var check = ws.Range(listTop + 1, 7, lr - 1, 7);
            check.AddConditionalFormat().WhenEquals("FALSE").Fill.SetBackgroundColor(XLColor.FromHtml("#FFC7CE"))
                .Font.SetFontColor(XLColor.FromHtml("#9C0006"));
            ws.Range(listTop, 1, lr - 1, listHead.Length).SetAutoFilter();
        }
        if (skipped.Count > 0)
            ws.Cell(lr + 1, 1).Value = $"Not listed (no running serial or too many numbers): {string.Join(", ", skipped)}";

        ws.Column(1).Width = 50;
        ws.Columns(2, 3).Width = 22;
        ws.Columns(4, 5).Width = 15;
        ws.Columns(6, 7).Width = 15;
        ws.Column(8).Width = 50;
        ws.Cell(listTop, 8).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Left);
        ws.Columns(9, 10).Width = 22;
        ws.Columns(11, 12).Width = 15;
    }

    private static string Col(int n) => XLHelper.GetColumnLetterFromNumber(n);

    private static void TrialBalanceSheet(XLWorkbook wb, Gstr1ReportDto r)
    {
        var rows = r.TrialBalance ?? [];
        var ws = wb.Worksheets.Add("TR Balance");

        // Top section: Sales / Income ledgers from Trial Balance vs HSN Summary (matching working TR Balance rows 1-29)
        var recon = (r.LedgerRecon ?? [])
            .Where(x => x.TrialBalance != 0 || x.HsnTaxable != 0)
            .OrderBy(x => x.SalesLedger, StringComparer.OrdinalIgnoreCase)
            .ToList();

        ws.Cell(1, 1).Value = $"TR Balance — HSN vs Trial Balance ({r.ScopeLabel}, {r.From:dd-MMM-yyyy} to {r.To:dd-MMM-yyyy})"
            + (r.BranchTransfers is { Count: > 0 } ? " — branch transfers excluded, see Branch Transfer sheet" : "");
        ws.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(12);

        string[] topHead = ["Particular", "Trial Balance (Net Credit)", "HSN Taxable Value", "Diff (TB − HSN)"];
        for (var i = 0; i < topHead.Length; i++)
        {
            ws.Cell(2, i + 1).Value = topHead[i];
            ws.Cell(2, i + 1).Style.Font.SetBold().Fill.SetBackgroundColor(SummaryFill)
                .Border.SetBottomBorder(XLBorderStyleValues.Thin);
        }

        var row = 3;
        foreach (var x in recon)
        {
            ws.Cell(row, 1).Value = x.SalesLedger;
            SetValue(ws.Cell(row, 2), x.TrialBalance);
            SetValue(ws.Cell(row, 3), x.HsnTaxable);
            ws.Cell(row, 4).FormulaA1 = $"=B{row}-C{row}";
            if (Math.Abs(x.TrialBalance - x.HsnTaxable) > 1)
                ws.Range(row, 1, row, 4).Style.Fill.SetBackgroundColor(DiffFill);
            row++;
        }

        var subRow = row;
        ws.Cell(subRow, 1).Value = "Subtotal";
        if (subRow > 3)
        {
            ws.Cell(subRow, 2).FormulaA1 = $"=SUBTOTAL(9,B3:B{subRow - 1})";
            ws.Cell(subRow, 3).FormulaA1 = $"=SUBTOTAL(9,C3:C{subRow - 1})";
            ws.Cell(subRow, 4).FormulaA1 = $"=SUBTOTAL(9,D3:D{subRow - 1})";
        }
        ws.Range(subRow, 1, subRow, 4).Style.Font.SetBold().Fill.SetBackgroundColor(SummaryFill)
            .Border.SetTopBorder(XLBorderStyleValues.Thin);

        var netTbRow = subRow + 2;
        ws.Cell(netTbRow, 1).Value = "NET INCOME AS PER TRIAL BALANCE";
        ws.Cell(netTbRow, 2).FormulaA1 = $"=B{subRow}";
        ws.Cell(netTbRow + 1, 1).Value = "AS PER HSN SUMMARY";
        ws.Cell(netTbRow + 1, 2).FormulaA1 = $"=C{subRow}";
        ws.Cell(netTbRow + 2, 1).Value = "DIFFERENCE (TB − HSN)";
        ws.Cell(netTbRow + 2, 2).FormulaA1 = $"=B{netTbRow}-B{netTbRow + 1}";
        ws.Range(netTbRow, 1, netTbRow + 2, 2).Style.Font.SetBold();
        ws.Range(netTbRow + 2, 1, netTbRow + 2, 2).Style.Fill.SetBackgroundColor(SummaryFill);
        ws.Range(3, 2, netTbRow + 2, 4).Style.NumberFormat.Format = IndianNumber;

        // Full Trial Balance below (matching working TR Balance rows 33+)
        var tbStart = netTbRow + 5;
        var od = rows.Sum(x => x.OpeningDebit);
        var oc = rows.Sum(x => x.OpeningCredit);
        var cd = rows.Sum(x => x.ClosingDebit);
        var cc = rows.Sum(x => x.ClosingCredit);
        ws.Cell(tbStart - 1, 1).Value = $"Full Trial Balance ({rows.Count(x => !x.IsAdjustment)} ledgers · source: ERP vw_LedgerSummary)";
        ws.Cell(tbStart - 1, 1).Style.Font.SetBold();

        string[] head = ["Group", "Sub-group (Under)", "Ledger", "Company", "Opening Dr", "Opening Cr", "Debit", "Credit", "Closing Dr", "Closing Cr"];
        for (var i = 0; i < head.Length; i++) ws.Cell(tbStart, i + 1).Value = head[i];
        ws.Range(tbStart, 1, tbStart, head.Length).Style.Font.SetBold().Fill.SetBackgroundColor(SummaryFill);

        void Amounts(int rIdx, decimal a, decimal b, decimal c, decimal d, decimal e, decimal f)
        {
            var values = new[] { a, b, c, d, e, f };
            for (var i = 0; i < values.Length; i++)
                if (values[i] != 0) SetValue(ws.Cell(rIdx, 5 + i), values[i]);
        }

        row = tbStart + 1;
        foreach (var g in rows.GroupBy(x => (x.Primary, x.Group)))
        {
            ws.Cell(row, 1).Value = $"{g.Key.Primary} › {g.Key.Group}";
            ws.Range(row, 1, row, head.Length).Style.Font.SetBold().Fill.SetBackgroundColor(GroupFill);
            row++;
            foreach (var x in g)
            {
                ws.Cell(row, 1).Value = x.Group;
                ws.Cell(row, 2).Value = x.Under;
                ws.Cell(row, 3).Value = x.Ledger;
                ws.Cell(row, 4).Value = x.Company;
                Amounts(row, x.OpeningDebit, x.OpeningCredit, x.Debit, x.Credit, x.ClosingDebit, x.ClosingCredit);
                if (x.IsAdjustment) ws.Range(row, 1, row, head.Length).Style.Fill.SetBackgroundColor(DiffFill);
                row++;
            }
            ws.Cell(row, 3).Value = $"Total {g.Key.Group}";
            Amounts(row, g.Sum(x => x.OpeningDebit), g.Sum(x => x.OpeningCredit), g.Sum(x => x.Debit), g.Sum(x => x.Credit),
                g.Sum(x => x.ClosingDebit), g.Sum(x => x.ClosingCredit));
            ws.Range(row, 1, row, head.Length).Style.Font.SetBold().Font.SetItalic()
                .Border.SetTopBorder(XLBorderStyleValues.Hair);
            row++;
        }
        TotalRow(ws, row, head.Length, "Grand Total", (5, od), (6, oc), (7, rows.Sum(x => x.Debit)), (8, rows.Sum(x => x.Credit)), (9, cd), (10, cc));
        ws.Range(tbStart + 1, 5, row, 10).Style.NumberFormat.Format = IndianNumber;
        ws.Cell(row + 2, 1).Value = rows.Any(x => x.IsAdjustment)
            ? "Highlighted rows are not ERP ledgers: previous years' P&L carried forward, and any difference in the ERP postings so that Dr = Cr."
            : "Opening, period and closing totals balance (Dr = Cr).";

        ws.SheetView.FreezeRows(2);
        ws.Column(1).Width = 42;
        ws.Column(2).Width = 24;
        ws.Column(3).Width = 24;
        ws.Column(4).Width = 24;
        for (var c = 5; c <= 10; c++) ws.Column(c).Width = 18;
    }

    /// <summary>
    /// Two pivots side by side like the tax team's sheet — "Sales Reg." (A–C) and "HSN" (F–H) by sales ledger —
    /// then a differences table with the trial balance and the causes.
    /// </summary>
    private static void LedgerReconSheet(XLWorkbook wb, Gstr1ReportDto r)
    {
        var all = r.LedgerRecon ?? [];
        var rows = all.Where(x => x.RegisterGross != 0 || x.RegisterValue != 0 || x.HsnInvoiceValue != 0 || x.HsnTaxable != 0).ToList();
        var ws = wb.Worksheets.Add("Sales Reg VS Hsn Summary");

        ws.Cell(2, 2).Value = "Sales Reg.";
        ws.Cell(2, 2).Style.Font.SetBold();
        ws.Cell(2, 7).Value = "HSN Reg.";
        ws.Cell(2, 7).Style.Font.SetBold();

        string[] headers =
        [
            "Row Labels", "Sum of GrossAmount", "Sum of Value",
            "Diff (Gross)", "Diff (Taxable)",
            "Row Labels", "Sum of Invoice Value", "Sum of Taxable Value",
        ];
        for (var i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(3, i + 2);
            cell.Value = headers[i];
            cell.Style.Font.SetBold().Fill.SetBackgroundColor(SummaryFill)
                .Border.SetBottomBorder(XLBorderStyleValues.Thin);
        }

        var row = 4;
        foreach (var x in rows)
        {
            var hasReg = x.RegisterGross != 0 || x.RegisterValue != 0;
            var hasHsn = x.HsnInvoiceValue != 0 || x.HsnTaxable != 0;
            if (hasReg)
            {
                ws.Cell(row, 2).Value = x.SalesLedger;
                SetValue(ws.Cell(row, 3), x.RegisterGross);
                SetValue(ws.Cell(row, 4), x.RegisterValue);
            }
            ws.Cell(row, 5).FormulaA1 = $"=C{row}-H{row}";
            ws.Cell(row, 6).FormulaA1 = $"=D{row}-I{row}";
            if (hasHsn)
            {
                ws.Cell(row, 7).Value = x.SalesLedger;
                SetValue(ws.Cell(row, 8), x.HsnInvoiceValue);
                SetValue(ws.Cell(row, 9), x.HsnTaxable);
            }
            if (HasPivotDiff(x))
                ws.Range(row, 2, row, 9).Style.Fill.SetBackgroundColor(DiffFill);
            row++;
        }

        var gtRow = row;
        ws.Cell(gtRow, 2).Value = "Grand Total";
        ws.Cell(gtRow, 7).Value = "Grand Total";
        if (gtRow > 4)
        {
            ws.Cell(gtRow, 3).FormulaA1 = $"=SUM(C4:C{gtRow - 1})";
            ws.Cell(gtRow, 4).FormulaA1 = $"=SUM(D4:D{gtRow - 1})";
            ws.Cell(gtRow, 5).FormulaA1 = $"=SUM(E4:E{gtRow - 1})";
            ws.Cell(gtRow, 6).FormulaA1 = $"=SUM(F4:F{gtRow - 1})";
            ws.Cell(gtRow, 8).FormulaA1 = $"=SUM(H4:H{gtRow - 1})";
            ws.Cell(gtRow, 9).FormulaA1 = $"=SUM(I4:I{gtRow - 1})";
        }
        ws.Range(gtRow, 2, gtRow, 9).Style.Font.SetBold().Fill.SetBackgroundColor(SummaryFill)
            .Border.SetTopBorder(XLBorderStyleValues.Thin);
        ws.Range(4, 3, gtRow, 6).Style.NumberFormat.Format = IndianNumber;
        ws.Range(4, 8, gtRow, 9).Style.NumberFormat.Format = IndianNumber;

        // Reconciliation bridge below Grand Total (same as working sheet rows 33-45)
        var adjStart = gtRow + 2;
        var ar = adjStart;
        var notes = r.Cdnr
            .GroupBy(x => (x.Company, x.ErpNoteNo))
            .Select(g =>
            {
                var first = g.First();
                var sign = first.NoteType == "C" ? -1m : 1m;
                return (No: first.NoteNo, Gross: sign * first.NoteValue, Taxable: sign * g.Sum(x => x.Taxable));
            })
            .Concat(r.Cdnur.GroupBy(x => (x.Company, x.ErpNoteNo)).Select(g =>
            {
                var first = g.First();
                var sign = first.NoteType == "C" ? -1m : 1m;
                return (No: first.NoteNo, Gross: sign * first.NoteValue, Taxable: sign * g.Sum(x => x.Taxable));
            }))
            .ToList();

        if (notes.Count > 0)
        {
            ws.Cell(ar, 1).Value = "Add:";
            ws.Cell(ar, 2).Value = "CDNR / CDNUR";
            ws.Range(ar, 1, ar, 2).Style.Font.SetBold();
            ar++;
            foreach (var n in notes)
            {
                ws.Cell(ar, 2).Value = n.No;
                SetValue(ws.Cell(ar, 3), n.Gross);
                SetValue(ws.Cell(ar, 4), n.Taxable);
                ar++;
            }
        }

        var expIgst = r.Exp.Where(x => string.Equals(x.ExportType, "WPAY", StringComparison.OrdinalIgnoreCase))
            .Sum(x => x.Igst);
        if (expIgst != 0)
        {
            ws.Cell(ar, 1).Value = "Add:";
            ws.Cell(ar, 2).Value = "IGST Refund Receivable Under Rebate";
            ws.Cell(ar, 1).Style.Font.SetBold();
            SetValue(ws.Cell(ar, 3), expIgst);
            ar++;
        }

        if (ar > adjStart)
        {
            ws.Cell(ar, 2).Value = "Total Adjustments / Net Diff";
            ws.Cell(ar, 3).FormulaA1 = $"=SUM(C{adjStart}:C{ar - 1})";
            ws.Cell(ar, 4).FormulaA1 = $"=SUM(D{adjStart}:D{ar - 1})";
            ws.Cell(ar, 5).FormulaA1 = $"=C{ar}+E{gtRow}";
            ws.Cell(ar, 6).FormulaA1 = $"=D{ar}+F{gtRow}";
            ws.Range(ar, 2, ar, 6).Style.Font.SetBold().Fill.SetBackgroundColor(SummaryFill)
                .Border.SetTopBorder(XLBorderStyleValues.Thin);
            ws.Range(adjStart, 3, ar, 6).Style.NumberFormat.Format = IndianNumber;
        }

        ws.Column(1).Width = 8;
        ws.Column(2).Width = 42;
        ws.Column(3).Width = 20;
        ws.Column(4).Width = 20;
        ws.Column(5).Width = 18;
        ws.Column(6).Width = 18;
        ws.Column(7).Width = 42;
        ws.Column(8).Width = 20;
        ws.Column(9).Width = 20;
        ws.SheetView.FreezeRows(3);
    }

    private static bool HasPivotDiff(Gstr1LedgerReconRowDto x) =>
        Math.Abs(x.RegisterGross - x.HsnInvoiceValue) > 1 || Math.Abs(x.RegisterValue - x.HsnTaxable) > 1;

    private static string? Date(DateTime? d) => d?.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture);

    private static string YesNo(bool v) => v ? "Yes" : "No";

    private static void SetValue(IXLCell cell, object? value)
    {
        switch (value)
        {
            case null:
                return;
            case decimal d:
                cell.Value = d;
                cell.Style.NumberFormat.Format = "0.00";
                return;
            case int i:
                cell.Value = i;
                return;
            case long l:
                cell.Value = l;
                return;
            case DateTime dt:
                cell.Value = dt;
                cell.Style.DateFormat.Format = "dd-MMM-yyyy";
                return;
            default:
                cell.Value = value.ToString();
                return;
        }
    }

    /// <summary>
    /// B2B working sheet matching PPL GSTR-1 Working layout:
    /// Rows 2–4: Total Invoices / LESS: Duplicate Invoices (Double Rate) / Unique Invoices.
    /// Row 6: SUBTOTAL(9, ...) across numeric columns.
    /// Row 7: 44 headers (B..AS) with the 12 working columns (S..AD) highlighted in blue (#00B0F0).
    /// Rows 8..N: ERP Register-1 fields + live Excel formulas in columns T..AD.
    /// </summary>
    private static void BuildB2bWorkingSheet(XLWorkbook wb, IReadOnlyList<Gstr1B2bRowDto> rows, EInvoiceCompareDto? einvoices)
    {
        var ws = wb.Worksheets.Add("B2B");
        var totalRows = rows.Count;
        var uniqueInvoices = rows.Select(x => (x.Company, x.InvoiceNo)).Distinct().Count();
        var duplicateCount = Math.Max(0, totalRows - uniqueInvoices);
        var lastRow = Math.Max(8, 7 + totalRows);

        // Summary block (Rows 2–4)
        ws.Cell(2, 2).Value = "Total Invoices";
        ws.Cell(2, 2).Style.Font.Bold = true;
        if (totalRows > 0)
            ws.Cell(2, 3).FormulaA1 = $"=COUNTA(G8:G{lastRow})";
        else
            ws.Cell(2, 3).Value = 0;
        ws.Cell(2, 3).Style.Font.Bold = true;

        ws.Cell(3, 1).Value = "LESS:";
        ws.Cell(3, 1).Style.Font.Bold = true;
        ws.Cell(3, 2).Value = "Duplicate Invoices (Double Rate)";
        ws.Cell(3, 3).Value = duplicateCount;

        ws.Cell(4, 3).FormulaA1 = "=C2-C3";
        ws.Cell(4, 3).Style.Font.Bold = true;
        ws.Cell(4, 3).Style.Border.TopBorder = XLBorderStyleValues.Thin;
        ws.Cell(4, 3).Style.Border.BottomBorder = XLBorderStyleValues.Double;

        // Headers on Row 7 (Cols B=2 .. AS=45)
        string[] headers =
        [
            "CompanyName", "ReceiverName", "NewGSTNo", "VoucherType", "salesLedger",
            "InvNo", "InvDate", "BillAmount", "PlaceOfSupply", "Reverse Charge",
            "InvoiceType", "E-Commerce GSTIN", "TotalRate", "TotalGST", "REGISTER",
            "OrgInNo", "AccessableValue",
            // Blue working columns S(19) .. AD(30)
            "Gst Head", "Rate", "Invoice value for Upload", "Invoice Value",
            "Taxable Value", "Total GST", "Other charges", "IGST",
            "CGST", "SGST", "TCS", "Einvoice Diff",
            // Trailing ERP Register-1 columns AE(31) .. AS(45)
            "INVREC", "freight", "TCS", "CustomDuty", "TDS",
            "TotalGSTTAx", "beingexport", "ShippingBillNo", "ShippingBDTE", "PORTCode",
            "Insurance", "OtherDtl", "CFCharges", "EGMNumber", "EGMdt",
        ];

        for (var i = 0; i < headers.Length; i++)
        {
            var col = i + 2; // starts at B(2)
            var h = ws.Cell(7, col);
            h.Value = headers[i];
            h.Style.Font.Bold = true;
            if (col is >= 19 and <= 30)
                h.Style.Fill.BackgroundColor = BlueWorkingFill;
            h.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            h.Style.Alignment.WrapText = true;
        }

        // Row 6 SUBTOTAL(9, ...) for numeric columns
        int[] subtotalCols = [9, 15, 18, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 41, 42, 43];
        foreach (var col in subtotalCols)
        {
            var letter = XLHelper.GetColumnLetterFromNumber(col);
            var cell = ws.Cell(6, col);
            if (totalRows > 0)
                cell.FormulaA1 = $"=SUBTOTAL(9,{letter}8:{letter}{lastRow})";
            else
                cell.Value = 0m;
            cell.Style.Font.Bold = true;
            cell.Style.NumberFormat.Format = "#,##0.00";
            cell.Style.Fill.BackgroundColor = SummaryFill;
        }

        var marks = new EInvoiceMarks(ws, einvoices, 7, 46);

        // Group rate counts per invoice so BillAmount on multi-rate invoices sums cleanly via SUMIF
        var rateCountByInv = rows
            .GroupBy(x => (x.Company, x.InvoiceNo))
            .ToDictionary(g => g.Key, g => g.Count());

        for (var idx = 0; idx < rows.Count; idx++)
        {
            var x = rows[idx];
            var r = 8 + idx;
            var isMultiRate = rateCountByInv.TryGetValue((x.Company, x.InvoiceNo), out var cnt) && cnt > 1;
            var lineTax = x.Igst + x.Cgst + x.Sgst;
            var billAmt = isMultiRate ? x.Taxable + lineTax + x.OtherCharges + x.Tcs : x.InvoiceValue;
            var erpInvType = x.InvoiceType.StartsWith("SEZ", StringComparison.OrdinalIgnoreCase) ? "SEZ" : "Regular";

            ws.Cell(r, 2).Value = x.Company;
            ws.Cell(r, 3).Value = x.ReceiverName;
            ws.Cell(r, 4).Value = x.Gstin;
            ws.Cell(r, 5).Value = x.VoucherType;
            ws.Cell(r, 6).Value = x.SalesLedger;
            ws.Cell(r, 7).Value = x.InvoiceNo;
            SetValue(ws.Cell(r, 8), Date(x.InvoiceDate));
            SetValue(ws.Cell(r, 9), billAmt);
            ws.Cell(r, 10).Value = x.PlaceOfSupply;
            ws.Cell(r, 11).Value = x.ReverseCharge;
            ws.Cell(r, 12).Value = erpInvType;
            ws.Cell(r, 13).Value = "";
            SetValue(ws.Cell(r, 14), x.Rate);
            SetValue(ws.Cell(r, 15), x.Taxable);
            ws.Cell(r, 16).Value = "B2B";
            ws.Cell(r, 17).Value = x.ErpInvoiceNo;
            SetValue(ws.Cell(r, 18), x.Taxable);

            // Blue working columns S(19) .. AD(30) with live Excel formulas
            ws.Cell(r, 19).Value = x.InvoiceType; // Gst Head
            ws.Cell(r, 20).FormulaA1 = $"=N{r}"; // Rate
            ws.Cell(r, 21).FormulaA1 = $"=SUMIF($G$8:$G${lastRow},G{r},$I$8:$I${lastRow})"; // Invoice value for Upload
            ws.Cell(r, 22).FormulaA1 = $"=W{r}+X{r}+Y{r}+AC{r}"; // Invoice Value
            ws.Cell(r, 23).FormulaA1 = $"=R{r}"; // Taxable Value
            ws.Cell(r, 24).FormulaA1 = $"=W{r}*T{r}%"; // Total GST
            SetValue(ws.Cell(r, 25), x.OtherCharges); // Other charges

            if (x.Igst > 0)
            {
                ws.Cell(r, 26).FormulaA1 = $"=X{r}";
                ws.Cell(r, 27).Value = 0m;
                ws.Cell(r, 28).Value = 0m;
            }
            else if (x.Cgst > 0 || x.Sgst > 0)
            {
                ws.Cell(r, 26).Value = 0m;
                ws.Cell(r, 27).FormulaA1 = $"=X{r}/2";
                ws.Cell(r, 28).FormulaA1 = $"=AA{r}";
            }
            else
            {
                ws.Cell(r, 26).Value = 0m;
                ws.Cell(r, 27).Value = 0m;
                ws.Cell(r, 28).Value = 0m;
            }

            ws.Cell(r, 29).FormulaA1 = $"=AG{r}"; // TCS
            marks.Row(r, EInvoiceService.RowKey(EInvoiceService.B2b, x.Company, x.InvoiceNo, x.ErpInvoiceNo), 7, 30);

            foreach (var col in new[] { 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30 })
                ws.Cell(r, col).Style.NumberFormat.Format = "#,##0.00";

            // Trailing ERP Register-1 columns AE(31) .. AS(45)
            var ch = x.Charges ?? Gstr1ErpChargesDto.Empty;
            SetValue(ws.Cell(r, 31), 0m);
            SetValue(ws.Cell(r, 32), ch.Freight);
            SetValue(ws.Cell(r, 33), x.Tcs);
            SetValue(ws.Cell(r, 34), ch.CustomDuty);
            SetValue(ws.Cell(r, 35), ch.Tds);
            SetValue(ws.Cell(r, 36), lineTax);
            ws.Cell(r, 37).Value = x.BeingExport.Length > 0 ? x.BeingExport
                : x.InvoiceType.Contains("without payment", StringComparison.OrdinalIgnoreCase) ? "LUT Bond No" : "";
            ws.Cell(r, 38).Value = x.ShippingBillNo;
            SetValue(ws.Cell(r, 39), Date(x.ShippingBillDate));
            ws.Cell(r, 40).Value = x.PortCode;
            SetValue(ws.Cell(r, 41), ch.Insurance);
            SetValue(ws.Cell(r, 42), ch.OtherDtl);
            SetValue(ws.Cell(r, 43), ch.CfCharges);
            ws.Cell(r, 44).Value = x.EgmNo;
            SetValue(ws.Cell(r, 45), Date(x.EgmDate));
        }

        ws.SheetView.FreezeRows(7);
        ws.Columns(2, 45).AdjustToContents(8, 36);
    }

    private static void BuildCdnrWorkingSheet(XLWorkbook wb, IReadOnlyList<Gstr1NoteRowDto> rows, EInvoiceCompareDto? einvoices)
    {
        var ws = wb.Worksheets.Add("CDNR");
        var hasIgst = rows.Any(x => x.Igst != 0m);

        var headers = new List<string>
        {
            "companyname", "partyname", "newgstno", "Type", "debitnotenumber", "dsysdate", "Statename",
            "BillAmount",
        };
        if (hasIgst) headers.Add("IGST Output A/c");
        headers.Add("CGST Output A/c");
        headers.Add("SGST Output A/c");
        headers.Add("TOTALRATE");
        headers.Add("totalDebitAmt");

        // Row 3 headers starting at Column B (2)
        for (var i = 0; i < headers.Count; i++)
        {
            var cell = ws.Cell(3, i + 2);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        }

        var marks = new EInvoiceMarks(ws, einvoices, 3, 2 + headers.Count);
        for (var idx = 0; idx < rows.Count; idx++)
        {
            var x = rows[idx];
            var r = 4 + idx;
            var sign = string.Equals(x.NoteType, "C", StringComparison.OrdinalIgnoreCase) ? -1m : 1m;
            var typeLabel = sign < 0m ? "Credit Note" : "Debit Note";
            var stateName = x.PlaceOfSupply.Contains('-')
                ? x.PlaceOfSupply[(x.PlaceOfSupply.IndexOf('-') + 1)..].Trim()
                : x.PlaceOfSupply;
            var totalAmt = x.Taxable + x.Igst + x.Cgst + x.Sgst;

            var c = 2;
            ws.Cell(r, c++).Value = x.Company;
            ws.Cell(r, c++).Value = x.ReceiverName;
            ws.Cell(r, c++).Value = x.Gstin;
            ws.Cell(r, c++).Value = typeLabel;
            ws.Cell(r, c++).Value = string.IsNullOrWhiteSpace(x.ErpNoteNo) ? x.NoteNo : x.ErpNoteNo;
            SetValue(ws.Cell(r, c++), Date(x.NoteDate));
            ws.Cell(r, c++).Value = stateName;
            SetValue(ws.Cell(r, c++), sign * x.Taxable);
            if (hasIgst) SetValue(ws.Cell(r, c++), sign * x.Igst);
            SetValue(ws.Cell(r, c++), sign * x.Cgst);
            SetValue(ws.Cell(r, c++), sign * x.Sgst);
            SetValue(ws.Cell(r, c++), sign * x.Rate);
            SetValue(ws.Cell(r, c++), sign * totalAmt);
            marks.Row(r, EInvoiceService.RowKey(EInvoiceService.Cdnr, x.Company, x.NoteNo, x.ErpNoteNo, x.NoteType), 6);
        }

        if (rows.Count > 0)
        {
            var lastRow = 3 + rows.Count;
            var sumRow = lastRow + 1;
            var firstNumCol = 9; // Column I (BillAmount)
            var lastCol = 1 + headers.Count;
            for (var col = firstNumCol; col <= lastCol; col++)
            {
                var letter = XLHelper.GetColumnLetterFromNumber(col);
                var cell = ws.Cell(sumRow, col);
                cell.FormulaA1 = $"=SUM({letter}4:{letter}{lastRow})";
                cell.Style.Font.Bold = true;
                cell.Style.NumberFormat.Format = "#,##0.00";
                cell.Style.Border.TopBorder = XLBorderStyleValues.Thin;
                cell.Style.Border.BottomBorder = XLBorderStyleValues.Double;
            }
        }

        ws.SheetView.FreezeRows(3);
        ws.Columns(2, 1 + headers.Count).AdjustToContents(8, 36);
    }

    private static void BuildExpWorkingSheet(XLWorkbook wb, IReadOnlyList<Gstr1ExpRowDto> rows, EInvoiceCompareDto? einvoices)
    {
        var ws = wb.Worksheets.Add("EXP");
        var lastRow = Math.Max(6, 5 + rows.Count);

        string[] headers =
        [
            "Export Type", "PartyName", "Invoice Number", "Invoice date",
            "Invoice Number As Per SB", "Invoice Date As Per SB",
            "Invoice Value", "Invoice Value As per SB",
            "Port Code", "Shipping Bill Number", "Shipping Bill Date",
            "Rate", "Taxable Value", "Einvoice Diff", "Being Export",
            "Freight", "Insurance", "TCS", "GST Amt", "GST Amt As Per SB",
            "C&F Export", "Other Dtls",
            "EGM Number", "EGM Date", "FOB VALUE", "Diff.",
        ];
        // Blue / manual / ICEGATE columns on Row 5 (1-based sheet col numbers)
        HashSet<int> blueCols = [6, 7, 9, 15, 21, 24, 25, 26, 27];

        for (var i = 0; i < headers.Length; i++)
        {
            var col = i + 2; // starts at B(2)
            var h = ws.Cell(5, col);
            h.Value = headers[i];
            h.Style.Font.Bold = true;
            if (blueCols.Contains(col))
                h.Style.Fill.BackgroundColor = BlueWorkingFill;
            h.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            h.Style.Alignment.WrapText = true;
        }

        // Row 4 SUBTOTAL(9, ...) matching working sheet
        int[] subtotalCols = [8, 9, 14, 15, 20, 21, 22, 26, 27];
        foreach (var col in subtotalCols)
        {
            var letter = XLHelper.GetColumnLetterFromNumber(col);
            var cell = ws.Cell(4, col);
            if (rows.Count > 0)
                cell.FormulaA1 = $"=SUBTOTAL(9,{letter}6:{letter}{lastRow})";
            else
                cell.Value = 0m;
            cell.Style.Font.Bold = true;
            cell.Style.NumberFormat.Format = "#,##0.00";
            cell.Style.Fill.BackgroundColor = SummaryFill;
        }

        var marks = new EInvoiceMarks(ws, einvoices, 5, 28);
        for (var idx = 0; idx < rows.Count; idx++)
        {
            var x = rows[idx];
            var r = 6 + idx;
            var ch = x.Charges ?? Gstr1ErpChargesDto.Empty;
            var cfExport = ch.CfCharges != 0m || x.Charges is not null
                ? ch.CfCharges
                : Math.Max(0m, Math.Round(x.InvoiceValue - x.Taxable - x.Igst, 2));

            ws.Cell(r, 2).Value = x.ExportType;
            ws.Cell(r, 3).Value = x.ReceiverName;
            ws.Cell(r, 4).Value = x.InvoiceNo;
            SetValue(ws.Cell(r, 5), Date(x.InvoiceDate));
            ws.Cell(r, 6).Value = x.IcegateInvoiceNo;
            SetValue(ws.Cell(r, 7), Date(x.IcegateInvoiceDate));
            SetValue(ws.Cell(r, 8), x.InvoiceValue);
            ws.Cell(r, 9).FormulaA1 = $"=H{r}+T{r}";
            ws.Cell(r, 9).Style.NumberFormat.Format = "#,##0.00";
            ws.Cell(r, 10).Value = x.PortCode;
            ws.Cell(r, 11).Value = x.ShippingBillNo;
            SetValue(ws.Cell(r, 12), Date(x.ShippingBillDate));
            SetValue(ws.Cell(r, 13), x.Rate);
            SetValue(ws.Cell(r, 14), x.Taxable);
            marks.Row(r, EInvoiceService.RowKey(EInvoiceService.Exp, x.Company, x.InvoiceNo, x.ErpInvoiceNo), 4, 15);
            ws.Cell(r, 16).Value = x.BeingExport.Length > 0 ? x.BeingExport
                : x.ExportType == "WOPAY" ? "LUT Bond No" : "";
            SetValue(ws.Cell(r, 17), ch.Freight);
            SetValue(ws.Cell(r, 18), ch.Insurance);
            SetValue(ws.Cell(r, 19), ch.Tcs);
            SetValue(ws.Cell(r, 20), x.Igst);
            if (x.IcegateIgst.HasValue)
                SetValue(ws.Cell(r, 21), x.IcegateIgst.Value);
            SetValue(ws.Cell(r, 22), cfExport);
            SetValue(ws.Cell(r, 23), ch.OtherDtl);
            ws.Cell(r, 24).Value = x.EgmNo;
            SetValue(ws.Cell(r, 25), Date(x.EgmDate));
            if (x.Fob.HasValue)
                SetValue(ws.Cell(r, 26), x.Fob.Value);
            ws.Cell(r, 27).FormulaA1 = $"=IF(Z{r}=\"\",\"\",Z{r}-N{r})";
            ws.Cell(r, 27).Style.NumberFormat.Format = "#,##0.00";
        }

        ws.SheetView.FreezeRows(5);
        ws.Columns(2, 27).AdjustToContents(8, 36);
    }

    /// <summary>Green / red e-invoice result on a sheet: status and reason columns, document number colour, taxable difference.</summary>
    private sealed class EInvoiceMarks
    {
        private static readonly XLColor MatchFill = XLColor.FromHtml("#C6EFCE");
        private static readonly XLColor MatchFont = XLColor.FromHtml("#006100");
        private static readonly XLColor DiffFill = XLColor.FromHtml("#FFC7CE");
        private static readonly XLColor DiffFont = XLColor.FromHtml("#9C0006");

        private readonly IXLWorksheet _ws;
        private readonly EInvoiceCompareDto? _data;
        private readonly int _statusColumn;
        private readonly HashSet<string> _seen = [];

        public EInvoiceMarks(IXLWorksheet ws, EInvoiceCompareDto? data, int headerRow, int statusColumn)
        {
            _ws = ws;
            _data = data is { HasFile: true } ? data : null;
            _statusColumn = statusColumn;
            if (_data is null) return;
            string[] headers = ["E-invoice", "E-invoice Reason"];
            for (var i = 0; i < headers.Length; i++)
            {
                var h = ws.Cell(headerRow, statusColumn + i);
                h.Value = headers[i];
                h.Style.Font.Bold = true;
                h.Style.Fill.BackgroundColor = BlueWorkingFill;
                h.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            }
        }

        /// <summary>The difference is written once per document, so column totals stay right on multi-rate invoices.</summary>
        public void Row(int row, string key, int numberColumn, int? diffColumn = null)
        {
            if (_data is null || !_data.Rows.TryGetValue(key, out var result)) return;
            var ok = result.Status == "match";
            _ws.Cell(row, _statusColumn).Value = ok ? "Match" : "Not match";
            _ws.Cell(row, _statusColumn + 1).Value = result.Reason;
            var columns = new List<int> { numberColumn, _statusColumn, _statusColumn + 1 };
            if (diffColumn is { } diff)
            {
                columns.Add(diff);
                if (_seen.Add(key) && result.TaxableDiff is { } amount)
                    SetValue(_ws.Cell(row, diff), amount);
            }
            foreach (var column in columns)
            {
                _ws.Cell(row, column).Style.Fill.BackgroundColor = ok ? MatchFill : DiffFill;
                _ws.Cell(row, column).Style.Font.FontColor = ok ? MatchFont : DiffFont;
            }
        }
    }
}
