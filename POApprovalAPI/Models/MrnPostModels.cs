namespace POApprovalAPI.Models;

public class MrnEntryLookups
{
    public List<MrnVendorOption> Vendors { get; set; } = new();
    public List<MrnItemOption> Items { get; set; } = new();
    public List<string> Godowns { get; set; } = new();
    public List<string> Departments { get; set; } = new();
    public List<string> Categories { get; set; } = new();
    public List<MrnSubCategoryOption> SubCategories { get; set; } = new();
    public List<string> ReportTypes { get; set; } = new();
    public List<string> PaymentTerms { get; set; } = new();
}

public class MrnSubCategoryOption
{
    public string Category { get; set; } = "";
    public string SubCategory { get; set; } = "";
}

public class MrnVendorOption
{
    public string FirmName { get; set; } = "";
    public bool IsInternal { get; set; }
    public string Gstin { get; set; } = "";
}

public class MrnItemOption
{
    public string ItemCode { get; set; } = "";
    public string ItemName { get; set; } = "";
    public string Unit { get; set; } = "";
    public string LoomType { get; set; } = "";
    public string Hsn { get; set; } = "";
    public decimal Rate { get; set; }
}

public class MrnPostLine
{
    public string? ItemCode { get; set; }
    public double Qty { get; set; }
    public double ChallanQty { get; set; }
    public double RecdQty { get; set; }
    public double NetWt { get; set; }
    public double Rate { get; set; }
    public string? IndentSubCode { get; set; }
    public string? JobworkCode { get; set; }
    public string? GodownName { get; set; }
    public string? Purpose { get; set; }
    public string? LineRemarks { get; set; }
    public string? HsnCode { get; set; }
    public double QtyPcs { get; set; }
    public double CgstPer { get; set; }
    public double CgstAmount { get; set; }
    public double SgstPer { get; set; }
    public double SgstAmount { get; set; }
    public double IgstPer { get; set; }
    public double IgstAmount { get; set; }
    public int PurchaseTransId { get; set; }
}

public class MrnPostRoll
{
    public string? ItemCode { get; set; }
    public string? RollNo { get; set; }
    public double NetWt { get; set; }
}

public class MrnCharges
{
    public double Freight { get; set; }
    public double PkgFwd { get; set; }
    public double OtherChg { get; set; }
    public double BillAmount { get; set; }
    public double DiscAmt { get; set; }
    public double DiscAmt1 { get; set; }
    public double InsuranceAmt { get; set; }
    public double SpDutyAmt { get; set; }
    public string? SpDutyName { get; set; }
    public double AdditionalDuty { get; set; }
    public double ServiceTax { get; set; }
    public double RoundOff { get; set; }
    public string? Note { get; set; }
    public string? BatchNo { get; set; }
    public string? TaxInvoice { get; set; }
    public string? FormToIssue { get; set; }
    public string? TypeOfForm { get; set; }
    public string? FormNo { get; set; }
    public DateTime? FormDate { get; set; }
    public string? BillOfLading { get; set; }
    public string? BillOfEntry { get; set; }
    public string? FobValue { get; set; }
    public string? CifValue { get; set; }
    public string? ExpenseHead { get; set; }
}

public class MrnPostRequest
{
    public string? Form { get; set; }
    public string? CompanyName { get; set; }
    public string? PartyName { get; set; }
    public string? DocumentNo { get; set; }
    public string? BillNo { get; set; }
    public string? ChallanNo { get; set; }
    public DateTime? BillDate { get; set; }
    public DateTime? ChallanDate { get; set; }
    public string? VehicleNo { get; set; }
    public string? TransportName { get; set; }
    public string? LrNoDate { get; set; }
    public string? PaymentTerms { get; set; }
    public string? EwayNo { get; set; }
    public DateTime? EwayDate { get; set; }
    public string? GateInwardNo { get; set; }
    public DateTime? GateInwardDate { get; set; }
    public string? GodownName { get; set; }
    public string? Deptt { get; set; }
    public string? Category { get; set; }
    public string? SubCategory { get; set; }
    public string? ReportType { get; set; }
    public string? SupplierName { get; set; }
    public string? PurchaseType { get; set; }
    public MrnCharges Charges { get; set; } = new();
    public string? UserName { get; set; }
    public string? Remarks { get; set; }
    public List<MrnPostLine> Lines { get; set; } = new();
    public List<MrnPostRoll> Rolls { get; set; } = new();
}

public class MrnPostResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public string SrNo { get; set; } = "";
    public string MrNo { get; set; } = "";
    public bool IsInternalVendor { get; set; }
    public string RollMode { get; set; } = "";
}

public class MrnBillDateRequest
{
    public string? CompanyName { get; set; }
    public DateTime? BillDate { get; set; }
    public DateTime? ChallanDate { get; set; }
}

public class MrnCancelRequest
{
    public string? CompanyName { get; set; }
    public string? UserName { get; set; }
}
