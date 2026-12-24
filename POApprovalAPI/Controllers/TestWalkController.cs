using Microsoft.AspNetCore.Mvc;
using POApprovalAPI.Services;

namespace POApprovalAPI.Controllers;

[ApiController]
[Route("api/test-walk")]
public class TestWalkController : ControllerBase
{
    private readonly TestWalkService _service;

    public TestWalkController(TestWalkService service) => _service = service;

    [HttpGet("status")]
    public async Task<IActionResult> Status([FromQuery] string? walk, CancellationToken ct)
    {
        var dated = string.Equals(walk, "dated", StringComparison.OrdinalIgnoreCase);
        var proofs = await _service.ProofsAsync(ct, dated);
        if (!dated) return Ok(new { proofs });
        var baseDate = await _service.WalkBaseDateAsync(ct);
        return Ok(new { proofs, baseDate = baseDate.ToString("yyyy-MM-dd") });
    }

    [HttpGet("purchase-sr")]
    public async Task<IActionResult> PurchaseSr(CancellationToken ct)
    {
        var srNo = await _service.PurchaseSrNoAsync(ct);
        return srNo == null ? NotFound(new { message = "Purchase P1 is not posted." }) : Ok(new { srNo });
    }

    [HttpPost("refuse")]
    public async Task<IActionResult> Refuse([FromQuery] string proof, CancellationToken ct)
    {
        var result = await _service.ConfirmRefuseAsync(proof ?? "", ct);
        return result.Ok ? Ok(new { message = result.Message }) : BadRequest(new { message = result.Message });
    }

    [HttpPost("bail-gate")]
    public async Task<IActionResult> BailGate(CancellationToken ct)
    {
        await _service.PrepareBailGateAsync(ct);
        var gateDate = (await _service.WalkBaseDateAsync(ct)).AddDays(-1);
        return Ok(new { message = $"Bail gate for {gateDate:dd-MM-yyyy} is ready. Stock was not moved." });
    }
}
