namespace POApprovalAPI.Models;

public class MrnSearchRequest
{
    public string CompanyName { get; set; } = "";
    public string? Query { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; } = 30;
    /// <summary>standard | withoutPo | rollInward</summary>
    public string? LoadMode { get; set; }
}

public class MrnSearchRow
{
    public string SrNo { get; set; } = "";
    public DateTime? SysDate { get; set; }
    public string PartyName { get; set; } = "";
    public string MrNo { get; set; } = "";
    public string? GodownName { get; set; }
}

public class MrnSearchResponse
{
    public List<MrnSearchRow> Rows { get; set; } = new();
    public int Page { get; set; }
    public int PageSize { get; set; }
    public bool HasMore { get; set; }
}

public class MrnLineDto
{
    public string ItemCode { get; set; } = "";
    public string ItemName { get; set; } = "";
    public string Unit { get; set; } = "";
    public decimal OrderQty { get; set; }
    public decimal PendingQty { get; set; }
    public decimal ChallanQty { get; set; }
    public decimal RecdQty { get; set; }
    public decimal AcceptedQty { get; set; }
    public string PoNo { get; set; } = "";
    public string IndentSubCode { get; set; } = "";
    public string? LineGodown { get; set; }
    public decimal NetWt { get; set; }
}

public class MrnHeaderDto
{
    public string SrNo { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public string PartyName { get; set; } = "";
    public DateTime? SysDate { get; set; }
    public string MrNo { get; set; } = "";
    public string BillNo { get; set; } = "";
    public string ChallanNo { get; set; } = "";
    public string Deptt { get; set; } = "";
    public string ReportType { get; set; } = "";
    public string GodownName { get; set; } = "Store Department";
    public bool GodownLocked { get; set; }
    public string? Remarks { get; set; }
    public List<MrnLineDto> Lines { get; set; } = new();
}