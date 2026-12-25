namespace POApprovalAPI.Models;

public class GstBillRecoResult
{
    public string CompanyName { get; set; } = "";
    public DateTime DateFrom { get; set; }
    public DateTime DateTo { get; set; }
    public decimal AmountTolerance { get; set; }
    public string? BuyerGstin { get; set; }
    public string? CompanyGstin { get; set; }
    public string? Warning { get; set; }
    public int TwoBRows { get; set; }
    public int SavedRows { get; set; }
    public int ErpRows { get; set; }
    public int Matched { get; set; }
    public int PotentialMatch { get; set; }
    public int Mismatch { get; set; }
    public int MissingInErp { get; set; }
    public int MissingIn2B { get; set; }
    public int DateDifference { get; set; }
    public List<GstBillRecoRow> Rows { get; set; } = [];
}

public class GstBillRecoRow
{
    public string Status { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public string VoucherType { get; set; } = "";
    public string VoucherNo { get; set; } = "";
    public DateTime? VoucherDate { get; set; }
    public string RefNo { get; set; } = "";
    public DateTime? BillDate { get; set; }
    public DateTime? TwoBBillDate { get; set; }
    public bool DateDiffers { get; set; }
    /// <summary>Why a non-exact pair was accepted: related bill number, asset voucher, or same amount.</summary>
    public string MatchReason { get; set; } = "";
    public string TwoBBillNo { get; set; } = "";
    public string BillNo { get; set; } = "";
    public string Ledger { get; set; } = "";
    public string Party { get; set; } = "";
    public string GstNo { get; set; } = "";
    public decimal? GrossAmount { get; set; }
    public decimal? ErpTaxable { get; set; }
    public decimal? ValueAmount { get; set; }
    public decimal? TwoBTaxable { get; set; }
    public decimal Difference { get; set; }
    public decimal? TotalC { get; set; }
    public decimal? OtherAll { get; set; }
    public decimal? Cgst { get; set; }
    public decimal? Sgst { get; set; }
    public decimal? Igst { get; set; }
    public decimal? TwoBIgst { get; set; }
    public decimal? TwoBCgstSgst { get; set; }
    public string MonthAsPer2B { get; set; } = "";
    public string TwoBPeriod { get; set; } = "";
    public string DocumentType { get; set; } = "";
    public int AttachmentCount { get; set; }
    public string DmsRefType { get; set; } = "";
    public string DmsRefEntryNo { get; set; } = "";
    /// <summary>ERP table the voucher came from (purchase, journal, debit note); decides which DMS reference type it can use.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string ErpSource { get; set; } = "";
    /// <summary>Every ERP voucher behind this row: the bill itself plus any reversal or duplicate netted into it.</summary>
    public List<GstErpVoucherRef> ErpVouchers { get; set; } = [];
    public Dictionary<string, decimal?> Ledgers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Set on potential matches, and kept on rows a decision was applied to, so the decision can be saved or undone.</summary>
    public string DecisionKey { get; set; } = "";
    /// <summary>Matched, Mismatch, or Missing when the user decided this potential match.</summary>
    public string Decision { get; set; } = "";
    public string DecisionBy { get; set; } = "";
    /// <summary>Reason saved with the review decision, shown again on later runs.</summary>
    public string DecisionReason { get; set; } = "";
}

public class GstRecoDecisionRequest
{
    public string? Username { get; set; }
    public string? CompanyName { get; set; }
    public string? DecisionKey { get; set; }
    public string? Decision { get; set; }
    public string? BillNo { get; set; }
    public string? TwoBBillNo { get; set; }
    public string? GstNo { get; set; }
    public string? Reason { get; set; }
}

public class GstErpVoucherRef
{
    public string Source { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public string VoucherType { get; set; } = "";
    public string VoucherNo { get; set; } = "";
    public DateTime? VoucherDate { get; set; }
    /// <summary>Store inward number for purchase vouchers.</summary>
    public string RefNo { get; set; } = "";
}

public class GstJournalActionRequest
{
    public string? Username { get; set; }
    public string CompanyName { get; set; } = "";
    public string JournalType { get; set; } = "";
    public string JournalNo { get; set; } = "";
    public DateTime VoucherDate { get; set; }
    /// <summary>New bill number when changing the bill number.</summary>
    public string? NewBillNo { get; set; }
    /// <summary>Date of the reversal journal; today when empty.</summary>
    public DateTime? ReversalDate { get; set; }
    public string? Reason { get; set; }
}

public class GstJournalActionResult
{
    public string Message { get; set; } = "";
    public string? NewJournalNo { get; set; }
    public string? Year { get; set; }
}

public class GstErpVoucherDetail
{
    /// <summary>Journals can have their bill number changed or be reversed from the reconciliation screen.</summary>
    public bool Editable { get; set; }
    public string BillNo { get; set; } = "";
    public string Title { get; set; } = "";
    public List<GstErpVoucherField> Header { get; set; } = [];
    public List<GstErpVoucherSection> Sections { get; set; } = [];
}

public class GstErpVoucherField
{
    public string Label { get; set; } = "";
    public object? Value { get; set; }
}

public class GstErpVoucherSection
{
    public string Title { get; set; } = "";
    public List<GstErpVoucherColumn> Columns { get; set; } = [];
    public List<List<object?>> Rows { get; set; } = [];
}

public class GstErpVoucherColumn
{
    public string Name { get; set; } = "";
    public bool Numeric { get; set; }
    /// <summary>Show a column total under the table.</summary>
    public bool Total { get; set; }
}

public class GstBillRecoExportRequest
{
    public string? Username { get; set; }
    public List<GstBillRecoRow> Rows { get; set; } = [];
}

public class Gst2BPeriodRow
{
    public string BuyerGstin { get; set; } = "";
    public string GroupName { get; set; } = "";
    public DateTime ReturnPeriod { get; set; }
    public int RowCount { get; set; }
    public string FileName { get; set; } = "";
    public DateTime DownloadedAt { get; set; }
}

public class Gst2BDocumentRow
{
    public string BuyerGstin { get; set; } = "";
    public string GroupName { get; set; } = "";
    public DateTime ReturnPeriod { get; set; }
    public string Section { get; set; } = "";
    public string SupplierGstin { get; set; } = "";
    public string SupplierName { get; set; } = "";
    public string DocumentType { get; set; } = "";
    public string InvoiceType { get; set; } = "";
    public string DocumentNumber { get; set; } = "";
    public string DocumentNumberNorm { get; set; } = "";
    public DateTime DocumentDate { get; set; }
    public string OriginalDocumentNumber { get; set; } = "";
    public DateTime? OriginalDocumentDate { get; set; }
    public string PlaceOfSupply { get; set; } = "";
    public string ReverseCharge { get; set; } = "";
    public decimal DocumentValue { get; set; }
    public decimal Taxable { get; set; }
    public decimal Igst { get; set; }
    public decimal Cgst { get; set; }
    public decimal Sgst { get; set; }
    public decimal CgstSgst { get; set; }
    public decimal Cess { get; set; }
    public string ItcAvailability { get; set; } = "";
    public string ItcReason { get; set; } = "";
    public string ApplicableTaxRate { get; set; } = "";
    public string ItcReduced { get; set; } = "";
    public decimal ReductionIgst { get; set; }
    public decimal ReductionCgst { get; set; }
    public decimal ReductionSgst { get; set; }
    public decimal ReductionCess { get; set; }
    public string Source { get; set; } = "";
    public string Irn { get; set; } = "";
    public DateTime? IrnDate { get; set; }
    public string Gstr1Period { get; set; } = "";
    public DateTime? Gstr1FilingDate { get; set; }
    public string Remarks { get; set; } = "";
}

public class Gst2BCoverage
{
    public bool NeedsDownload { get; set; }
    public bool HasStoredMonths { get; set; }
    public string Message { get; set; } = "";
    public List<DateTime> MissingMonths { get; set; } = [];
}

public class Gst2BSaveResult
{
    public bool AlreadyFrozen { get; set; }
    public int InsertedRows { get; set; }
    public string BuyerGstin { get; set; } = "";
    public string GroupName { get; set; } = "";
    public DateTime ReturnPeriod { get; set; }
    public string Sections { get; set; } = "";
}
