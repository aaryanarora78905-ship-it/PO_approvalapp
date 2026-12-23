using System.Globalization;
using POApprovalAPI.Models;
using POApprovalAPI.Services;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace POApprovalAPI.Documents;

public class ExportInvoicePdfDocument : IDocument
{
    private static readonly CultureInfo Indian = CultureInfo.GetCultureInfo("en-IN");

    private readonly SalesInvoiceDetail _invoice;
    private readonly string _copy;
    private readonly byte[]? _logo;

    public ExportInvoicePdfDocument(SalesInvoiceDetail invoice, string copy = "ORIGINAL FOR RECIPIENT")
    {
        _invoice = invoice;
        _copy = copy;
        _logo = TryLoadLogo(LogoFile());
    }

    public DocumentMetadata GetMetadata() => DocumentMetadata.Default;

    public void Compose(IDocumentContainer container)
    {
        container.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(12);
            page.DefaultTextStyle(x => x.FontSize(7).FontFamily(Fonts.Arial));
            page.Content().Element(ComposePage);
            page.Footer().AlignCenter().Text(t =>
            {
                t.DefaultTextStyle(x => x.FontSize(6).FontColor(Colors.Grey.Darken1));
                t.Span("Page ");
                t.CurrentPageNumber();
                t.Span(" of ");
                t.TotalPages();
            });
        });
    }

    private void ComposePage(IContainer container)
    {
        var title = string.IsNullOrWhiteSpace(_invoice.TypeOfInvoice) ? "EXPORT INVOICE" : _invoice.TypeOfInvoice.ToUpperInvariant();

        container.Border(0.8f).Column(page =>
        {
            page.Item().BorderBottom(0.6f).Padding(3).Row(row =>
            {
                row.RelativeItem().AlignMiddle().Text(_invoice.Cancelled ? "CANCELLED" : "").Bold().FontSize(10).FontColor(Colors.Red.Darken2);
                row.RelativeItem(2).AlignCenter().Column(c =>
                {
                    c.Item().AlignCenter().Text(title).Bold().FontSize(11);
                    c.Item().AlignCenter().Text("Supply meant for export / SEZ").FontSize(6);
                });
                row.RelativeItem().AlignRight().AlignMiddle().Text(_copy).Bold().FontSize(8);
            });

            page.Item().Row(row =>
            {
                row.RelativeItem().BorderRight(0.6f).Padding(4).Row(r =>
                {
                    r.ConstantItem(42).Height(42).Element(logo =>
                    {
                        if (_logo != null) logo.Image(_logo).FitArea();
                    });
                    r.RelativeItem().PaddingLeft(4).Column(c =>
                    {
                        c.Item().Text(_invoice.CompanyName).Bold().FontSize(11);
                        if (_invoice.GroupTag.Length > 0) c.Item().Text(_invoice.GroupTag).FontSize(6);
                        if (_invoice.CompanyAddress.Length > 0) c.Item().PaddingTop(2).Text(_invoice.CompanyAddress).FontSize(6.5f);
                        if (_invoice.CompanyGstNo.Length > 0 && !_invoice.CompanyAddress.Contains(_invoice.CompanyGstNo, StringComparison.OrdinalIgnoreCase))
                            c.Item().Text("GSTIN : " + _invoice.CompanyGstNo).SemiBold();
                        if (_invoice.CompanyIec.Length > 0) c.Item().Text("IEC : " + _invoice.CompanyIec).SemiBold();
                    });
                });
                row.RelativeItem().Element(MetaGrid);
            });

            page.Item().BorderTop(0.6f).MinHeight(56).Row(row =>
            {
                row.RelativeItem().BorderRight(0.6f).Padding(4).Column(c =>
                {
                    c.Item().Text("Buyer (Billed To) :").SemiBold();
                    c.Item().Text(_invoice.Buyer.Name).Bold();
                    if (_invoice.Buyer.Address.Length > 0) c.Item().Text(_invoice.Buyer.Address);
                    if (_invoice.Buyer.GstNo.Length > 0) c.Item().Text("GSTIN : " + _invoice.Buyer.GstNo);
                });
                row.RelativeItem().Padding(4).Column(c =>
                {
                    c.Item().Text("Consignee (Shipped To) :").SemiBold();
                    if (_invoice.Consignee.Name.Length > 0) c.Item().Text(_invoice.Consignee.Name).Bold();
                    c.Item().Text(_invoice.Consignee.Address.Length > 0 ? _invoice.Consignee.Address : "Same as buyer");
                    if (_invoice.Notifier.Length > 0)
                    {
                        c.Item().PaddingTop(4).Text("NOTIFY PARTY").SemiBold();
                        c.Item().Text(_invoice.Notifier);
                    }
                });
            });

            if (_invoice.Shipping.Count > 0)
                page.Item().BorderTop(0.6f).Element(c => FieldGrid(c, _invoice.Shipping, 4));

            page.Item().BorderTop(0.6f).Element(LinesTable);
            page.Item().Element(Totals);
            page.Item().Element(Bottom);
        });
    }

    private void MetaGrid(IContainer container)
    {
        var rate = _invoice.ExchangeRate != 1 && _invoice.ExchangeRate > 0
            ? _invoice.ExchangeRate.ToString("0.####", CultureInfo.InvariantCulture)
            : "";
        container.Column(col =>
        {
            Pair(col, "Invoice No. :", _invoice.DisplayNo, "Dated :", DateOf(_invoice.InvDate));
            Pair(col, "Currency :", Currency(), rate.Length > 0 ? "Exchange Rate :" : "", rate);
            var refs = _invoice.References.Take(8).ToList();
            for (var i = 0; i < refs.Count; i += 2)
            {
                var right = i + 1 < refs.Count ? refs[i + 1] : null;
                Pair(col, refs[i].Label + " :", refs[i].Value, right == null ? "" : right.Label + " :", right?.Value ?? "");
            }
        });
    }

    private static void FieldGrid(IContainer container, List<SalesInvoiceField> fields, int perRow)
    {
        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                for (var i = 0; i < perRow; i++) columns.RelativeColumn();
            });
            var padded = fields.Count % perRow == 0 ? fields.Count : fields.Count + perRow - fields.Count % perRow;
            for (var i = 0; i < padded; i++)
            {
                var field = i < fields.Count ? fields[i] : null;
                table.Cell().Border(0.3f).Padding(2).Column(c =>
                {
                    if (field == null) return;
                    c.Item().Text(field.Label).FontSize(6);
                    c.Item().Text(field.Value).SemiBold();
                });
            }
        });
    }

    private static void Pair(ColumnDescriptor col, string leftLabel, string leftValue, string rightLabel, string rightValue)
    {
        col.Item().BorderBottom(0.4f).Row(row =>
        {
            row.RelativeItem().BorderRight(0.4f).Padding(2).Column(c =>
            {
                if (leftLabel.Length > 0) c.Item().Text(leftLabel).FontSize(6);
                if (leftValue.Length > 0) c.Item().Text(leftValue).SemiBold();
            });
            row.RelativeItem().Padding(2).Column(c =>
            {
                if (rightLabel.Length > 0) c.Item().Text(rightLabel).FontSize(6);
                if (rightValue.Length > 0) c.Item().Text(rightValue).SemiBold();
            });
        });
    }

    private void LinesTable(IContainer container)
    {
        var cur = Currency();
        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(20);
                columns.ConstantColumn(34);
                columns.RelativeColumn(3);
                columns.ConstantColumn(46);
                columns.ConstantColumn(28);
                columns.ConstantColumn(48);
                columns.ConstantColumn(44);
                columns.ConstantColumn(58);
                columns.ConstantColumn(44);
                columns.ConstantColumn(44);
                columns.ConstantColumn(28);
                columns.ConstantColumn(44);
            });
            table.Header(header =>
            {
                Head(header, "Sr");
                Head(header, "Nos of Pkg");
                Head(header, "Description of Goods");
                Head(header, "HSN");
                Head(header, "UOM");
                Head(header, "Qty");
                Head(header, $"Rate ({cur})");
                Head(header, $"Amount ({cur})");
                Head(header, "Net Wt");
                Head(header, "Gross Wt");
                Head(header, "IGST %");
                Head(header, "IGST Amt");
            });

            if (_invoice.Lines.Count == 0)
            {
                for (var i = 0; i < 12; i++) table.Cell().Border(0.3f).MinHeight(28).Text("");
                return;
            }

            foreach (var line in _invoice.Lines)
            {
                Cell(table, line.SrNo.ToString(CultureInfo.InvariantCulture));
                Cell(table, line.Packages);
                Cell(table, string.Join(", ", new[] { line.Commodity, line.Description }.Where(s => !string.IsNullOrWhiteSpace(s))));
                Cell(table, line.Hsn);
                Cell(table, line.Uom);
                Cell(table, line.Qty.ToString("N3", Indian), right: true);
                Cell(table, line.Rate.ToString("N3", Indian), right: true);
                Cell(table, line.Amount.ToString("N2", Indian), right: true);
                Cell(table, line.NetWt.ToString("N3", Indian), right: true);
                Cell(table, line.GrossWt.ToString("N3", Indian), right: true);
                Cell(table, line.IgstRate == 0 ? "" : line.IgstRate.ToString("0.##", Indian), right: true);
                Cell(table, line.IgstAmt == 0 ? "" : line.IgstAmt.ToString("N2", Indian), right: true);
            }
        });
    }

    private void Totals(IContainer container)
    {
        var t = _invoice.Totals;
        container.BorderTop(0.6f).Row(row =>
        {
            row.RelativeItem().BorderRight(0.6f).Padding(4).Column(c =>
            {
                c.Item().Text(text =>
                {
                    text.Span("Total Qty :  ").SemiBold();
                    text.Span(t.TotalQty.ToString("N3", Indian)).Bold();
                });
                c.Item().Text(text =>
                {
                    text.Span("Total Net Wt :  ").SemiBold();
                    text.Span(t.NetWt.ToString("N3", Indian));
                    text.Span("     Total Gross Wt :  ").SemiBold();
                    text.Span(t.GrossWt.ToString("N3", Indian));
                });
                if (t.AmountInWords.Length > 0)
                {
                    c.Item().PaddingTop(4).Text(text =>
                    {
                        text.Span("Amount (In Words) :  ").SemiBold();
                        text.Span(t.AmountInWords);
                    });
                }
            });
            row.ConstantItem(220).Padding(4).Column(c =>
            {
                Money(c, "Taxable Value", t.Taxable);
                var prefix = t.TaxIncluded ? "Add : " : "";
                if (t.Cgst != 0) Money(c, prefix + "CGST", t.Cgst);
                if (t.Sgst != 0) Money(c, prefix + "SGST", t.Sgst);
                Money(c, prefix + "IGST" + (t.TaxIncluded ? "" : " (not charged)"), t.Igst);
                if (t.Freight != 0) Money(c, "Freight", t.Freight);
                if (t.Tcs != 0) Money(c, $"TCS ({t.TcsPercent:0.###}%)", t.Tcs);
                c.Item().BorderTop(0.4f).PaddingTop(2).Row(r =>
                {
                    r.RelativeItem().Text($"Invoice Total ({Currency()}) :").Bold();
                    r.ConstantItem(70).AlignRight().Text(t.GrandTotal.ToString("N2", Indian)).Bold();
                });
            });
        });
    }

    private void Bottom(IContainer container)
    {
        container.Column(stack =>
        {
            if (_invoice.Remarks.Length > 0)
            {
                stack.Item().BorderTop(0.6f).Padding(3).Column(c =>
                {
                    c.Item().Text("Remarks").SemiBold();
                    c.Item().Text(_invoice.Remarks).FontSize(6.5f);
                });
            }

            var extra = _invoice.References.Skip(8).ToList();
            if (extra.Count > 0)
                stack.Item().BorderTop(0.6f).Element(c => FieldGrid(c, extra, 4));

            stack.Item().BorderTop(0.6f).Row(row =>
            {
                row.RelativeItem().BorderRight(0.6f).Padding(3).Column(c =>
                {
                    c.Item().Text("Declaration").SemiBold();
                    c.Item().Text(_invoice.Declaration).FontSize(6);
                });
                if (_invoice.BankDetails.Length > 0)
                {
                    row.RelativeItem().BorderRight(0.6f).Padding(3).Column(c =>
                    {
                        c.Item().AlignCenter().Text("Bank Detail :").SemiBold();
                        c.Item().Text(_invoice.BankDetails).FontSize(6.5f);
                    });
                }
                row.RelativeItem().Padding(3).Column(c =>
                {
                    c.Item().AlignRight().Text("E & E O").Bold();
                    c.Item().AlignRight().Text("For, " + _invoice.CompanyName).SemiBold();
                    c.Item().PaddingTop(28).AlignRight().Text("Authorised Signatory");
                });
            });
            if (_invoice.Terms.Length > 0)
                stack.Item().BorderTop(0.6f).Padding(3).Text(_invoice.Terms).FontSize(5.5f);
        });
    }

    private string Currency() =>
        string.IsNullOrWhiteSpace(_invoice.Currency) ? "INR" : _invoice.Currency.Trim().ToUpperInvariant();

    private static string DateOf(string raw) =>
        DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) ? dt.ToString("dd-MM-yyyy") : raw;

    private static void Head(TableCellDescriptor header, string text) =>
        header.Cell().Border(0.3f).Padding(2).AlignCenter().Text(text).SemiBold().FontSize(5.5f);

    private static void Cell(TableDescriptor table, string text, bool right = false)
    {
        var cell = table.Cell().Border(0.3f).Padding(2);
        if (right) cell = cell.AlignRight();
        cell.Text(text ?? "").FontSize(6);
    }

    private static void Money(ColumnDescriptor column, string label, decimal amount) =>
        column.Item().Row(row =>
        {
            row.RelativeItem().Text(label);
            row.ConstantItem(70).AlignRight().Text(amount.ToString("N2", Indian));
        });

    private string LogoFile()
    {
        if (_invoice.CompanyName.Equals(DomesticInvoiceMath.FibcoCompany, StringComparison.OrdinalIgnoreCase)) return "fibco_logo.jpg";
        if (_invoice.CompanyName.Equals(DomesticInvoiceMath.OelCompany, StringComparison.OrdinalIgnoreCase)) return "oswal_logo.jpg";
        return "hcp_logo.jpeg";
    }

    private static byte[]? TryLoadLogo(string file)
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Assets", file),
            Path.Combine(Directory.GetCurrentDirectory(), "Assets", file),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Assets", file)),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "public", file)),
        };
        foreach (var path in candidates)
            if (File.Exists(path))
                return File.ReadAllBytes(path);
        return null;
    }
}
