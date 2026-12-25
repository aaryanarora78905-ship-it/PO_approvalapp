using Microsoft.AspNetCore.Mvc;
using POApprovalAPI.Services;

namespace POApprovalAPI.Controllers;

[ApiController]
[Route("api/Gst")]
public class GstController : ControllerBase
{
    private readonly GstDocumentSummaryService _documentSummary;
    private readonly Gstr1ReturnService _gstr1;
    private readonly IcegateService _icegate;
    private readonly IcegateFetcherService _icegateFetcher;
    private readonly HsnOverrideService _hsnOverrides;

    public GstController(
        GstDocumentSummaryService documentSummary,
        Gstr1ReturnService gstr1,
        IcegateService icegate,
        IcegateFetcherService icegateFetcher,
        HsnOverrideService hsnOverrides)
    {
        _documentSummary = documentSummary;
        _gstr1 = gstr1;
        _icegate = icegate;
        _icegateFetcher = icegateFetcher;
        _hsnOverrides = hsnOverrides;
    }

    /// <summary>Field is hsn | description | uqc | qty | reset; an empty value clears that field's override.</summary>
    public sealed record HsnLineOverrideRequest(string Key, string Field, string? Value);
    public sealed record HsnDescriptionRequest(string Hsn, string? Description);

    /// <summary>Manual HSN / description / UQC / qty for one credit or debit note line, one field at a time.</summary>
    [HttpPut("hsn/override")]
    public IActionResult SetHsnLineOverride([FromBody] HsnLineOverrideRequest req)
    {
        var key = req.Key?.Trim() ?? "";
        if (key.Split('|').Length != 3)
            return BadRequest(new { message = "Invalid note line key." });
        var value = (req.Value ?? "").Trim();
        var (lines, _) = _hsnOverrides.Snapshot();
        var cur = lines.TryGetValue(key, out var existing) ? existing : new HsnLineOverride(null, null, null, null);
        HsnLineOverride? next;
        switch ((req.Field ?? "").ToLowerInvariant())
        {
            case "reset":
                next = null;
                break;
            case "hsn":
                var hsn = new string(value.Where(char.IsDigit).ToArray());
                if (hsn.Length > 0 && hsn.Length is not (4 or 6 or 8))
                    return BadRequest(new { message = "HSN must be 4, 6 or 8 digits." });
                next = cur with { Hsn = hsn.Length > 0 ? hsn : null };
                break;
            case "description":
                next = cur with { Description = value.Length == 0 ? null : value.Length > HsnDescriptions.MaxLength ? value[..HsnDescriptions.MaxLength] : value };
                break;
            case "uqc":
                next = cur with { Uqc = value.Length > 0 ? value : null };
                break;
            case "qty":
                if (value.Length == 0)
                {
                    next = cur with { Qty = null };
                    break;
                }
                if (!decimal.TryParse(value, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var qty) || qty < 0)
                    return BadRequest(new { message = "Enter quantity as a positive number — the credit/debit sign is applied automatically." });
                next = cur with { Qty = qty };
                break;
            default:
                return BadRequest(new { message = "Unknown field." });
        }
        _hsnOverrides.SetLine(key, next);
        return Ok(new { ok = true });
    }

