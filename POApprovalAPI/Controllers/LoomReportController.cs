using Microsoft.AspNetCore.Mvc;
using POApprovalAPI.Services;

namespace POApprovalAPI.Controllers;

[ApiController]
[Route("api/loom-report")]
public class LoomReportController : ControllerBase
{
    private readonly PlantAccessService _access;

    public LoomReportController(PlantAccessService access)
    {
        _access = access;
    }

    [HttpGet("access")]
    public async Task<IActionResult> Access([FromQuery] string? username, CancellationToken ct)
    {
        var plant = await _access.ResolveAsync(username, ct);
        return Ok(new
        {
            canViewAll = plant.CanViewAllUnits,
            canViewAllUnits = plant.CanViewAllUnits,
            canAccessLoomEntry = plant.CanAccessLoomEntry,
            canAccessCuttingEntry = plant.CanAccessCuttingEntry,
            canAccessPlantReports = plant.CanAccessPlantReports,
            isProductionAdmin = plant.IsProductionAdmin,
        });
    }
}
