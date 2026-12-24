using Microsoft.AspNetCore.Mvc;
using POApprovalAPI.Models;
using POApprovalAPI.Services;

namespace POApprovalAPI.Controllers;

[ApiController]
[Route("api/stock-analysis")]
public class StockAnalysisController : ControllerBase
{
    private readonly StockAnalysisService _service;

    public StockAnalysisController(StockAnalysisService service)
    {
        _service = service;
    }

    [HttpGet("companies")]
    public async Task<IActionResult> Companies(CancellationToken ct)
    {
        try
        {
            return Ok(await _service.GetCompaniesAsync(ct));
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("report")]
    public async Task<IActionResult> Report([FromBody] StockAnalysisQueryRequest request, CancellationToken ct)
    {
        try
        {
            return Ok(await _service.QueryReportAsync(request, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("deploy-book-fixes")]
    public async Task<IActionResult> DeployBookFixes(CancellationToken ct)
    {
        try
        {
            return Ok(new { steps = await _service.DeployBookFixesAsync(ct) });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("movement-audit")]
    public async Task<IActionResult> MovementAudit([FromBody] StockMovementAuditRequest? request, CancellationToken ct)
    {
        try
        {
            return Ok(await _service.AuditMovementSourcesAsync(request ?? new StockMovementAuditRequest(), ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("compare-roll-mail")]
    public async Task<IActionResult> CompareRollMail([FromBody] StockRollBookCompareRequest request, CancellationToken ct)
    {
        try
        {
            return Ok(await _service.CompareRollMailAsync(request, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("despatch-gap-split")]
    public async Task<IActionResult> DespatchGapSplit([FromQuery] string companyName, [FromQuery] string itemCode, CancellationToken ct)
    {
        try
        {
            return Ok(await _service.ExplainDespatchGapAsync(companyName, itemCode, ct));
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("godown-gap")]
    public async Task<IActionResult> GodownGap(
        [FromQuery] string companyName,
        [FromQuery] string itemCode,
        [FromQuery] DateTime earlier,
        [FromQuery] DateTime later,
        CancellationToken ct)
    {
        try
        {
            return Ok(await _service.CompareGapAcrossDatesAsync(companyName, itemCode, earlier, later, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("godown-vs-rolls")]
    public async Task<IActionResult> GodownVsRolls([FromQuery] string companyName, [FromQuery] string itemCode, CancellationToken ct)
    {
        try
        {
            return Ok(await _service.CompareGodownToRollCardsAsync(companyName, itemCode, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("cell")]
    public async Task<IActionResult> Cell([FromBody] StockAnalysisCellRequest request, CancellationToken ct)
    {
        try
        {
            return Ok(await _service.QueryCellAsync(request, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("detail")]
    public async Task<IActionResult> Detail([FromBody] StockAnalysisDetailRequest request, CancellationToken ct)
    {
        try
        {
            return Ok(await _service.QueryDetailAsync(request, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}