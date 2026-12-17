using Microsoft.AspNetCore.Mvc;
using POApprovalAPI.Models;
using POApprovalAPI.Services;

namespace POApprovalAPI.Controllers;

[ApiController]
[Route("api/mrn")]
public class MrnController : ControllerBase
{
    private readonly MrnService _service;
    private readonly MrnRollMaterialService _rolls;
    private readonly StockAnalysisService _companies;

    public MrnController(MrnService service, MrnRollMaterialService rolls, StockAnalysisService companies)
    {
        _service = service;
        _rolls = rolls;
        _companies = companies;
    }

    [HttpGet("companies")]
    public async Task<IActionResult> Companies(CancellationToken ct)
    {
        try
        {
            return Ok(await _companies.GetCompaniesAsync(ct));
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("godowns")]
    public async Task<IActionResult> Godowns([FromQuery] string companyName, CancellationToken ct)
    {
        try
        {
            return Ok(await _service.GetGodownsAsync(companyName, ct));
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

    [HttpPost("search")]
    public async Task<IActionResult> Search([FromBody] MrnSearchRequest request, CancellationToken ct)
    {
        try
        {
            return Ok(await _service.SearchAsync(request, ct));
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

    [HttpGet("{srNo}")]
    public async Task<IActionResult> Get(string srNo, [FromQuery] string? loadMode, CancellationToken ct)
    {
        try
        {
            var row = await _service.GetBySrNoAsync(srNo, loadMode, ct);
            if (row == null)
                return NotFound(new { message = "MRN not found." });
            return Ok(row);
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

    [HttpPost("{srNo}/godowns")]
    public async Task<IActionResult> SaveGodowns(string srNo, [FromBody] MrnGodownSaveRequest request, CancellationToken ct)
    {
        try
        {
            var result = await _service.SaveGodownsAsync(srNo, request, ct);
            if (!result.Success)
                return BadRequest(result);
            return Ok(result);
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

    [HttpGet("{srNo}/roll-material")]
    public async Task<IActionResult> RollMaterialSummary(string srNo, CancellationToken ct)
    {
        try
        {
            var row = await _rolls.GetSummaryAsync(srNo, ct);
            if (row == null)
                return NotFound(new { message = "MRN not found." });
            return Ok(row);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("roll-material/despatch-rolls")]
    public async Task<IActionResult> DespatchRolls(
        [FromQuery] string companyName,
        [FromQuery] string billNo,
        [FromQuery] string itemCode,
        [FromQuery] string loomType,
        CancellationToken ct)
    {
        try
        {
            return Ok(await _rolls.ListInternalDespatchRollsAsync(companyName, billNo, itemCode, loomType, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{srNo}/roll-material/despatch")]
    public async Task<IActionResult> SaveDespatchRolls(string srNo, [FromBody] MrnRollMaterialDespatchSaveRequest request, CancellationToken ct)
    {
        try
        {
            var (ok, message) = await _rolls.SaveInternalDespatchRollsAsync(srNo, request, ct);
            if (!ok)
                return BadRequest(new { message });
            return Ok(new { message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}