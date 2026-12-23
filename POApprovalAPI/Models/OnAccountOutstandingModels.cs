namespace POApprovalAPI.Models;

public class OnAccountCompanyOption
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>FactoryInfo.GroupName; null when the company is not part of a group.</summary>
    public string? GroupName { get; set; }
}

public class OnAccountOutstandingRow
{
    public int CompanyId { get; set; }
    public string CompanyName { get; set; } = string.Empty;
    public int LedgerId { get; set; }
    public string LedgerName { get; set; } = string.Empty;
    public string Under { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public decimal OnAccountSum { get; set; }
    public decimal LedgerOutstandingSum { get; set; }
    public decimal RawBillOutstandingSum { get; set; }
    public decimal AutoFifoBillOutstanding { get; set; }
    public decimal UnadjustedOnAccount { get; set; }
    public int OpenBillsBeforeFifo { get; set; }
    public int OpenBillsAfterFifo { get; set; }
}

public class OnAccountOutstandingSummary
{
    public int TotalLedgers { get; set; }
    public decimal TotalOnAccountSum { get; set; }
    public decimal TotalLedgerOutstandingSum { get; set; }
    public decimal TotalAutoFifoBillOutstanding { get; set; }
}

public class OnAccountOutstandingResponse
{
    public int CompanyId { get; set; }
    public string CompanyName { get; set; } = string.Empty;
    public bool IsAllCompanies { get; set; }
    public bool IsGroupScope { get; set; }
    /// <summary>"all" for every group company, otherwise the FactoryInfo.GroupName; null for company / All Companies scope.</summary>
    public string? GroupName { get; set; }
    public string AsOnDate { get; set; } = string.Empty;
    public DateTime GeneratedAt { get; set; }
    public bool FromCache { get; set; }
    public OnAccountOutstandingSummary Summary { get; set; } = new();
    public List<OnAccountOutstandingRow> Rows { get; set; } = new();
}
