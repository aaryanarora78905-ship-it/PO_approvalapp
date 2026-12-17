namespace POApprovalAPI.Models;

public class ItemWarehouseTransferListRequest
{
    public string CompanyName { get; set; } = "";
    public string FromGodown { get; set; } = "";
    public DateTime? AsOfDate { get; set; }
    public bool OnlyPositiveStock { get; set; } = true;
    public string? Query { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; } = 80;
}

public class ItemWarehouseTransferRow
{
    public string ItemCode { get; set; } = "";
    public string ItemName { get; set; } = "";
    public string GroupName { get; set; } = "";
    public decimal StockInHand { get; set; }
    public bool TransferBlocked { get; set; }
}

public class ItemWarehouseTransferListResponse
{
    public List<ItemWarehouseTransferRow> Rows { get; set; } = new();
    public int Page { get; set; }
    public int PageSize { get; set; }
    public bool HasMore { get; set; }
}

public class ItemWarehouseTransferLine
{
    public string ItemCode { get; set; } = "";
    public decimal Qty { get; set; }
    public string? Remarks { get; set; }
}

public class ItemWarehouseTransferExecuteRequest
{
    public string CompanyName { get; set; } = "";
    public string FromGodown { get; set; } = "";
    public string ToGodown { get; set; } = "";
    public DateTime TransferDate { get; set; }
    public List<ItemWarehouseTransferLine> Lines { get; set; } = new();
    public string? InternalReq { get; set; }
    public string? UserName { get; set; }
    public bool ConfirmWrite { get; set; }
    public string? DespatchPartyName { get; set; }
    public string? DespatchInvNo { get; set; }
    public string? DespatchPurpose { get; set; }
    public string? DespatchRemarks { get; set; }
}

public class ItemWarehouseTransferExecuteResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public int LinesPosted { get; set; }
    public string? PackingListNo { get; set; }
    public int GroupId { get; set; }
}