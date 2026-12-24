namespace POApprovalAPI.Models;

public class StockAnalysisQueryRequest
{
    public List<string> CompanyNames { get; set; } = new();
    public DateTime DateFrom { get; set; }
    public DateTime DateTo { get; set; }
    /// <summary>0 company summary, 1 item-wise, 2 date-wise.</summary>
    public int ReportType { get; set; } = 1;
}

public class StockAnalysisReportResponse
{
    public List<string> Columns { get; set; } = new();
    public List<Dictionary<string, string>> Rows { get; set; } = new();
    public int RowCount { get; set; }
    public string Note { get; set; } =
        "Closing is production WareHouse (store and spares excluded). SF WIP (WIP%) period movement uses roll-mail sources. Expand: Despatch book kg matches roll cards on/after 7 Dec 2026.";
}

public class StockAnalysisDetailRequest
{
    public string CompanyName { get; set; } = "";
    public string ItemCode { get; set; } = "";
    public DateTime AsOf { get; set; }
}

public class StockAnalysisGodownLine
{
    public string Place { get; set; } = "";
    public decimal Kg { get; set; }
    public string? Note { get; set; }
}

public class StockAnalysisRollLine
{
    public string Place { get; set; } = "";
    public string RollNo { get; set; } = "";
    public decimal Kg { get; set; }
}

public class StockAnalysisDetailResponse
{
    public List<StockAnalysisGodownLine> Godowns { get; set; } = new();
    public List<StockAnalysisRollLine> Rolls { get; set; } = new();
    public List<StockAnalysisSection> Sections { get; set; } = new();
    public decimal TotalKg { get; set; }
    public decimal AtJwKg { get; set; }
}

public class StockAnalysisSection
{
    public string Place { get; set; } = "";
    public decimal Kg { get; set; }
    public string Kind { get; set; } = "godown";
}

public class StockAnalysisCellRequest
{
    public string CompanyName { get; set; } = "";
    public string ItemCode { get; set; } = "";
    public string Column { get; set; } = "";
    public DateTime DateFrom { get; set; }
    public DateTime DateTo { get; set; }
    public string? RowDate { get; set; }
    public int ReportType { get; set; } = 1;
}

public class StockAnalysisCellLine
{
    public string ItemCode { get; set; } = "";
    public string Date { get; set; } = "";
    public string Label { get; set; } = "";
    public string Godown { get; set; } = "";
    public decimal Kg { get; set; }
}

public class StockAnalysisCellResponse
{
    public string Title { get; set; } = "";
    public string AsOf { get; set; } = "";
    public decimal CellKg { get; set; }
    public decimal LineKg { get; set; }
    public List<StockAnalysisCellLine> Lines { get; set; } = new();
    public StockAnalysisDetailResponse? Position { get; set; }
}

public class StockRollBookCompareRequest
{
    public string CompanyName { get; set; } = "";
    public string ItemCode { get; set; } = "";
    public DateTime DateFrom { get; set; }
    public DateTime DateTo { get; set; }
}

public class StockRollBookCompareRow
{
    public string Kind { get; set; } = "";
    public int Rolls { get; set; }
    public decimal Kg { get; set; }
}

public class StockMovementAuditRequest
{
    public string CompanyName { get; set; } = "K.P. WOVEN PRIVATE LIMITED";
    public string FabricWipItemCode { get; set; } = "WIP00023";
    public string? ControlRmItemCode { get; set; }
    public DateTime DateFrom { get; set; } = new(2026, 12, 1);
    public DateTime DateTo { get; set; } = new(2026, 12, 17);
}

public class StockMovementAuditMetric
{
    public string Label { get; set; } = "";
    public decimal Value { get; set; }
    public string Unit { get; set; } = "kg";
    public string? Note { get; set; }
}

public class StockMovementAuditResponse
{
    public string CompanyName { get; set; } = "";
    public DateTime DateFrom { get; set; }
    public DateTime DateTo { get; set; }
    public IReadOnlyList<StockMovementAuditMetric> FabricWipMetrics { get; set; } = Array.Empty<StockMovementAuditMetric>();
    public IReadOnlyList<StockMovementAuditMetric> ControlRmMetrics { get; set; } = Array.Empty<StockMovementAuditMetric>();
    public IReadOnlyList<StockMovementAuditMetric> WipPopulationStats { get; set; } = Array.Empty<StockMovementAuditMetric>();
    public string RecommendedRule { get; set; } = "";
    public IReadOnlyList<string> Findings { get; set; } = Array.Empty<string>();
    public IReadOnlyList<string> ImplementationSteps { get; set; } = Array.Empty<string>();
}

public class StockRollBookCompareResponse
{
    public string CompanyName { get; set; } = "";
    public string ItemCode { get; set; } = "";
    public DateTime RollMailYesterday { get; set; }
    public Dictionary<string, string> BookPeriod { get; set; } = new();
    public Dictionary<string, string> BookOnRollMailYesterday { get; set; } = new();
    public decimal BookClosingKg { get; set; }
    public decimal DetailRollCardsKg { get; set; }
    public int DetailRollCount { get; set; }
    public IReadOnlyList<StockRollBookCompareRow> RollMailByKind { get; set; } = Array.Empty<StockRollBookCompareRow>();
    public IReadOnlyList<StockRollBookCompareRow> RollMailYesterdayByKind { get; set; } = Array.Empty<StockRollBookCompareRow>();
    public IReadOnlyList<string> GodownMismatchNotes { get; set; } = Array.Empty<string>();
    public IReadOnlyList<string> Summary { get; set; } = Array.Empty<string>();
}