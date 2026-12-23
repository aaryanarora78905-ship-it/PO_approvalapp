using Microsoft.AspNetCore.Mvc;
using POApprovalAPI.Services;

namespace POApprovalAPI.Controllers;

[ApiController]
[Route("api/on-account-outstanding")]
public class OnAccountOutstandingController : ControllerBase
{
    private readonly OnAccountOutstandingService _service;

    public OnAccountOutstandingController(OnAccountOutstandingService service)
    {
        _service = service;
    }

    [HttpGet("companies")]
    public async Task<IActionResult> GetCompanies(CancellationToken ct)
    {
        try
        {
            var companies = await _service.GetCompaniesAsync(ct);
            return Ok(companies);
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet]
    public async Task<IActionResult> GetReport(
        [FromQuery] int? companyId = null,
        [FromQuery] string? asOnDate = null,
        [FromQuery] string? category = "all",
        [FromQuery] string? search = null,
        [FromQuery] bool excludeInterCompany = true,
        [FromQuery] bool onlyWithOnAccount = true,
        [FromQuery] bool refresh = false,
        [FromQuery] string? group = null,
        CancellationToken ct = default)
    {
        DateTime? parsedDate = null;
        if (!string.IsNullOrWhiteSpace(asOnDate))
        {
            if (!DateTime.TryParse(asOnDate, out var dt))
                return BadRequest(new { message = "Invalid asOnDate format. Use YYYY-MM-DD." });
            parsedDate = dt.Date;
        }

        try
        {
            var report = await _service.GetReportAsync(
                companyId,
                parsedDate,
                category,
                search,
                excludeInterCompany,
                onlyWithOnAccount,
                refresh,
                group,
                ct);
            return Ok(report);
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
}
