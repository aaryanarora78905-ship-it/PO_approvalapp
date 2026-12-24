namespace POApprovalAPI.Models;

public class WarehouseTransferRollRequest
{
    public string CompanyName { get; set; } = "";
    public string FromGodown { get; set; } = "";
    public string RollType { get; set; } = "Loom";
    public DateTime DateFrom { get; set; }
    public DateTime DateTo { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; } = 50;
}

public class WarehouseTransferRollRow
{
    public string RollNo { get; set; } = "";
    public string ItemCode { get; set; } = "";
    public string ItemName { get; set; } = "";
    public string Quality { get; set; } = "";
    public decimal NetWt { get; set; }
    public decimal Metre { get; set; }
    public string Status { get; set; } = "";
    public string MarketingOrderNo { get; set; } = "";
    public decimal ReqGsm { get; set; }
    public string RollType { get; set; } = "";
    public string Category { get; set; } = "";
    public string Mesh { get; set; } = "";
    public string Sector { get; set; } = "";
    public decimal GrossWt { get; set; }
    public decimal TareWt { get; set; }
    public string Marking { get; set; } = "";
    public string PartyName { get; set; } = "";
    public string Size { get; set; } = "";
    public string Color { get; set; } = "";
    public decimal ActualGpm { get; set; }
    public decimal ActualGsm { get; set; }
    public string Remarks { get; set; } = "";
}

public class WarehouseTransferExecuteRequest
{
    public string CompanyName { get; set; } = "";
    public string FromGodown { get; set; } = "";
    public string ToGodown { get; set; } = "";
    public string RollType { get; set; } = "Loom";
    public DateTime TransferDate { get; set; }
    public List<string> RollNos { get; set; } = new();
    public string? UserName { get; set; }
    public bool ConfirmWrite { get; set; }
    public string? DespatchPartyName { get; set; }
    public string? DespatchInvNo { get; set; }
    public string? DespatchPurpose { get; set; }
    public string? DespatchType { get; set; }
    public string? DespatchMainRemarks { get; set; }
}

public class FibcBailLine
{
    public string BailNo { get; set; } = "";
    public double BailPcs { get; set; }
    public double BailWt { get; set; }
    public double PalletWt { get; set; }
    public double AvgBagWt { get; set; }
    public string PartyBailNo { get; set; } = "";
}

public class FibcBailChangeRequest
{
    public string CompanyName { get; set; } = "";
    public string BuyerOrderNo { get; set; } = "";
    public string BailNo { get; set; } = "";
    public double BailWt { get; set; }
    public int TransId { get; set; }
}

public class SmallBagBailLine
{
    public string BailNo { get; set; } = "";
    public double BailPcs { get; set; }
    public double BailWt { get; set; }
    public double PalletWt { get; set; }
    public double AvgBagWt { get; set; }
}

public class SmallBagBailRequest
{
    public string CompanyName { get; set; } = "";
    public DateTime BailDate { get; set; }
    public string PartyName { get; set; } = "";
    public string BuyerOrderNo { get; set; } = "";
    public string MarketingOrderNo { get; set; } = "";
    public string Shift { get; set; } = "A";
    public string Username { get; set; } = "";
    public string FgItemCode { get; set; } = "";
    public double WastageKg { get; set; }
    public List<SmallBagBailLine> Lines { get; set; } = new();
}

public class FibcBailRequest
{
    public string CompanyName { get; set; } = "";
    public double Qty { get; set; }
    public DateTime BailDate { get; set; }
    public string PartyName { get; set; } = "";
    public string BuyerOrderNo { get; set; } = "";
    public string MarketingOrderNo { get; set; } = "";
    public string Shift { get; set; } = "A";
    public string Deptt { get; set; } = "FIBC";
    public string Username { get; set; } = "";
    public string SalesReturnNo { get; set; } = "";
    public string InvoiceNo { get; set; } = "";
    public string FromCompany { get; set; } = "";
    public string StoreInwardNo { get; set; } = "";
    public double WastageKg { get; set; }
    public List<FibcBailLine> Lines { get; set; } = new();
}

public class WarehouseTransferExecuteResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public int RollsTransferred { get; set; }
    public string? PackingListNo { get; set; }
}

public class WarehouseTransferRollResponse
{
    public List<WarehouseTransferRollRow> Rows { get; set; } = new();
    public int Page { get; set; }
    public int PageSize { get; set; }
    public bool HasMore { get; set; }
    public string Note { get; set; } =
        "Roll list matches MRNGodown_Fixes / InvoiceRule_SA_Fixes FrmWareHouseTransferNew (loom grid). On Despatch transfer, kg is also posted to Despatch Godown until invoice.";
}