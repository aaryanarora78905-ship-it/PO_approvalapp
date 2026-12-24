using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using POApprovalAPI.Models;
using POApprovalAPI.Services;

namespace POApprovalAPI.Controllers;

[ApiController]
[Route("api/copy-ledger")]
public class CopyLedgerController : ControllerBase
{
    private readonly CopyLedgerService _service;
    private readonly ILogger<CopyLedgerController> _logger;

    public CopyLedgerController(CopyLedgerService service, ILogger<CopyLedgerController> logger)
    {
        _service = service;
        _logger = logger;
    }

    [HttpGet("setup")]
    public async Task<IActionResult> Setup([FromQuery] string? username, CancellationToken ct)
    {
        try
        {
            return Ok(await _service.GetSetupAsync(username, ct));
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("ledgers")]
    public async Task<IActionResult> Ledgers(
        [FromQuery] string? fromCompany,
        [FromQuery] string? toCompany,
        [FromQuery] bool commonIncExp,
        [FromQuery] string? search,
        [FromQuery] string? username,
        CancellationToken ct)
    {
        try
        {
            return Ok(await _service.GetLedgersAsync(fromCompany, toCompany, commonIncExp, search, username, ct));
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("copy")]
    public async Task<IActionResult> Copy([FromBody] CopyLedgerRequest request, CancellationToken ct)
    {
        try
        {
            return Ok(await _service.CopyAsync(request, ct));
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("add-lookups")]
    public async Task<IActionResult> AddLookups([FromQuery] string? username, CancellationToken ct)
    {
        try
        {
            return Ok(await _service.GetAddLookupsAsync(username, ct));
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("detail")]
    public async Task<IActionResult> Detail(
        [FromQuery] string? username,
        [FromQuery] int? companyId,
        [FromQuery] int srno,
        CancellationToken ct)
    {
        try
        {
            return Ok(await _service.GetDetailAsync(username, companyId, srno, ct));
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new { message = ex.Message });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("update")]
    public async Task<IActionResult> Update([FromBody] UpdateLedgerRequest request, CancellationToken ct)
    {
        try
        {
            return Ok(await _service.UpdateAsync(request, ct));
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new { message = ex.Message });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("create")]
    public async Task<IActionResult> Create([FromBody] CreateLedgerRequest? request, CancellationToken ct)
    {
        if (request == null)
            return BadRequest(new { message = "Ledger details are missing." });

        try
        {
            return Ok(await _service.CreateAsync(request, ct));
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new { message = ex.Message });
        }
        catch (LedgerConflictException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (SqlException ex) when (ex.Number == -2)
        {
            _logger.LogWarning(ex, "Create ledger timed out for {User}", request.Username);
            return StatusCode(504, new { message = "The ERP database is busy and did not respond in time. The ledger was not created; please retry." });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return StatusCode(499, new { message = "Request cancelled; the ledger was not created." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Create ledger failed for {User} ({Ledger})", request.Username, request.LedgerName);
            var detail = ex.Message.Length > 300 ? ex.Message[..300] + "…" : ex.Message;
            return StatusCode(500, new { message = $"Could not create ledger: {detail}" });
        }
    }
}
