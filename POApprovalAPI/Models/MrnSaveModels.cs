namespace POApprovalAPI.Models;

public class MrnLineGodownUpdate
{
    public string ItemCode { get; set; } = "";
    public string IndentSubCode { get; set; } = "";
    public string GodownName { get; set; } = "";
}

public class MrnGodownSaveRequest
{
    public string? HeaderGodownName { get; set; }
    public List<MrnLineGodownUpdate> Lines { get; set; } = new();
    public string? UserName { get; set; }
    /// <summary>Must be true to apply warehouse stock moves.</summary>
    public bool ConfirmStockMove { get; set; }
}

public class MrnGodownSaveResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public int LinesAdjusted { get; set; }
}

public class MrnRollMaterialLineStatus
{
    public string ItemCode { get; set; } = "";
    public string LoomType { get; set; } = "";
    public decimal AcceptedKg { get; set; }
    public decimal RollKgSaved { get; set; }
    public bool IsInternalVendor { get; set; }
}

public class MrnRollMaterialSummary
{
    public string SrNo { get; set; } = "";
    public string PartyName { get; set; } = "";
    public string BillNo { get; set; } = "";
    public bool IsInternalVendor { get; set; }
    public List<MrnRollMaterialLineStatus> Lines { get; set; } = new();
}

public class MrnInternalRollRow
{
    public int TransId { get; set; }
    public string RollNo { get; set; } = "";
    public decimal NetWt { get; set; }
    public string Quality { get; set; } = "";
    public string InvNo { get; set; } = "";
}

public class MrnRollMaterialDespatchSaveRequest
{
    public string ItemCode { get; set; } = "";
    public string LoomType { get; set; } = "Loom";
    public List<int> TransIds { get; set; } = new();
    public string? UserName { get; set; }
    public bool ConfirmWrite { get; set; }
}