namespace POApprovalAPI.Models;

public class CopyLedgerCompanyDto
{
    public string Name { get; set; } = "";
    public int CompanyId { get; set; }
    public bool IsMaster { get; set; }
}

public class CopyLedgerSetupDto
{
    public string Username { get; set; } = "";
    public string MasterCompanyName { get; set; } = CopyLedgerConstants.MasterCompany;
    public List<CopyLedgerCompanyDto> Companies { get; set; } = new();
    public bool CanDisplay { get; set; }
    public bool CanCreate { get; set; }
    public string SourceNotes { get; set; } = "";
}

public class CopyLedgerRowDto
{
    public int SrNo { get; set; }
    public string CompanyName { get; set; } = "";
    public string LedgerName { get; set; } = "";
    public string GroupName { get; set; } = "";
    public string Gstin { get; set; } = "";
    public string Category { get; set; } = "";
    public string MainCategory { get; set; } = "";
    public string RepName { get; set; } = "";
    public bool ExistsInTarget { get; set; }
}

public class CopyLedgerTargetRowDto
{
    public string CompanyName { get; set; } = "";
    public string LedgerName { get; set; } = "";
    public string GroupName { get; set; } = "";
}

public class CopyLedgerListDto
{
    public string FromCompany { get; set; } = "";
    public string ToCompany { get; set; } = "";
    public int TotalCount { get; set; }
    public bool Truncated { get; set; }
    public List<CopyLedgerRowDto> Ledgers { get; set; } = new();
    public List<CopyLedgerTargetRowDto> TargetLedgers { get; set; } = new();
}

public class CopyLedgerRequest
{
    public string Username { get; set; } = "";
    public string FromCompany { get; set; } = "";
    public string? ToCompany { get; set; }
    public bool CopyToAll { get; set; }
    public List<int> SrNos { get; set; } = new();
}

public class CopyLedgerCompanyResultDto
{
    public string CompanyName { get; set; } = "";
    public int CopiedCount { get; set; }
    public int SkippedCount { get; set; }
}

public class CopyLedgerResultDto
{
    public int CopiedCount { get; set; }
    public int SkippedCount { get; set; }
    public string Message { get; set; } = "";
    public List<CopyLedgerCompanyResultDto> Companies { get; set; } = new();
}

public class CopyLedgerGroupOptionDto
{
    public string GroupName { get; set; } = "";
    public string Category { get; set; } = "";
    public string MainCategory { get; set; } = "";
    public int LedgerCount { get; set; }
}

public class CopyLedgerFieldLimitsDto
{
    public int LedgerName { get; set; }
    public int GroupName { get; set; }
    public int Category { get; set; }
    public int MainCategory { get; set; }
    public int Gstin { get; set; }
    public int RepName { get; set; }
}

public class CopyLedgerAddLookupsDto
{
    public List<CopyLedgerGroupOptionDto> Groups { get; set; } = new();
    public List<string> Categories { get; set; } = new();
    public List<string> MainCategories { get; set; } = new();
    public List<string> RepNames { get; set; } = new();
    public CopyLedgerFieldLimitsDto MaxLengths { get; set; } = new();
}

public class CreateLedgerRequest
{
    public string Username { get; set; } = "";
    public string LedgerName { get; set; } = "";
    public string GroupName { get; set; } = "";
    public string Category { get; set; } = "";
    public string MainCategory { get; set; } = "";
    public string? Gstin { get; set; }
    public string? RepName { get; set; }
    public List<string> CopyToCompanies { get; set; } = new();
    public bool CopyToAll { get; set; }
}

public class CreateLedgerResultDto
{
    public int SrNo { get; set; }
    public string LedgerName { get; set; } = "";
    public int CopiedCount { get; set; }
    public int SkippedCount { get; set; }
    public string Message { get; set; } = "";
    public List<CopyLedgerCompanyResultDto> Companies { get; set; } = new();
}

public static class CopyLedgerConstants
{
    public const string MasterCompany = "Master Company";
}
