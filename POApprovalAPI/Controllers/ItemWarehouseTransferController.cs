using Microsoft.AspNetCore.Mvc;
using POApprovalAPI.Models;
using POApprovalAPI.Services;

namespace POApprovalAPI.Controllers;

[ApiController]
[Route("api/item-warehouse-transfer")]
public class ItemWarehouseTransferController : ControllerBase
{
    private readonly ItemWarehouseTransferService _service;

    public ItemWarehouseTransferController(ItemWarehouseTransferService service)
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
    }

    [HttpPost("items")]
    public async Task<IActionResult> Items([FromBody] ItemWarehouseTransferListRequest request, CancellationToken ct)
    {
        try
        {
            return Ok(await _service.ListItemsAsync(request, ct));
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

    [HttpPost("execute")]
    public async Task<IActionResult> Execute([FromBody] ItemWarehouseTransferExecuteRequest request, CancellationToken ct)
    {
        try
        {
            var result = await _service.ExecuteAsync(request, ct);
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