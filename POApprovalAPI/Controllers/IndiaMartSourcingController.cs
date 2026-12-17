using Microsoft.AspNetCore.Mvc;
using POApprovalAPI.Models;
using POApprovalAPI.Services;

namespace POApprovalAPI.Controllers;

[ApiController]
[Route("api/indiamart-sourcing")]
public sealed class IndiaMartSourcingController : ControllerBase
{
    private readonly IndiaMartSourcingService _data;
    private readonly IndiaMartPortalService _portal;
    private readonly IConfiguration _configuration;

    public IndiaMartSourcingController(
        IndiaMartSourcingService data,
        IndiaMartPortalService portal,
        IConfiguration configuration)
    {
        _data = data;
        _portal = portal;
        _configuration = configuration;
    }

    [HttpGet("indents")]
    public async Task<IActionResult> SearchIndents([FromQuery] string? q, CancellationToken ct)
    {
        if (!IsEnabled())
            return StatusCode(503, new { message = "IndiaMART sourcing is disabled." });

        var rows = await _data.SearchIndentsAsync(q, ct);
        return Ok(rows);
    }

    [HttpGet("indents/lines")]
    public async Task<IActionResult> GetIndentLines([FromQuery] string indentNo, CancellationToken ct)
    {
        if (!IsEnabled())
            return StatusCode(503, new { message = "IndiaMART sourcing is disabled." });
        if (string.IsNullOrWhiteSpace(indentNo))
            return BadRequest(new { message = "indentNo is required." });

        var rows = await _data.GetIndentLinesAsync(indentNo, ct);
        return Ok(rows);
    }

    [HttpPost("batch/start")]
    public async Task<IActionResult> StartBatch([FromBody] IndiaMartStartBatchRequest request, CancellationToken ct)
    {
        if (!IsAllowed(request.Username))
            return StatusCode(403, new { message = "You do not have access to IndiaMART sourcing." });

        try
        {
            return Ok(await _portal.StartBatchAsync(request, ct));
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("batch/{batchId}/resend-otp")]
    public async Task<IActionResult> ResendOtp(string batchId, [FromQuery] string username, CancellationToken ct)
    {
        if (!IsAllowed(username))
            return StatusCode(403, new { message = "You do not have access to IndiaMART sourcing." });

        try
        {
            return Ok(await _portal.ResendOtpAsync(batchId, ct));
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("batch/otp")]
    public async Task<IActionResult> SubmitOtp([FromBody] IndiaMartOtpRequest request, CancellationToken ct)
    {
        if (!IsAllowed(request.Username))
            return StatusCode(403, new { message = "You do not have access to IndiaMART sourcing." });

        try
        {
            return Ok(await _portal.SubmitOtpAsync(request, ct));
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("batch/{batchId}")]
    public IActionResult GetBatchStatus(string batchId, [FromQuery] string username)
    {
        if (!IsAllowed(username))
            return StatusCode(403, new { message = "You do not have access to IndiaMART sourcing." });

        try
        {
            return Ok(_portal.GetStatus(batchId));
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    private bool IsEnabled() => _configuration.GetValue("IndiaMartSourcing:Enabled", true);

    private bool IsAllowed(string? username)
    {
        if (!IsEnabled()) return false;
        var allowed = _configuration.GetSection("IndiaMartSourcing:AllowedUsers").Get<string[]>() ?? Array.Empty<string>();
        if (allowed.Length == 0) return !string.IsNullOrWhiteSpace(username);
        if (string.IsNullOrWhiteSpace(username)) return false;
        var key = username.Trim();
        return allowed.Any(u => string.Equals(u, key, StringComparison.OrdinalIgnoreCase));
    }
}