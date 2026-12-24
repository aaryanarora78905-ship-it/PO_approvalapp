using Microsoft.AspNetCore.Mvc;
using POApprovalAPI.Documents;
using POApprovalAPI.Services;
using QuestPDF.Fluent;

namespace POApprovalAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class SalesDashboardController : ControllerBase
{
    private readonly SalesDashboardService _salesDashboard;

    public SalesDashboardController(SalesDashboardService salesDashboard)
    {
        _salesDashboard = salesDashboard;
    }

    [HttpGet("overview")]
    public async Task<IActionResult> GetOverview(
        [FromQuery] string company = "All Companies",
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] string category = "Sales",
        [FromQuery] bool refresh = false,
        [FromQuery] bool includeIntercompany = false)
    {
        try
        {
            if (!string.Equals(category, "Sales", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(category, "Purchase", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new { message = "category must be Sales or Purchase." });
            }

            var (from, to) = ResolveQueryDates(dateFrom, dateTo);
            var data = await _salesDashboard.GetOverviewAsync(category, company, from, to, refresh, includeIntercompany);
            var totals = data.Totals;
            return Ok(new
            {
                totalSales = totals.TotalSales,
                totalPurchase = totals.TotalPurchase,
                totalQuantity = totals.TotalQuantity,
                averageRate = totals.AverageRate,
                byGroup = totals.ByGroup,
                bySubGroup = totals.BySubGroup,
                trend = data.Trend,
                byCountry = data.ByCountry,
                countryPeriodLabel = data.CountryPeriodLabel,
                exportCustomers = data.ExportCustomers,
                domesticCustomers = data.DomesticCustomers,
                suppliers = data.Suppliers,
                company,
                category,
                includeIntercompany,
                dateFrom = from.ToString("yyyy-MM-dd"),
                dateTo = to.ToString("yyyy-MM-dd"),
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    [HttpPost("top10/pdf")]
    public IActionResult TopTenPdf([FromBody] SalesTopTenPdfRequest request)
    {
        // Custom-month export customers can be large; allow up to 5k rows per section (matches ranking ClampTop).
        const int maxRowsPerSection = 5_000;
        if (request?.Sections is null || request.Sections.Count is 0 or > 6)
            return BadRequest(new { message = "Nothing to export." });
        if (request.Sections.Any(s => s.Rows is null || s.Rows.Count > maxRowsPerSection))
            return BadRequest(new { message = $"Each PDF section can have at most {maxRowsPerSection:N0} rows." });
        try
        {
            var bytes = new SalesTopTenPdfDocument(request).GeneratePdf();
            var kind = string.Equals(request.Category, "Purchase", StringComparison.OrdinalIgnoreCase) ? "Purchase" : "Sales";
            return File(bytes, "application/pdf", $"{kind}_Top10_{request.DateFrom}_{request.DateTo}.pdf");
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    /// <summary>
    /// Excel export for ranking sections (same payload as top10/pdf). Used by Export Customers → Excel.
    /// </summary>
    [HttpPost("top10/excel")]
    public IActionResult TopTenExcel([FromBody] SalesTopTenPdfRequest request)
    {
        const int maxRowsPerSection = 5_000;
        if (request?.Sections is null || request.Sections.Count is 0 or > 6)
            return BadRequest(new { message = "Nothing to export." });
        if (request.Sections.Any(s => s.Rows is null || s.Rows.Count > maxRowsPerSection))
            return BadRequest(new { message = $"Each Excel section can have at most {maxRowsPerSection:N0} rows." });
        try
        {
            var bytes = SalesTopTenExcelBuilder.Build(request);
            var kind = string.Equals(request.Category, "Purchase", StringComparison.OrdinalIgnoreCase) ? "Purchase" : "Sales";
            var fileName = $"{kind}_Top10_{request.DateFrom}_{request.DateTo}.xlsx";
            return File(
                bytes,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                fileName);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    [HttpGet("companies")]
    public async Task<IActionResult> GetCompanies()
    {
        try
        {
            var options = await _salesDashboard.GetCompanyOptionsAsync();
            var companies = options
                .Where(o => o.Kind != "group")
                .Select(o => o.Value)
                .ToList();
            return Ok(new { companies, options });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    [HttpGet("total-sales")]
    public async Task<IActionResult> GetTotalSales(
        [FromQuery] string company = "All Companies",
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] bool refresh = false,
        [FromQuery] bool includeIntercompany = false)
    {
        try
        {
            var (from, to) = ResolveQueryDates(dateFrom, dateTo);
            var totals = await _salesDashboard.GetSalesTotalsAsync(
                company, from, to, refresh, includeIntercompany, includeCompanyExportSplit: true);

            return Ok(new
            {
                totalSales = totals.TotalSales,
                totalQuantity = totals.TotalQuantity,
                averageRate = totals.AverageRate,
                byGroup = totals.ByGroup,
                bySubGroup = totals.BySubGroup,
                byCompany = totals.ByCompany,
                company,
                includeIntercompany,
                dateFrom = from.ToString("yyyy-MM-dd"),
                dateTo = to.ToString("yyyy-MM-dd"),
                source = "vw_Sales_EBIDTA",
                salesColumn = totals.SalesColumn,
                quantityColumn = totals.QuantityColumn,
                rateColumn = totals.RateColumn,
                method = totals.Method,
                rowCount = totals.RowCount,
                columns = totals.Columns,
                elapsedSeconds = totals.ElapsedSeconds,
                note =
                    "Mirrors SP_Sales_EBIDTA aggregation on vw_Sales_EBIDTA; excl. InterGroup='Intergroup' " +
                    "(IsInterCompany='yes'). KPIs from Sales grand-total; byGroup/bySubGroup from leaf rows.",
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    /// <summary>
    /// Total Purchase + Quantity + Average Rate + byGroup/bySubGroup from vw_Purchase_EBIDTA
    /// (mirrors SP_Purchase_EBIDTA; excl. InterGroup='Intergroup').
    /// </summary>
    [HttpGet("total-purchase")]
    public async Task<IActionResult> GetTotalPurchase(
        [FromQuery] string company = "All Companies",
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] bool refresh = false,
        [FromQuery] bool includeIntercompany = false)
    {
        try
        {
            var (from, to) = ResolveQueryDates(dateFrom, dateTo);
            var totals = await _salesDashboard.GetPurchaseTotalsAsync(company, from, to, refresh, includeIntercompany);

            return Ok(new
            {
                totalPurchase = totals.TotalPurchase,
                totalQuantity = totals.TotalQuantity,
                averageRate = totals.AverageRate,
                byGroup = totals.ByGroup,
                bySubGroup = totals.BySubGroup,
                byCompany = totals.ByCompany,
                company,
                includeIntercompany,
                dateFrom = from.ToString("yyyy-MM-dd"),
                dateTo = to.ToString("yyyy-MM-dd"),
                source = "vw_Purchase_EBIDTA",
                salesColumn = totals.SalesColumn,
                quantityColumn = totals.QuantityColumn,
                rateColumn = totals.RateColumn,
                method = totals.Method,
                rowCount = totals.RowCount,
                columns = totals.Columns,
                elapsedSeconds = totals.ElapsedSeconds,
                note =
                    "Mirrors SP_Purchase_EBIDTA aggregation on vw_Purchase_EBIDTA; excl. InterGroup='Intergroup' " +
                    "(IsInterCompany='yes'). KPIs from Purchase grand-total; byGroup/bySubGroup from leaf rows.",
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    /// <summary>
    /// Year-by-year Total Sales or Purchase (Indian FY Apr–Mar) excl. intercompany.
    /// category=Sales → vw_Sales_EBIDTA; category=Purchase → vw_Purchase_EBIDTA.
    /// </summary>
    [HttpGet("yearly-trend")]
    public async Task<IActionResult> GetYearlyTrend(
        [FromQuery] string company = "All Companies",
        [FromQuery] DateTime? asOf = null,
        [FromQuery] int years = 5,
        [FromQuery] string category = "Sales",
        [FromQuery] bool refresh = false,
        [FromQuery] bool includeIntercompany = false)
    {
        try
        {
            if (!string.Equals(category, "Sales", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(category, "Purchase", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new { message = "category must be Sales or Purchase." });
            }

            var isPurchase = category.Equals("Purchase", StringComparison.OrdinalIgnoreCase);
            var through = asOf ?? DateTime.Today;
            var trend = isPurchase
                ? await _salesDashboard.GetPurchaseYearlyTrendAsync(company, through, years, refresh, includeIntercompany)
                : await _salesDashboard.GetSalesYearlyTrendAsync(company, through, years, refresh, includeIntercompany);

            var source = isPurchase ? "vw_Purchase_EBIDTA" : "vw_Sales_EBIDTA";
            var label = isPurchase ? "Purchase" : "Sales";

            return Ok(new
            {
                trend,
                company,
                category = label,
                includeIntercompany,
                asOf = through.ToString("yyyy-MM-dd"),
                years,
                source,
                note =
                    $"Each bar is excl-IC {label} grand-total Amount for that FY (Apr–Mar); current FY capped at asOf. " +
                    $"Same basis as total-{(isPurchase ? "purchase" : "sales")} ({source}, InterGroup <> Intergroup).",
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    /// <summary>
    /// Top countries by Sales Value from vw_Countrywise_sales_dashboard
    /// (Value = Amount - DebitNote; intercompany already excluded in the view).
    /// Company maps to FactoryInfo.GroupName; dates map to overlapping InvYear FYs.
    /// </summary>
    [HttpGet("by-country")]
    public async Task<IActionResult> GetByCountry(
        [FromQuery] string company = "All Companies",
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] int top = 10,
        [FromQuery] bool refresh = false,
        [FromQuery] bool includeIntercompany = false)
    {
        try
        {
            var (from, to) = ResolveQueryDates(dateFrom, dateTo);
            var result = await _salesDashboard.GetSalesByCountryAsync(company, from, to, top, refresh, includeIntercompany);

            return Ok(new
            {
                byCountry = result.ByCountry,
                company,
                includeIntercompany,
                dateFrom = from.ToString("yyyy-MM-dd"),
                dateTo = to.ToString("yyyy-MM-dd"),
                invYears = result.InvYears,
                periodLabel = result.PeriodLabel,
                groupNames = result.GroupNames,
                top,
                source = string.IsNullOrWhiteSpace(result.Source)
                    ? "vw_Countrywise_sales_dashboard"
                    : result.Source,
                note = "SUM(Value) by Country; Value = Amount - DebitNote; excl. intercompany in view; FY totals via InvYear; company maps to CompanyName and/or GroupName.",
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    /// <summary>
    /// Top 10 export customers (non-India), excl. intercompany.
    /// valueBasis=bill (default, Export analysis) → BillAMount; accessible → AccessableValue.
    /// </summary>
    [HttpGet("top-export-customers")]
    public async Task<IActionResult> GetTopExportCustomers(
        [FromQuery] string company = "All Companies",
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] int top = 10,
        [FromQuery] bool refresh = false,
        [FromQuery] bool includeIntercompany = false,
        [FromQuery] string valueBasis = "bill")
    {
        try
        {
            var (from, to) = ResolveQueryDates(dateFrom, dateTo);
            var useAccessible = IsAccessibleValueBasis(valueBasis);
            var result = await _salesDashboard.GetTopExportCustomersAsync(
                company, from, to, top, refresh, includeIntercompany, useAccessible);
            return Ok(new
            {
                items = result.Items,
                company,
                includeIntercompany,
                dateFrom = from.ToString("yyyy-MM-dd"),
                dateTo = to.ToString("yyyy-MM-dd"),
                top,
                valueBasis = useAccessible ? "accessible" : "bill",
                source = result.Source,
                note = useAccessible
                    ? (includeIntercompany
                        ? "Top export customers excl. India, including intercompany; amount = AccessableValue (assessable)."
                        : "Top export customers excl. India and intercompany; amount = AccessableValue (assessable).")
                    : (includeIntercompany
                        ? "Top export customers excl. India, including intercompany; amount = BillAMount."
                        : "Top export customers excl. India and intercompany; amount = BillAMount."),
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    /// <summary>
    /// Top 10 domestic customers (India), excl. intercompany.
    /// valueBasis=bill (default, Export analysis) → BillAMount; accessible → AccessableValue.
    /// </summary>
    [HttpGet("top-domestic-customers")]
    public async Task<IActionResult> GetTopDomesticCustomers(
        [FromQuery] string company = "All Companies",
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] int top = 10,
        [FromQuery] bool refresh = false,
        [FromQuery] bool includeIntercompany = false,
        [FromQuery] string valueBasis = "bill")
    {
        try
        {
            var (from, to) = ResolveQueryDates(dateFrom, dateTo);
            var useAccessible = IsAccessibleValueBasis(valueBasis);
            var result = await _salesDashboard.GetTopDomesticCustomersAsync(
                company, from, to, top, refresh, includeIntercompany, useAccessible);
            return Ok(new
            {
                items = result.Items,
                company,
                includeIntercompany,
                dateFrom = from.ToString("yyyy-MM-dd"),
                dateTo = to.ToString("yyyy-MM-dd"),
                top,
                valueBasis = useAccessible ? "accessible" : "bill",
                source = result.Source,
                note = useAccessible
                    ? (includeIntercompany
                        ? "Top domestic (India) customers, including intercompany; amount = AccessableValue (assessable)."
                        : "Top domestic (India) customers, excl. intercompany; amount = AccessableValue (assessable).")
                    : (includeIntercompany
                        ? "Top domestic (India) customers, including intercompany; amount = BillAMount."
                        : "Top domestic (India) customers, excl. intercompany; amount = BillAMount."),
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    /// <summary>
    /// Top suppliers (default 10; use top=50 for contact list) with Contact/Email from ledger master.
    /// </summary>
    [HttpGet("top-suppliers")]
    public async Task<IActionResult> GetTopSuppliers(
        [FromQuery] string company = "All Companies",
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] int top = 10,
        [FromQuery] bool refresh = false,
        [FromQuery] bool includeIntercompany = false)
    {
        try
        {
            var (from, to) = ResolveQueryDates(dateFrom, dateTo);
            var result = await _salesDashboard.GetTopSuppliersAsync(company, from, to, top, refresh, includeIntercompany);
            return Ok(new
            {
                items = result.Items,
                company,
                includeIntercompany,
                dateFrom = from.ToString("yyyy-MM-dd"),
                dateTo = to.ToString("yyyy-MM-dd"),
                top,
                source = result.Source,
                note = includeIntercompany
                    ? "Top suppliers including InterGroup='Intergroup' · contact/email from ledger master."
                    : "Top suppliers excl. InterGroup='Intergroup' · contact/email from ledger master.",
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    /// <summary>
    /// Progressive sections: kpis | charts | tables | all.
    /// First section call loads ERP ledger into cache; later sections reuse it.
    /// </summary>
    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(
        [FromQuery] string company = "All Companies",
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] int rptType = 0,
        [FromQuery] string category = "Sales",
        [FromQuery] string section = "all",
        [FromQuery] bool refresh = false)
    {
        try
        {
            var (from, to) = ResolveQueryDates(dateFrom, dateTo);

            if (rptType is < 0 or > 2)
                return BadRequest(new { message = "rptType must be 0 (Summary), 1 (Detail), or 2 (Date Summary)." });

            if (!string.Equals(category, "Sales", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(category, "Purchase", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new { message = "category must be Sales or Purchase." });
            }

            var data = await _salesDashboard.GetDashboardSectionAsync(
                company,
                from,
                to,
                rptType,
                category,
                section,
                refresh);

            return Ok(data);
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    /// <summary>
    /// Sales / Purchase month-on-month from vw_*_EBIDTA (same Amount basis as KPI totals).
    /// </summary>
    [HttpGet("monthly-trend")]
    public async Task<IActionResult> GetMonthlyTrend(
        [FromQuery] string company = "All Companies",
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] string category = "Sales",
        [FromQuery] bool refresh = false,
        [FromQuery] bool includeIntercompany = false)
    {
        try
        {
            if (!string.Equals(category, "Sales", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(category, "Purchase", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new { message = "category must be Sales or Purchase." });
            }

            var (from, to) = ResolveQueryDates(dateFrom, dateTo);
            var data = await _salesDashboard.GetMonthlyTrendAsync(
                company, from, to, category, refresh, includeIntercompany);
            var isPurchase = string.Equals(category, "Purchase", StringComparison.OrdinalIgnoreCase);
            return Ok(new
            {
                months = data.Months,
                totalAmount = data.TotalAmount,
                totalQuantity = data.TotalQuantity,
                averageRate = data.AverageRate,
                company,
                category = data.Category,
                includeIntercompany = data.IncludeIntercompany,
                dateFrom = data.DateFrom,
                dateTo = data.DateTo,
                source = data.Source,
                note = isPurchase
                    ? "Month-on-month Purchase from vw_Purchase_EBIDTA Amount (same basis as Purchase KPI totals)."
                    : "Month-on-month Sales from vw_Sales_EBIDTA Amount (same basis as Sales KPI totals).",
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    /// <summary>
    /// Excel download for Sales / Purchase month-on-month (same data as monthly-trend).
    /// </summary>
    [HttpGet("monthly-trend/excel")]
    public async Task<IActionResult> GetMonthlyTrendExcel(
        [FromQuery] string company = "All Companies",
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] string category = "Sales",
        [FromQuery] bool refresh = false,
        [FromQuery] bool includeIntercompany = false)
    {
        try
        {
            if (!string.Equals(category, "Sales", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(category, "Purchase", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new { message = "category must be Sales or Purchase." });
            }

            var (from, to) = ResolveQueryDates(dateFrom, dateTo);
            var data = await _salesDashboard.GetMonthlyTrendAsync(
                company, from, to, category, refresh, includeIntercompany);
            if (data.Months.Count == 0)
                return BadRequest(new { message = "Nothing to export for this period." });

            var bytes = SalesMomExcelBuilder.Build(data, company, includeIntercompany);
            var kind = string.Equals(data.Category, "Purchase", StringComparison.OrdinalIgnoreCase)
                ? "Purchase"
                : "Sales";
            var fileName = $"{kind}_MoM_{data.DateFrom}_{data.DateTo}.xlsx";
            return File(
                bytes,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                fileName);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    /// <summary>
    /// Live company inventory from WareHouse ∪ Item (Store), Deptt RM/SF/FG.
    /// Supports multi-company via the Sales Dashboard company filter.
    /// </summary>
    [HttpGet("inventory")]
    public async Task<IActionResult> GetInventory(
        [FromQuery] string company = "All Companies",
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] bool refresh = false)
    {
        try
        {
            var to = ToCalendarDate(dateTo) ?? DateTime.Today;
            var data = await _salesDashboard.GetInventoryValuationAsync(company, to, refresh);
            return Ok(new
            {
                companies = data.Companies,
                items = data.Items,
                companyCount = data.CompanyCount,
                itemCount = data.ItemCount,
                totalQuantity = data.TotalQuantity,
                totalValueLacs = data.TotalValueLacs,
                totalValueAmount = data.TotalValueAmount,
                company,
                asOfDate = data.AsOfDate,
                stockMonth = data.StockMonth,
                source = data.Source,
                note = "Live WareHouse ∪ Item stock (Deptt RM/SF/FG). Item.StkInHand appears as WareHouseName=Store. Multi-company via company filter.",
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    /// <summary>
    /// Excel download for live inventory (By Company + By Item sheets).
    /// </summary>
    [HttpGet("inventory/excel")]
    public async Task<IActionResult> GetInventoryExcel(
        [FromQuery] string company = "All Companies",
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] bool refresh = false)
    {
        try
        {
            var to = ToCalendarDate(dateTo) ?? DateTime.Today;
            var data = await _salesDashboard.GetInventoryValuationAsync(company, to, refresh);
            if (data.Companies.Count == 0 && data.Items.Count == 0)
                return BadRequest(new { message = "Nothing to export for this selection." });

            var bytes = SalesInventoryExcelBuilder.Build(data, company);
            var fileName = $"Inventory_Valuation_{data.AsOfDate}.xlsx";
            return File(
                bytes,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                fileName);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    /// <summary>
    /// Intercompany sales by product (Domestic / Export), excluding same-company inter-unit transfers.
    /// </summary>
    [HttpGet("intercompany-sales")]
    public async Task<IActionResult> GetIntercompanySales(
        [FromQuery] string company = "All Companies",
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] bool refresh = false)
    {
        try
        {
            var (from, to) = ResolveQueryDates(dateFrom, dateTo);
            var data = await _salesDashboard.GetIntercompanySalesProductsAsync(company, from, to, refresh);
            return Ok(new
            {
                items = data.Items,
                totalQuantity = data.TotalQuantity,
                totalAmount = data.TotalAmount,
                company = data.Company,
                dateFrom = data.DateFrom,
                dateTo = data.DateTo,
                source = data.Source,
                note = data.Note,
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    /// <summary>
    /// Intercompany purchases by product (Domestic / Import), excluding same-company inter-unit transfers.
    /// </summary>
    [HttpGet("intercompany-purchases")]
    public async Task<IActionResult> GetIntercompanyPurchases(
        [FromQuery] string company = "All Companies",
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] bool refresh = false)
    {
        try
        {
            var (from, to) = ResolveQueryDates(dateFrom, dateTo);
            var data = await _salesDashboard.GetIntercompanyPurchaseProductsAsync(company, from, to, refresh);
            return Ok(new
            {
                items = data.Items,
                totalQuantity = data.TotalQuantity,
                totalAmount = data.TotalAmount,
                company = data.Company,
                dateFrom = data.DateFrom,
                dateTo = data.DateTo,
                source = data.Source,
                note = data.Note,
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    /// <summary>
    /// FIBC production month-on-month (BagPCS / BagWt) from VW_FIBCBagwiseProduction.
    /// </summary>
    [HttpGet("fibc-production-monthly")]
    public async Task<IActionResult> GetFibcProductionMonthly(
        [FromQuery] string company = "All Companies",
        [FromQuery] DateTime? dateFrom = null,
        [FromQuery] DateTime? dateTo = null,
        [FromQuery] bool refresh = false)
    {
        try
        {
            var (from, to) = ResolveQueryDates(dateFrom, dateTo);
            var data = await _salesDashboard.GetFibcProductionMonthlyAsync(company, from, to, refresh);
            return Ok(new
            {
                months = data.Months,
                byBagType = data.ByBagType,
                totalPcs = data.TotalPcs,
                totalWt = data.TotalWt,
                company,
                dateFrom = data.DateFrom,
                dateTo = data.DateTo,
                source = data.Source,
                note = "FIBC bag production month-on-month from VW_FIBCBagwiseProduction.",
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    private static bool IsAccessibleValueBasis(string? valueBasis) =>
        !string.IsNullOrWhiteSpace(valueBasis)
        && (valueBasis.Equals("accessible", StringComparison.OrdinalIgnoreCase)
            || valueBasis.Equals("accessable", StringComparison.OrdinalIgnoreCase)
            || valueBasis.Equals("assessable", StringComparison.OrdinalIgnoreCase)
            || valueBasis.Equals("taxable", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Calendar dates for filters. UTC midnight from query binding (e.g. 2026-10-01Z)
    /// must not shift to the previous local day via .Date.
    /// </summary>
    private static (DateTime From, DateTime To) ResolveQueryDates(DateTime? dateFrom, DateTime? dateTo)
    {
        var from = ToCalendarDate(dateFrom) ?? new DateTime(DateTime.Today.Year, 4, 1);
        var to = ToCalendarDate(dateTo) ?? DateTime.Today;
        if (to < from)
            (from, to) = (to, from);
        return (from, to);
    }

    private static DateTime? ToCalendarDate(DateTime? value)
    {
        if (value is null) return null;
        var d = value.Value;
        // Date-only query strings often bind as UTC midnight; use the Y-M-D components as-is.
        if (d.Kind == DateTimeKind.Utc && d.TimeOfDay == TimeSpan.Zero)
            return new DateTime(d.Year, d.Month, d.Day, 0, 0, 0, DateTimeKind.Unspecified);
        return d.Kind == DateTimeKind.Utc
            ? d.ToLocalTime().Date
            : d.Date;
    }
}
