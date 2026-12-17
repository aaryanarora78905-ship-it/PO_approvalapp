namespace POApprovalAPI.Models;

public sealed class IndiaMartIndentSearchRow
{
    public string IndentNo { get; set; } = "";
    public DateTime? IndentDate { get; set; }
    public string? CompanyName { get; set; }
    public int LineCount { get; set; }
}

public sealed class IndiaMartIndentLineRow
{
    public string IndentNo { get; set; } = "";
    public string IndentSubCode { get; set; } = "";
    public string? ItemCode { get; set; }
    public string? ItemDesc { get; set; }
    public decimal Qty { get; set; }
    public string? Unit { get; set; }
    public string? Purpose { get; set; }
    public string? CompanyName { get; set; }
}

public sealed class IndiaMartRfqJobRequest
{
    public string IndentNo { get; set; } = "";
    public string IndentSubCode { get; set; } = "";
    public string ProductName { get; set; } = "";
    public decimal Quantity { get; set; }
    /// <summary>IndiaMART unit label e.g. meter, Piece, Roll, Kgs.</summary>
    public string QuantityUnit { get; set; } = "meter";
    public string? SpecificationNotes { get; set; }
    public string? WidthNote { get; set; }
}

public sealed class IndiaMartStartBatchRequest
{
    public string Username { get; set; } = "";
    public string BuyerName { get; set; } = "";
    public string Mobile { get; set; } = "";
    public string City { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public List<IndiaMartRfqJobRequest> Jobs { get; set; } = new();
}

public sealed class IndiaMartOtpRequest
{
    public string BatchId { get; set; } = "";
    public string Otp { get; set; } = "";
    public string Username { get; set; } = "";
}

public sealed class IndiaMartRfqJobStatus
{
    public int Index { get; set; }
    public string IndentNo { get; set; } = "";
    public string IndentSubCode { get; set; } = "";
    public string ProductName { get; set; } = "";
    public decimal Quantity { get; set; }
    public string QuantityUnit { get; set; } = "";
    public string Status { get; set; } = "queued";
    public string? Message { get; set; }
}

public sealed class IndiaMartBatchStatus
{
    public string BatchId { get; set; } = "";
    public string Status { get; set; } = "";
    public string Message { get; set; } = "";
    public bool NeedsOtp { get; set; }
    public List<IndiaMartRfqJobStatus> Jobs { get; set; } = new();
}