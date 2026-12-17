namespace POApprovalAPI.Models;

public class RmReportTable
{
    public string Name { get; set; } = "";
    public List<string> Columns { get; set; } = [];
    public List<object?[]> Rows { get; set; } = [];
}

public class RmAutoMailReportResult
{
    public string Title { get; set; } = "";
    public string Procedure { get; set; } = "";
    public DateTime GeneratedAt { get; set; }
    public List<RmReportTable> Tables { get; set; } = [];
}
