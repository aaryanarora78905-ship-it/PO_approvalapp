using Microsoft.AspNetCore.Mvc;
using POApprovalAPI.Models;
using POApprovalAPI.Services;

namespace POApprovalAPI.Controllers;

[ApiController]
[Route("api/warehouse-transfer")]
public class WarehouseTransferController : ControllerBase
{
    private readonly WarehouseTransferService _service;

    public WarehouseTransferController(WarehouseTransferService service)
    {
        _service = service;
    }

    [HttpGet("godowns")]
    public async Task<IActionResult> Godowns([FromQuery] string companyName, CancellationToken ct)
    {
        try
        {
            return Ok(await _service.GetGodownsAsync(companyName, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("rolls")]
    public async Task<IActionResult> Rolls([FromBody] WarehouseTransferRollRequest request, CancellationToken ct)
    {
        try
        {
            return Ok(await _service.ListRollsAsync(request, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("fibc-bailing")]
    public async Task<IActionResult> FibcBailing([FromBody] FibcBailRequest request, CancellationToken ct)
    {
        var result = await _service.BailFibcAsync(request, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("execute")]
    public async Task<IActionResult> Execute([FromBody] WarehouseTransferExecuteRequest request, CancellationToken ct)
    {
        try
        {
            var result = await _service.ExecuteTransferAsync(request, ct);
            if (!result.Success)
                return BadRequest(result);
            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}