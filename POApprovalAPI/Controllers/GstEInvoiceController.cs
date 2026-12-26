using Microsoft.AspNetCore.Mvc;
using POApprovalAPI.Models;
using POApprovalAPI.Services;

namespace POApprovalAPI.Controllers;

/// <summary>GSTR-1 vs e-invoice file: fetch from the GST portal with the saved GSTR-2B login, then compare.</summary>
[ApiController]
[Route("api/Gst/einvoice")]
public class GstEInvoiceController : ControllerBase
{
    private const string NotAllowed = "Fetching from the GST portal is only available to the GST users.";

    private readonly Gstr1ReturnService _gstr1;
    private readonly GstPortalBrowserService _portal;
    private readonly IConfiguration _configuration;

    public GstEInvoiceController(Gstr1ReturnService gstr1, GstPortalBrowserService portal, IConfiguration configuration)
    {
        _gstr1 = gstr1;
        _portal = portal;
        _configuration = configuration;
    }

    public sealed record StartRequest(string? Gstin, DateTime Month, string? Username);

    [HttpGet("compare")]
    public async Task<IActionResult> Compare([FromQuery] string gstin, [FromQuery] DateTime month, [FromQuery] bool includeUnapproved = true)
    {
        try
        {
            return Ok(await _gstr1.CompareEInvoicesAsync(gstin, month, includeUnapproved));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    /// <summary>Whether GST is still preparing a large file for this GSTIN and month.</summary>
    [HttpGet("status")]
    public IActionResult Status([FromQuery] string gstin, [FromQuery] DateTime month) => Ok(_portal.EInvoiceStatus(gstin ?? "", month));

    [HttpPost("portal/start")]
    public Task<IActionResult> Start([FromBody] StartRequest request, CancellationToken ct) =>
        RunAsync(request.Username, () => _portal.StartEInvoiceAsync(request.Gstin ?? "", request.Month, ct));

    [HttpPost("portal/captcha")]
    public Task<IActionResult> Captcha([FromBody] GstPortalCaptchaRequest request, CancellationToken ct) =>
        RunAsync(request.Username, () => _portal.SubmitCaptchaAsync(request.SessionId, request.Captcha, ct));

    [HttpPost("portal/otp")]
    public Task<IActionResult> Otp([FromBody] GstPortalOtpRequest request, CancellationToken ct) =>
        RunAsync(request.Username, () => _portal.SubmitOtpAsync(request.SessionId, request.Otp, ct));

    private async Task<IActionResult> RunAsync(string? username, Func<Task<GstPortalStep>> action)
    {
        // Separate from GstBillReco:AllowedUsers, because that list also allows posting GSTR-2B journals.
        var allowed = _configuration.GetSection("EInvoice:AllowedUsers").Get<string[]>() ?? [];
        var name = (username ?? "").Trim();
        if (name.Length == 0 || !allowed.Any(x => string.Equals(x?.Trim(), name, StringComparison.OrdinalIgnoreCase)))
            return StatusCode(403, new { message = NotAllowed });
        try
        {
            return Ok(await action());
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
