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
    /// <summary>LoginRights.LedgerMasterUpdate (access_id 406).</summary>
    public bool CanUpdate { get; set; }
    /// <summary>LoginRights.UpLedgerName (access_id 410).</summary>
    public bool CanRename { get; set; }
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
    /// <summary>Max length per optional text field, keyed by the camelCase <see cref="CreateLedgerRequest"/> property name.</summary>
    public Dictionary<string, int> Fields { get; set; } = new();
}

public class CopyLedgerAddLookupsDto
{
    public List<CopyLedgerGroupOptionDto> Groups { get; set; } = new();
    public List<string> Categories { get; set; } = new();
    public List<string> MainCategories { get; set; } = new();
    public List<string> RepNames { get; set; } = new();
    public List<string> Titles { get; set; } = new();
    public List<string> Cities { get; set; } = new();
    public List<string> States { get; set; } = new();
    public List<string> Countries { get; set; } = new();
    public List<string> TaxTypes { get; set; } = new();
    public List<string> InvoiceTypes { get; set; } = new();
    public List<string> AccountTypes { get; set; } = new();
    public List<string> BankNames { get; set; } = new();
    public List<string> PaymentTerms { get; set; } = new();
    public List<string> TdsDeductees { get; set; } = new();
    public List<string> TdsSections { get; set; } = new();
    public List<string> NatureOfPayments { get; set; } = new();
    public List<string> MethodsOfCalculation { get; set; } = new();
    public List<string> LedgerTypes { get; set; } = new();
    public List<string> MsmeClasses { get; set; } = new();
    public List<string> BlockNames { get; set; } = new();
    public List<string> Schedule6Heads { get; set; } = new();
    public CopyLedgerFieldLimitsDto MaxLengths { get; set; } = new();
}

/// <summary>
/// New CommonLedgerMaster row. Yes/No flags are stored in ERP form: lowercase 'yes'/'no' for the
/// varchar/char flags, 1/0 for the int flags (IsHold, IsGovComp, IsTcsApp, IsPNLAc).
/// </summary>
public class CreateLedgerRequest
{
    public string Username { get; set; } = "";

    // Basic
    public string LedgerName { get; set; } = "";
    public string GroupName { get; set; } = "";
    public string Category { get; set; } = "";
    public string MainCategory { get; set; } = "";
    public string? Gstin { get; set; }
    public string? RepName { get; set; }
    public string? AliasCompanyName { get; set; }

    // Address & contact
    public string? Title { get; set; }
    public string? HouseNo { get; set; }
    public string? Landmark1 { get; set; }
    public string? Landmark2 { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? Country { get; set; }
    public string? PinCode { get; set; }
    public string? ContactName { get; set; }
    public string? ContactNo { get; set; }
    public string? TelNo2 { get; set; }
    public string? FaxNo { get; set; }
    public string? Email { get; set; }
    public string? EmailCc { get; set; }
    public string? Website { get; set; }

    // Tax & statutory
    public string? PanNo { get; set; }
    public string? TinNo { get; set; }
    public string? CstNo { get; set; }
    public string? EccNo { get; set; }
    public string? ExciseNo { get; set; }
    public string? IecCode { get; set; }
    public string? MsmeNumber { get; set; }
    public string? ServiceTax { get; set; }
    public string? VatClass { get; set; }
    public bool? VatIncluded { get; set; }
    public string? TaxType { get; set; }
    public string? TypeOfInvoice { get; set; }
    public bool? AssessableValue { get; set; }
    public bool? IsGovComp { get; set; }

    // Bank
    public string? BankName { get; set; }
    public string? BankAccNo { get; set; }
    public string? AccType { get; set; }
    public string? IfscCode { get; set; }
    public string? MicrCode { get; set; }
    public string? BranchName { get; set; }
    public string? BranchCode { get; set; }
    public string? IbanCode { get; set; }
    public string? SwiftCode { get; set; }

    // TDS / TCS
    public bool? IsTds { get; set; }
    public string? NatureOfPayment { get; set; }
    public string? TdsDeductee { get; set; }
    public string? SectionCode { get; set; }
    public double? TdsRate { get; set; }
    public string? BsrCode { get; set; }
    public double? PercentageOfCalculation { get; set; }
    public string? MethodOfCalculation { get; set; }
    public bool? IsTcsApp { get; set; }

    // Credit & accounting
    public string? PaymentTerms { get; set; }
    public bool? IsBillWise { get; set; }
    public bool? IsHold { get; set; }
    public string? VendorCode { get; set; }
    public string? CompanyCode { get; set; }
    public bool? IsInterCompany { get; set; }
    public bool? IsMrn { get; set; }
    public bool? IsInvoice { get; set; }
    public string? LedgerType { get; set; }
    public bool? IsInventory { get; set; }
    public bool? IsCostCenter { get; set; }
    public bool? IsAccClose { get; set; }
    public bool? IsCashFlowAllow { get; set; }
    public bool? IsPnlAc { get; set; }
    public DateTime? FromDate { get; set; }
    public DateTime? ToDate { get; set; }
    public string? BlockName { get; set; }
    public bool? IsAddDepreciation { get; set; }
    public string? UnderSchedule6 { get; set; }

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

/// <summary>
/// One ledger for the Edit Ledger form. CompanyId 0 = Master Company (CommonLedgerMaster),
/// otherwise LedgerMaster for FactoryInfo.SrNo = CompanyId.
/// </summary>
public class CopyLedgerDetailDto : CreateLedgerRequest
{
    public int Srno { get; set; }
    public int CompanyId { get; set; }
    public string CompanyName { get; set; } = "";
    public bool IsMasterCompany { get; set; }
}

/// <summary>Edit of an existing ledger. The company cannot change; CopyToCompanies/CopyToAll are ignored.</summary>
public class UpdateLedgerRequest : CreateLedgerRequest
{
    public int Srno { get; set; }
    public int? CompanyId { get; set; }
}

public class UpdateLedgerResultDto
{
    public int Srno { get; set; }
    public int CompanyId { get; set; }
    public string CompanyName { get; set; } = "";
    public string LedgerName { get; set; } = "";
    public string OldLedgerName { get; set; } = "";
    public bool Renamed { get; set; }
    public string Message { get; set; } = "";
}

public static class CopyLedgerConstants
{
    public const string MasterCompany = "Master Company";
}
