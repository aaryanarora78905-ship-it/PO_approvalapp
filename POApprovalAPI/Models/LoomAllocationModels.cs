namespace POApprovalAPI.Models;

/// <summary>One entry-grid row of ERP FrmProd_AllocationMaster.</summary>
public class LoomAllocationLine
{
    public int LoomNo { get; set; }
    public decimal ReqGsm { get; set; }
    public string Color { get; set; } = "";
    public string Sector { get; set; } = "";
    public string PartyName { get; set; } = "";
    /// <summary>Grid column "MarketingOrderNo" — ERP saves the buyer order no into PONO.</summary>
    public string PoNo { get; set; } = "";
    public int FormulaId { get; set; }
    public string WarpBobin { get; set; } = "";
    public string WeftBobin { get; set; } = "";
    public string Remarks { get; set; } = "";
    /// <summary>ASize — auto-filled from the formula size, editable.</summary>
    public decimal? Size { get; set; }
    public string AllocationType { get; set; } = "";
    public string FgItemCode { get; set; } = "";
    /// <summary>K.P. Woven only (ERP shows these columns for that company).</summary>
    public string CondWarp { get; set; } = "";
    public string CondWeft { get; set; } = "";
    public string MonoYarn { get; set; } = "";
    public decimal? Vent { get; set; }
    public int? CondDnr { get; set; }
}

/// <summary>ERP Save: every grid row is allocated on the header date in one transaction.</summary>
public class LoomAllocationSaveRequest
{
    public string Company { get; set; } = "";
    public string UserName { get; set; } = "";
    public DateTime AllocationDate { get; set; }
    /// <summary>ERP "Loom no X is already allocated. Do you want to update anyway?" answered Yes.</summary>
    public bool ConfirmReallocate { get; set; }
    public List<LoomAllocationLine> Rows { get; set; } = new();
}

public class LoomAllocationUpdateRequest
{
    public string Company { get; set; } = "";
    public string UserName { get; set; } = "";
    public LoomAllocationLine Row { get; set; } = new();
}

public class LoomAllocationDeleteRequest
{
    public string Company { get; set; } = "";
    public string UserName { get; set; } = "";
}

/// <summary>Raised when a loom already has an allocation on/after the save date (ERP Yes/No prompt).</summary>
public class LoomAllocationConfirmException : Exception
{
    public List<int> Looms { get; }

    public LoomAllocationConfirmException(List<int> looms)
        : base($"Loom no {string.Join(", ", looms)} is already allocated. Do you want to update anyway?") => Looms = looms;
}

public class LoomAllocationRow
{
    public int SrNo { get; set; }
    public int LoomNo { get; set; }
    public bool IsActive { get; set; }
    public bool IsOpen { get; set; }
    public int? FormulaId { get; set; }
    public string FormulaName { get; set; } = "";
    public string Material { get; set; } = "";
    public string Type { get; set; } = "";
    public string Quality { get; set; } = "";
    public string Mesh { get; set; } = "";
    public decimal Size { get; set; }
    public decimal ReqGsm { get; set; }
    public string Color { get; set; } = "";
    public string Sector { get; set; } = "";
    public string PartyName { get; set; } = "";
    public string PoNo { get; set; } = "";
    public string WarpBobin { get; set; } = "";
    public string WarpName { get; set; } = "";
    public string WeftBobin { get; set; } = "";
    public string WeftName { get; set; } = "";
    public string FgItemCode { get; set; } = "";
    public string FgName { get; set; } = "";
    public string AllocationType { get; set; } = "";
    public string Remarks { get; set; } = "";
    public string CondWarp { get; set; } = "";
    public string CondWeft { get; set; } = "";
    public string MonoYarn { get; set; } = "";
    public decimal Vent { get; set; }
    public int CondDnr { get; set; }
    public string AllocationDate { get; set; } = "";
    public string? ToDate { get; set; }
    public int RecordLogId { get; set; }
}

public class LoomFormulaOption
{
    public int FormulaId { get; set; }
    public string FormulaName { get; set; } = "";
    /// <summary>ERP "Show All Formula" description: Material Size Type DNR:a X b Mesh:cXd RF:e.</summary>
    public string Description { get; set; } = "";
    public string Material { get; set; } = "";
    public string Type { get; set; } = "";
    public decimal Size { get; set; }
    public decimal WarpDnr { get; set; }
    public decimal WeftDnr { get; set; }
    public decimal WarpMesh { get; set; }
    public decimal WeftMesh { get; set; }
    public decimal RfWidth { get; set; }
    public decimal Shrinkage { get; set; }
    public string Mesh { get; set; } = "";
}

public class LoomItemOption
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal? Stock { get; set; }
}

public class LoomAllocationListResponse
{
    public int CompanyId { get; set; }
    /// <summary>Exact FactoryInfo name (some carry a trailing space).</summary>
    public string CompanyName { get; set; } = "";
    public bool IsKpWoven { get; set; }
    public string MinDate { get; set; } = "";
    public string MaxDate { get; set; } = "";
    public List<LoomAllocationRow> Allocations { get; set; } = new();
    public List<LoomFormulaOption> Formulas { get; set; } = new();
    public List<LoomItemOption> Bobbins { get; set; } = new();
    public List<LoomItemOption> ConductiveYarns { get; set; } = new();
    public List<LoomItemOption> MonoYarns { get; set; } = new();
    public List<LoomItemOption> FgItems { get; set; } = new();
    public List<string> Colors { get; set; } = new();
    public List<string> Sectors { get; set; } = new();
    public List<string> Parties { get; set; } = new();
    public List<string> AllocationTypes { get; set; } = new();
    public List<int> Looms { get; set; } = new();
    public bool Truncated { get; set; }
}
