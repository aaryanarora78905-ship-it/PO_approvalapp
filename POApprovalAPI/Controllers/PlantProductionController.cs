using Microsoft.AspNetCore.Mvc;
using POApprovalAPI.Models;
using POApprovalAPI.Services;

namespace POApprovalAPI.Controllers;

[ApiController]
[Route("api/plant-production")]
public class PlantProductionController : ControllerBase
{
    private readonly PlantProductionService _service;
    private readonly PlantAccessService _access;

    public PlantProductionController(PlantProductionService service, PlantAccessService access)
    {
        _service = service;
        _access = access;
    }

    [HttpGet("loom")]
    public async Task<IActionResult> Loom(
        [FromQuery] string company,
        [FromQuery] DateTime date,
        [FromQuery] string? username,
        CancellationToken ct)
    {
        try
        {
            await _access.EnsureCanAccessLoomAsync(username, requireCreate: false, ct);
            return Ok(await _service.GetLoomSetupAsync(company, date, ct));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("loom/recent")]
    public async Task<IActionResult> LoomRecent(
        [FromQuery] string company,
        [FromQuery] DateTime date,
        [FromQuery] string? username,
        CancellationToken ct)
    {
        try
        {
            await _access.EnsureCanAccessLoomAsync(username, requireCreate: false, ct);
            return Ok(await _service.RecentLoomAsync(company, date, ct));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("loom/register")]
    public async Task<IActionResult> LoomRegister(
        [FromQuery] DateTime from,
        [FromQuery] DateTime to,
        [FromQuery] string? company,
        [FromQuery] string? username,
        [FromQuery] bool viewAll,
        CancellationToken ct)
    {
        try
        {
            await _access.EnsureCanAccessLoomAsync(username, requireCreate: false, ct);
            var access = await _access.ResolveAsync(username, ct);
            var effectiveViewAll = viewAll && access.CanViewAllUnits;
            return Ok(await _service.LoomRegisterAsync(company, from, to, username, effectiveViewAll, ct));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("loom/entry")]
    public async Task<IActionResult> LoomEntry(
        [FromQuery] string company,
        [FromQuery] int id,
        [FromQuery] string? username,
        CancellationToken ct)
    {
        try
        {
            await _access.EnsureCanAccessLoomAsync(username, requireCreate: false, ct);
            return Ok(await _service.LoomEntryAsync(company, id, ct));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("loom/save")]
    public async Task<IActionResult> SaveLoom([FromBody] LoomSaveRequest request, CancellationToken ct)
    {
        try
        {
            await _access.EnsureCanAccessLoomAsync(request.UserName, requireCreate: true, ct);
            return Ok(await _service.SaveLoomAsync(request, ct));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("loom/delete")]
    public async Task<IActionResult> DeleteLoom([FromBody] ProductionDeleteRequest request, CancellationToken ct)
    {
        try
        {
            var access = await _access.ResolveAsync(request.UserName, ct);
            if (!access.CanDeleteLoomEntry && !access.CanCreateLoomEntry)
                return StatusCode(403, new { message = "No ERP right to delete Loom Entry (DelLoomEntry / CrLoomEntry)." });
            await _service.DeleteLoomAsync(request, ct);
            return Ok(new { ok = true });
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("lamination-rolls")]
    public async Task<IActionResult> LaminationRolls(
        [FromQuery] string company,
        [FromQuery] DateTime date,
        [FromQuery] string? username,
        CancellationToken ct)
    {
        try
        {
            // Same gate as plant production entry shell (loom right covers loom family panels).
            await _access.EnsureCanAccessLoomAsync(username, requireCreate: false, ct);
            return Ok(await _service.GetLaminationRollsAsync(company, date, ct));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("lamination/materials")]
    public async Task<IActionResult> LaminationMaterials([FromQuery] string company, [FromQuery] string? username, CancellationToken ct)
    {
        try
        {
            await _access.EnsureCanAccessLoomAsync(username, requireCreate: false, ct);
            return Ok(await _service.GetLaminationMaterialsAsync(company, ct));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("lamination/recent")]
    public async Task<IActionResult> LaminationRecent(
        [FromQuery] string company,
        [FromQuery] DateTime date,
        [FromQuery] string? username,
        CancellationToken ct)
    {
        try
        {
            await _access.EnsureCanAccessLoomAsync(username, requireCreate: false, ct);
            return Ok(await _service.RecentLaminationAsync(company, date, ct));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("lamination/save")]
    public async Task<IActionResult> SaveLamination([FromBody] LaminationSaveRequest request, CancellationToken ct)
    {
        try
        {
            await _access.EnsureCanAccessLoomAsync(request.UserName, requireCreate: true, ct);
            return Ok(await _service.SaveLaminationAsync(request, ct));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("needle")]
    public async Task<IActionResult> Needle(
        [FromQuery] string company,
        [FromQuery] DateTime date,
        [FromQuery] string? username,
        CancellationToken ct)
    {
        try
        {
            await _access.EnsureCanAccessLoomAsync(username, requireCreate: false, ct);
            return Ok(await _service.GetNeedleSetupAsync(company, date, ct));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("needle/recent")]
    public async Task<IActionResult> NeedleRecent(
        [FromQuery] string company,
        [FromQuery] DateTime date,
        [FromQuery] string? username,
        CancellationToken ct)
    {
        try
        {
            await _access.EnsureCanAccessLoomAsync(username, requireCreate: false, ct);
            return Ok(await _service.RecentNeedleAsync(company, date, ct));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("needle/save")]
    public async Task<IActionResult> SaveNeedle([FromBody] NeedleSaveRequest request, CancellationToken ct)
    {
        try
        {
            await _access.EnsureCanAccessLoomAsync(request.UserName, requireCreate: true, ct);
            return Ok(await _service.SaveNeedleAsync(request, ct));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("needle/delete")]
    public async Task<IActionResult> DeleteNeedle([FromBody] ProductionDeleteRequest request, CancellationToken ct)
    {
        try
        {
            var access = await _access.ResolveAsync(request.UserName, ct);
            if (!access.CanDeleteLoomEntry && !access.CanCreateLoomEntry)
                return StatusCode(403, new { message = "No ERP right to delete Needle Loom Entry (DelLoomEntry / CrLoomEntry)." });
            await _service.DeleteNeedleAsync(request, ct);
            return Ok(new { ok = true });
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("cutting/recent")]
    public async Task<IActionResult> CuttingRecent(
        [FromQuery] string company,
        [FromQuery] DateTime date,
        [FromQuery] string? username,
        CancellationToken ct)
    {
        try
        {
            await _access.EnsureCanAccessCuttingAsync(username, requireCreate: false, ct);
            return Ok(await _service.RecentCuttingAsync(company, date, ct));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("cutting/register")]
    public async Task<IActionResult> CuttingRegister(
        [FromQuery] DateTime from,
        [FromQuery] DateTime to,
        [FromQuery] string? company,
        [FromQuery] string? username,
        [FromQuery] bool viewAll,
        CancellationToken ct)
    {
        try
        {
            await _access.EnsureCanAccessCuttingAsync(username, requireCreate: false, ct);
            var access = await _access.ResolveAsync(username, ct);
            var effectiveViewAll = viewAll && access.CanViewAllUnits;
            return Ok(await _service.CuttingRegisterAsync(company, from, to, username, effectiveViewAll, ct));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("cutting/rolls")]
    public async Task<IActionResult> CuttingRolls(
        [FromQuery] string company,
        [FromQuery] string? warehouse,
        [FromQuery] string? rollType,
        [FromQuery] string? username,
        CancellationToken ct)
    {
        try
        {
            await _access.EnsureCanAccessCuttingAsync(username, requireCreate: false, ct);
            return Ok(await _service.CuttingRollsAsync(
                company,
                warehouse ?? "Cutting Godown",
                rollType ?? "Loom",
                ct));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPost("cutting/save")]
    public async Task<IActionResult> SaveCutting([FromBody] CuttingSaveRequest request, CancellationToken ct)
    {
        try
        {
            await _access.EnsureCanAccessCuttingAsync(request.UserName, requireCreate: true, ct);
            return Ok(await _service.SaveCuttingAsync(request, ct));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }
}
