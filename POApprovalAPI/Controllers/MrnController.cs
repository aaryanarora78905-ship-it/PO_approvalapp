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
    private readonly MrnPostService _post;
    private readonly MrnScreenService _screens;
    private readonly StockAnalysisService _companies;

    public MrnController(MrnService service, MrnRollMaterialService rolls, MrnPostService post, MrnScreenService screens, StockAnalysisService companies)
    {
        _service = service;
        _rolls = rolls;
        _post = post;
        _screens = screens;
        _companies = companies;
    }

    [HttpGet("years")]
    public async Task<IActionResult> Years(CancellationToken ct)
    {
        try { return Ok(await _screens.YearsAsync(ct)); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("cancel-screen")]
    public async Task<IActionResult> CancelScreen(
        [FromQuery] string companyName, [FromQuery] string? year, [FromQuery] string? reportType,
        [FromQuery] string? category, [FromQuery] string? subCategory, CancellationToken ct)
    {
        try { return Ok(await _screens.CancelScreenAsync(companyName, year, reportType, category, subCategory, ct)); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("screen-detail")]
    public async Task<IActionResult> ScreenDetail([FromQuery] string srNo, [FromQuery] string companyName, CancellationToken ct)
    {
        try
        {
            var row = await _screens.DetailAsync(srNo, companyName, ct);
            if (row == null) return NotFound(new { message = "MRN not found." });
            return Ok(row);
        }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("bill-date-list")]
    public async Task<IActionResult> BillDateList([FromQuery] string companyName, [FromQuery] string? year, CancellationToken ct)
    {
        try { return Ok(await _screens.BillDateListAsync(companyName, year, ct)); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("cancellation-requests")]
    public async Task<IActionResult> CancellationRequests([FromQuery] string companyName, CancellationToken ct)
    {
        try { return Ok(await _screens.CancellationRequestsAsync(companyName, ct)); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("cancellation-requests")]
    public async Task<IActionResult> SaveCancellationRequest([FromBody] MrnRequestSave request, CancellationToken ct)
    {
        try
        {
            var result = await _screens.SaveCancellationRequestAsync(request, ct);
            return result.Success ? Ok(result) : BadRequest(result);
        }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPut("cancellation-requests")]
    public async Task<IActionResult> UpdateCancellationRequest([FromBody] MrnRequestSave request, CancellationToken ct)
    {
        try
        {
            var result = await _screens.UpdateCancellationRequestAsync(request, ct);
            return result.Success ? Ok(result) : BadRequest(result);
        }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpDelete("cancellation-requests/{srNo:int}")]
    public async Task<IActionResult> DeleteCancellationRequest(int srNo, [FromQuery] string companyName, CancellationToken ct)
    {
        try
        {
            var result = await _screens.DeleteCancellationRequestAsync(srNo, companyName, ct);
            return result.Success ? Ok(result) : BadRequest(result);
        }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("modification-requests")]
    public async Task<IActionResult> ModificationRequests([FromQuery] string companyName, CancellationToken ct)
    {
        try { return Ok(await _screens.ModificationRequestsAsync(companyName, ct)); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("modification-requests")]
    public async Task<IActionResult> SaveModificationRequest([FromBody] MrnRequestSave request, CancellationToken ct)
    {
        try
        {
            var result = await _screens.SaveModificationRequestAsync(request, ct);
            return result.Success ? Ok(result) : BadRequest(result);
        }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPut("modification-requests")]
    public async Task<IActionResult> UpdateModificationRequest([FromBody] MrnRequestSave request, CancellationToken ct)
    {
        try
        {
            var result = await _screens.UpdateModificationRequestAsync(request, ct);
            return result.Success ? Ok(result) : BadRequest(result);
        }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpDelete("modification-requests/{srNo:int}")]
    public async Task<IActionResult> DeleteModificationRequest(int srNo, [FromQuery] string companyName, CancellationToken ct)
    {
        try
        {
            var result = await _screens.DeleteModificationRequestAsync(srNo, companyName, ct);
            return result.Success ? Ok(result) : BadRequest(result);
        }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("send-to-ho")]
    public async Task<IActionResult> SendToHo(
        [FromQuery] string companyName, [FromQuery] string? reportType,
        [FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken ct)
    {
        try { return Ok(await _screens.SendHoAsync(companyName, reportType, from, to, ct)); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("send-to-ho")]
    public async Task<IActionResult> SaveSendToHo([FromBody] MrnSendHoSave request, CancellationToken ct)
    {
        try
        {
            var result = await _screens.SaveSendHoAsync(request, ct);
            return result.Success ? Ok(result) : BadRequest(result);
        }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("lookups")]
    public async Task<IActionResult> Lookups([FromQuery] string companyName, CancellationToken ct)
    {
        try
        {
            return Ok(await _post.LookupsAsync(companyName, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("internal-rolls")]
    public async Task<IActionResult> InternalRolls(
        [FromQuery] string companyName, [FromQuery] string billNo, [FromQuery] string itemCode, [FromQuery] string loomType, CancellationToken ct)
    {
        var (rolls, message) = await _post.InternalRollsAsync(companyName, billNo, itemCode, loomType, ct);
        return Ok(new { rolls, message });
    }

    [HttpPost("post")]
    public async Task<IActionResult> Post([FromBody] MrnPostRequest request, CancellationToken ct)
    {
        try
        {
            var result = await _post.PostAsync(request, ct);
            if (!result.Success)
                return BadRequest(result);
            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{srNo}/uncancel")]
    public async Task<IActionResult> Uncancel(string srNo, [FromBody] MrnCancelRequest request, CancellationToken ct)
    {
        try
        {
            var result = await _post.UncancelAsync(srNo, request, ct);
            if (!result.Success)
                return BadRequest(result);
            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{srNo}/cancel")]
    public async Task<IActionResult> Cancel(string srNo, [FromBody] MrnCancelRequest request, CancellationToken ct)
    {
        try
        {
            var result = await _post.CancelAsync(srNo, request, ct);
            if (!result.Success)
                return BadRequest(result);
            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{srNo}/bill-date")]
    public async Task<IActionResult> BillDate(string srNo, [FromBody] MrnBillDateRequest request, CancellationToken ct)
    {
        try
        {
            var result = await _post.ChangeBillDateAsync(srNo, request, ct);
            if (!result.Success)
                return BadRequest(result);
            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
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