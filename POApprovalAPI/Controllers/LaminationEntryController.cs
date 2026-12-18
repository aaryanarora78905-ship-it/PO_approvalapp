using Microsoft.AspNetCore.Mvc;
using POApprovalAPI.Models;
using POApprovalAPI.Services;

namespace POApprovalAPI.Controllers;

[ApiController]
[Route("api/lamination")]
public class LaminationEntryController : ControllerBase
{
    private readonly LaminationEntryService _service;

    public LaminationEntryController(LaminationEntryService service) => _service = service;

    [HttpGet("rolls")]
    public async Task<IActionResult> Rolls([FromQuery] string companyName, [FromQuery] DateTime date, CancellationToken ct)
    {
        try
        {
            return Ok(await _service.RollsAsync(companyName, date, ct));
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost]
    public async Task<IActionResult> Save([FromBody] LaminationSaveRequest request, CancellationToken ct)
    {
        try
        {
            var saved = await _service.SaveGridAsync(request, ct);
            return Ok(saved);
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
