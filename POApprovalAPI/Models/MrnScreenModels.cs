namespace POApprovalAPI.Models;

public class MrnYearList
{
    public List<string> Years { get; set; } = new();
}

public class MrnCancelScreen
{
    public List<string> Years { get; set; } = new();
    public List<string> Categories { get; set; } = new();
    public List<MrnSubCategoryOption> SubCategories { get; set; } = new();
    public List<string> ReportTypes { get; set; } = new();
    public List<MrnCancelInwardOption> Inwards { get; set; } = new();
    public List<string> MrNos { get; set; } = new();
    public List<string> PoNos { get; set; } = new();
    public List<MrnCancelledRow> Cancelled { get; set; } = new();
}

public class MrnCancelInwardOption
{
    public string SrNo { get; set; } = "";
    public string MrNo { get; set; } = "";
    public string PartyName { get; set; } = "";
    public string Year { get; set; } = "";
    public string Category { get; set; } = "";
    public string SubCategory { get; set; } = "";
    public string ReportType { get; set; } = "";
    public string RequestStatus { get; set; } = "";
}

public class MrnCancelledRow
{
    public string SrNo { get; set; } = "";
    public string PartyName { get; set; } = "";
    public string MrNo { get; set; } = "";
}

public class MrnScreenDetail
{
    public string SrNo { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public string PartyName { get; set; } = "";
    public string MrNo { get; set; } = "";
    public string BillNo { get; set; } = "";
    public string ChallanNo { get; set; } = "";
    public string Year { get; set; } = "";
    public string Category { get; set; } = "";
    public string SubCategory { get; set; } = "";
    public string ReportType { get; set; } = "";
    public string GodownName { get; set; } = "";
    public string Cancel { get; set; } = "";
    public string RequestStatus { get; set; } = "";
    public DateTime? BillDate { get; set; }
    public DateTime? ChallanDate { get; set; }
    public DateTime? SysDate { get; set; }
    public List<string> PoNos { get; set; } = new();
    public List<MrnScreenLine> Lines { get; set; } = new();
}

public class MrnScreenLine
{
    public string ItemCode { get; set; } = "";
    public string ItemName { get; set; } = "";
    public string Unit { get; set; } = "";
    public double AcceptedQty { get; set; }
    public string PoNo { get; set; } = "";
    public string GodownName { get; set; } = "";
}

public class MrnBillDateList
{
    public List<string> Years { get; set; } = new();
    public List<MrnBillDateOption> Rows { get; set; } = new();
}

public class MrnBillDateOption
{
    public string SrNo { get; set; } = "";
    public string MrNo { get; set; } = "";
    public DateTime? BillDate { get; set; }
    public DateTime? ChallanDate { get; set; }
}

public class MrnRequestRow
{
    public int SrNo { get; set; }
    public string CompanyName { get; set; } = "";
    public DateTime? RequestDate { get; set; }
    public string ReportType { get; set; } = "";
    public string MrNo { get; set; } = "";
    public string StoreInwardNo { get; set; } = "";
    public string Reason { get; set; } = "";
    public string ThingsToModify { get; set; } = "";
    public string LoginName { get; set; } = "";
    public string Status { get; set; } = "";
    public string HodApproval { get; set; } = "";
    public string HoApproval { get; set; } = "";
}

public class MrnRequestSave
{
    public int SrNo { get; set; }
    public string? CompanyName { get; set; }
    public string? ReportType { get; set; }
    public string? MrNo { get; set; }
    public string? StoreInwardNo { get; set; }
    public string? Reason { get; set; }
    public string? ThingsToModify { get; set; }
    public DateTime? RequestDate { get; set; }
    public string? UserName { get; set; }
}

public class MrnSendHoRow
{
    public string SrNo { get; set; } = "";
    public string MrNo { get; set; } = "";
    public string Date { get; set; } = "";
    public string PartyName { get; set; } = "";
    public string BillNo { get; set; } = "";
    public double BillAmount { get; set; }
    public string SendTo { get; set; } = "";
    public string AccountHead { get; set; } = "";
    public string CourierDate { get; set; } = "";
}

public class MrnSendHoSave
{
    public string? CompanyName { get; set; }
    public DateTime? CourierDate { get; set; }
    public List<MrnSendHoRow> Rows { get; set; } = new();
}
