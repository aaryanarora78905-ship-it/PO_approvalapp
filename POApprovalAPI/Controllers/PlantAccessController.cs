using Microsoft.AspNetCore.Mvc;
using POApprovalAPI.Services;

namespace POApprovalAPI.Controllers;

[ApiController]
[Route("api/plant-access")]
public class PlantAccessController : ControllerBase
{
    private readonly PlantAccessService _access;

    public PlantAccessController(PlantAccessService access) => _access = access;

    /// <summary>
    /// ERP-aligned plant module rights for the portal (Loom / Cutting / Plant Consumption).
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] string? username, CancellationToken ct)
    {
        try
        {
            return Ok(await _access.ResolveAsync(username, ct));
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
