using Microsoft.AspNetCore.Mvc;
using POApprovalAPI.Services;

namespace POApprovalAPI.Controllers;

[ApiController]
[Route("api/sales-invoice-viewer")]
public class SalesInvoiceViewerController : ControllerBase
{
    private readonly SalesInvoiceViewerService _service;

    public SalesInvoiceViewerController(SalesInvoiceViewerService service)
    {
        _service = service;
    }

    [HttpGet("companies")]
    public async Task<IActionResult> Companies(CancellationToken ct)
    {
        try { return Ok(await _service.CompaniesAsync(ct)); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("search")]
    public async Task<IActionResult> Search(
        [FromQuery] string? type,
        [FromQuery] string? companyId,
        [FromQuery] string? search,
        [FromQuery] string? fromDate,
        [FromQuery] string? toDate,
        [FromQuery] int limit = 100,
        CancellationToken ct = default)
    {
        try { return Ok(await _service.SearchAsync(type, companyId, search, fromDate, toDate, limit, ct)); }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("detail")]
    public async Task<IActionResult> Detail(
        [FromQuery] string? type,
        [FromQuery] string? invNo,
        [FromQuery] string? companyId,
        [FromQuery] string? suffix,
        [FromQuery] bool? merchant,
        CancellationToken ct)
    {
        try
        {
            var detail = await _service.DetailAsync(type, invNo, companyId, suffix, merchant, ct);
            return detail == null ? NotFound(new { message = "Invoice not found." }) : Ok(detail);
        }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }

    [HttpGet("pdf")]
    public async Task<IActionResult> Pdf(
        [FromQuery] string? type,
        [FromQuery] string? invNo,
        [FromQuery] string? companyId,
        [FromQuery] string? suffix,
        [FromQuery] bool? merchant,
        CancellationToken ct)
    {
        try
        {
            var result = await _service.PdfAsync(type, invNo, companyId, suffix, merchant, ct);
            if (result == null) return NotFound(new { message = "Invoice not found." });
            return File(result.Value.Pdf, "application/pdf", result.Value.FileName);
        }
        catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
    }
}
