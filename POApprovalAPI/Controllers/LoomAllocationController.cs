using Microsoft.AspNetCore.Mvc;
using POApprovalAPI.Models;
using POApprovalAPI.Services;

namespace POApprovalAPI.Controllers;

/// <summary>ERP Allocation Master (Prod_LoomAlocationMaster) gated on ERP Cr/Up/Del/DisLoomMaster.</summary>
[ApiController]
[Route("api/plant-production/loom-allocation")]
public class LoomAllocationController : ControllerBase
{
    private readonly LoomAllocationService _service;
    private readonly PlantAccessService _access;

    public LoomAllocationController(LoomAllocationService service, PlantAccessService access)
    {
        _service = service;
        _access = access;
    }

    [HttpGet]
    public Task<IActionResult> List(
        [FromQuery] string companyName,
        [FromQuery] string? username,
        [FromQuery] bool activeOnly = true,
        CancellationToken ct = default) =>
        Run(username, LoomAllocationAction.View, () => _service.ListAsync(companyName, activeOnly, ct), ct);

    [HttpGet("orders")]
    public Task<IActionResult> Orders(
        [FromQuery] string companyName,
        [FromQuery] string? username,
        [FromQuery] string? party,
        CancellationToken ct = default) =>
        Run(username, LoomAllocationAction.View, () => _service.OrdersForPartyAsync(companyName, party, ct), ct);

    [HttpGet("allocated")]
    public Task<IActionResult> Allocated(
        [FromQuery] string companyName,
        [FromQuery] string? username,
        [FromQuery] DateTime date,
        CancellationToken ct = default) =>
        Run(username, LoomAllocationAction.View, () => _service.AllocatedOnAsync(companyName, date, ct), ct);

    [HttpPost]
    public async Task<IActionResult> Save([FromBody] LoomAllocationSaveRequest request, CancellationToken ct)
    {
        try
        {
            await _access.EnsureCanLoomAllocationAsync(request.UserName, LoomAllocationAction.Create, ct);
            return Ok(await _service.SaveAsync(request, ct));
        }
        catch (LoomAllocationConfirmException ex)
        {
            return Conflict(new { message = ex.Message, needsConfirm = true, looms = ex.Looms });
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpPut("{srNo:int}")]
    public Task<IActionResult> Update(int srNo, [FromBody] LoomAllocationUpdateRequest request, CancellationToken ct) =>
        Run(request.UserName, LoomAllocationAction.Update, () => _service.UpdateAsync(srNo, request, ct), ct);

    [HttpDelete("{srNo:int}")]
    public Task<IActionResult> Delete(int srNo, [FromBody] LoomAllocationDeleteRequest request, CancellationToken ct) =>
        Run(request.UserName, LoomAllocationAction.Delete, () => _service.DeleteAsync(srNo, request, ct), ct);

    private async Task<IActionResult> Run<T>(string? username, LoomAllocationAction action, Func<Task<T>> work, CancellationToken ct)
    {
        try
        {
            await _access.EnsureCanLoomAllocationAsync(username, action, ct);
            return Ok(await work());
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }
}
