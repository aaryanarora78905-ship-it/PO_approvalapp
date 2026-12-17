using Microsoft.AspNetCore.Mvc;
using POApprovalAPI.Services;

namespace POApprovalAPI.Controllers;

[ApiController]
[Route("api/rm-reports")]
public class RmAutoMailReportController : ControllerBase
{
    private readonly RmAutoMailReportService _service;

    public RmAutoMailReportController(RmAutoMailReportService service)
    {
        _service = service;
    }

    [HttpGet("stock")]
    public async Task<IActionResult> Stock(CancellationToken ct)
    {
        try
        {
            return Ok(await _service.GetStockReportAsync(ct));
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("weekly-consumed")]
    public async Task<IActionResult> WeeklyConsumed(CancellationToken ct)
    {
        try
        {
            return Ok(await _service.GetWeeklyConsumedReportAsync(ct));
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