    /// <summary>Remembered GST description (≤30 chars) for an HSN; empty description clears it.</summary>
    [HttpPut("hsn/description")]
    public IActionResult SetHsnDescription([FromBody] HsnDescriptionRequest req)
    {
        try
        {
            _hsnOverrides.SetDescription(req.Hsn, req.Description);
            return Ok(new { ok = true });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("icegate")]
    public IActionResult GetIcegateStatus() => Ok(_icegate.GetStatus());

    [HttpGet("icegate/fetch/status")]
    public IActionResult GetIcegateFetchStatus() => Ok(_icegateFetcher.GetProgress());

    [HttpPost("icegate/fetch/cancel")]
    public IActionResult CancelIcegateFetch()
    {
        _icegateFetcher.Cancel();
        return Ok(_icegateFetcher.GetProgress());
    }

    [HttpPost("icegate/fetch")]
    public async Task<IActionResult> FetchIcegateFromErp(
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? company = null,
        [FromQuery] bool includeUnapproved = true,
        [FromQuery] bool force = false)
    {
        var today = DateTime.Today;
        var f = (from ?? new DateTime(today.Year, today.Month, 1)).Date;
        var t = (to ?? f.AddMonths(1).AddDays(-1)).Date;
        var report = await _gstr1.GetReportAsync(f, t, company, includeUnapproved, false);

        var existingKeys = force
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : _icegate.Snapshot().Select(b => b.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var allBills = report.Exp
            .Where(x => !string.IsNullOrWhiteSpace(x.PortCode) && !string.IsNullOrWhiteSpace(x.ShippingBillNo) && x.ShippingBillDate.HasValue)
            .GroupBy(x => $"{x.PortCode.Trim().ToUpperInvariant()}|{IcegateService.NormSb(x.ShippingBillNo)}|{x.ShippingBillDate!.Value:yyyy-MM-dd}", StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var first = g.First();
                return new IcegateFetchItem(first.Company, first.PortCode.Trim().ToUpperInvariant(), IcegateService.NormSb(first.ShippingBillNo), first.ShippingBillDate!.Value.Date);
            })
            .ToList();

        var toFetch = allBills
            .Where(b => !existingKeys.Contains($"{b.PortCode}|{b.SbNo}|{b.SbDate:yyyy-MM-dd}"))
            .ToList();
        var skipped = allBills.Count - toFetch.Count;

        var progress = _icegateFetcher.StartFetch(toFetch, skipped);
        return Ok(progress);
    }

    [HttpPost("icegate")]
    [RequestSizeLimit(20 * 1024 * 1024)]
    public IActionResult UploadIcegate(IFormFile? file)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { message = "Choose the ICEGATE export workbook (.xlsx) to upload." });
        if (!file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { message = "Only .xlsx files are supported — save the ICEGATE download as an Excel workbook." });
        try
        {
            using var stream = file.OpenReadStream();
            var upload = _icegate.Import(stream, file.FileName);
            return Ok(new { upload, status = _icegate.GetStatus() });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = $"Could not read the ICEGATE file: {ex.Message}" });
        }
    }

    [HttpDelete("icegate/{id}")]
    public IActionResult DeleteIcegateUpload(string id) =>
        _icegate.DeleteUpload(id) ? Ok(_icegate.GetStatus()) : NotFound(new { message = "Upload not found" });

    [HttpGet("gstr1")]
    public async Task<IActionResult> GetGstr1(
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? scope = null,
        [FromQuery] bool includeUnapproved = true,
        [FromQuery] bool refresh = false)
    {
        try
        {
            var (start, end) = ResolvePeriod(from, to);
            return Ok(await _gstr1.GetReportAsync(start, end, scope, includeUnapproved, refresh));
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    [HttpGet("gstr1/excel")]
    public async Task<IActionResult> ExportGstr1(
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? scope = null,
        [FromQuery] bool includeUnapproved = true)
    {
        try
        {
            var (start, end) = ResolvePeriod(from, to);
            var (bytes, report) = await _gstr1.BuildExcelAsync(start, end, scope, includeUnapproved);
            var tag = report.Gstins.Count == 1 ? report.Gstins[0] : report.Scope.Length == 0 ? "all" : "selection";
            return File(
                bytes,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"gstr1-{tag}-{start:yyyy-MM}.xlsx");
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    [HttpGet("document-summary")]
    public async Task<IActionResult> GetDocumentSummary(
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] bool refresh = false)
    {
        try
        {
            var (start, end) = ResolvePeriod(from, to);
            return Ok(await _documentSummary.GetSummaryAsync(start, end, refresh));
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    [HttpGet("document-summary/excel")]
    public async Task<IActionResult> ExportDocumentSummary(
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] string? company = null)
    {
        try
        {
            var (start, end) = ResolvePeriod(from, to);
            var bytes = await _documentSummary.BuildExcelAsync(start, end, company);
            return File(
                bytes,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"gst-document-summary-{start:yyyy-MM-dd}-to-{end:yyyy-MM-dd}.xlsx");
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    private static (DateTime From, DateTime To) ResolvePeriod(DateTime? from, DateTime? to)
    {
        var today = DateTime.Today;
        var prevMonthStart = new DateTime(today.Year, today.Month, 1).AddMonths(-1);
        var start = (from ?? prevMonthStart).Date;
        var end = (to ?? start.AddMonths(1).AddDays(-1)).Date;
        if (end < start) end = start;
        if ((end - start).TotalDays > 366) end = start.AddDays(366);
        return (start, end);
    }
}
