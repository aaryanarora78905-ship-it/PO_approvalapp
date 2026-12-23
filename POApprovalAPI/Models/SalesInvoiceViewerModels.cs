namespace POApprovalAPI.Models;

public class SalesInvoiceCompany
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Code { get; set; } = "";
}

public class SalesInvoiceSearchRow
{
    public string Type { get; set; } = "";
    public string InvNo { get; set; } = "";
    public string DisplayNo { get; set; } = "";
    public string Suffix { get; set; } = "";
    public int CompanyId { get; set; }
    public string CompanyName { get; set; } = "";
    public string InvDate { get; set; } = "";
    public string BuyerName { get; set; } = "";
    public string TypeOfInvoice { get; set; } = "";
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "INR";
    public string CurrencySymbol { get; set; } = "Rs.";
    public bool Merchant { get; set; }
    public bool Cancelled { get; set; }
}

public class SalesInvoiceSearchResult
{
    public List<SalesInvoiceSearchRow> Items { get; set; } = [];
    public string FromDate { get; set; } = "";
    public string ToDate { get; set; } = "";
    public bool AllTime { get; set; }
    public int Limit { get; set; }
    public bool Truncated { get; set; }
}

public class SalesInvoiceParty
{
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public string GstNo { get; set; } = "";
    public string PanNo { get; set; } = "";
}

public class SalesInvoiceField
{
    public string Label { get; set; } = "";
    public string Value { get; set; } = "";
}

public class SalesInvoiceLine
{
    public int SrNo { get; set; }
    public string Packages { get; set; } = "";
    public string Commodity { get; set; } = "";
    public string Description { get; set; } = "";
    public string Hsn { get; set; } = "";
    public string Uom { get; set; } = "";
    public decimal Qty { get; set; }
    public decimal Rate { get; set; }
    public decimal Amount { get; set; }
    public decimal NetWt { get; set; }
    public decimal GrossWt { get; set; }
    public decimal CgstRate { get; set; }
    public decimal CgstAmt { get; set; }
    public decimal SgstRate { get; set; }
    public decimal SgstAmt { get; set; }
    public decimal IgstRate { get; set; }
    public decimal IgstAmt { get; set; }
}

public class SalesInvoiceTotals
{
    public decimal TotalQty { get; set; }
    public decimal NetWt { get; set; }
    public decimal GrossWt { get; set; }
    public decimal Taxable { get; set; }
    public decimal Cgst { get; set; }
    public decimal Sgst { get; set; }
    public decimal Igst { get; set; }
    public decimal Freight { get; set; }
    public decimal TcsPercent { get; set; }
    public decimal Tcs { get; set; }
    public decimal GrandTotal { get; set; }
    public bool TaxIncluded { get; set; } = true;
    public string AmountInWords { get; set; } = "";
}

public class SalesInvoiceDetail
{
    public string Type { get; set; } = "";
    public string InvNo { get; set; } = "";
    public string DisplayNo { get; set; } = "";
    public string Suffix { get; set; } = "";
    public bool Merchant { get; set; }
    public int CompanyId { get; set; }
    public string CompanyName { get; set; } = "";
    public string CompanyAddress { get; set; } = "";
    public string CompanyGstNo { get; set; } = "";
    public string CompanyIec { get; set; } = "";
    public string GroupTag { get; set; } = "";
    public string InvDate { get; set; } = "";
    public string TypeOfInvoice { get; set; } = "";
    public bool Cancelled { get; set; }
    public string Currency { get; set; } = "INR";
    public string CurrencySymbol { get; set; } = "Rs.";
    public decimal ExchangeRate { get; set; } = 1;
    public SalesInvoiceParty Buyer { get; set; } = new();
    public SalesInvoiceParty Consignee { get; set; } = new();
    public string Notifier { get; set; } = "";
    public List<SalesInvoiceField> Shipping { get; set; } = [];
    public List<SalesInvoiceField> References { get; set; } = [];
    public List<SalesInvoiceLine> Lines { get; set; } = [];
    public SalesInvoiceTotals Totals { get; set; } = new();
    public string Remarks { get; set; } = "";
    public string Declaration { get; set; } = "";
    public string Terms { get; set; } = "";
    public string BankDetails { get; set; } = "";
}
