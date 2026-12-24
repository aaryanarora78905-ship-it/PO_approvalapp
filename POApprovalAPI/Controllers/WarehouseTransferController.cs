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

    [HttpGet("fibc-bailing/setup")]
    public async Task<IActionResult> FibcBailingSetup(
        [FromQuery] string companyName,
        [FromQuery] string? buyerOrderNo,
        [FromQuery] string? partyName,
        [FromQuery] DateTime? searchDate,
        CancellationToken ct)
    {
        try
        {
            return Ok(await _service.GetFibcBailSetupAsync(companyName, buyerOrderNo, partyName, searchDate, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("fibc-bailing/template")]
    public IActionResult FibcBailingTemplate()
    {
        var bytes = _service.FibcBailTemplate();
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "FIBC-bailing-template.xlsx");
    }

    [HttpPost("fibc-bailing/import")]
    public IActionResult FibcBailingImport(IFormFile file)
    {
        if (file == null || file.Length == 0) return BadRequest(new { message = "Problem With Import Data" });
        try
        {
            using var stream = file.OpenReadStream();
            return Ok(new { lines = _service.ImportFibcBails(stream) });
        }
        catch
        {
            return BadRequest(new { message = "Problem With Import Data" });
        }
    }

    [HttpPost("fibc-bailing/change-weight")]
    public async Task<IActionResult> ChangeFibcWeight([FromBody] FibcBailChangeRequest request, CancellationToken ct)
    {
        var result = await _service.ChangeFibcBailWeightAsync(request.CompanyName, request.BuyerOrderNo, request.BailNo, request.BailWt, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("fibc-bailing/change-number")]
    public async Task<IActionResult> ChangeFibcNumber([FromBody] FibcBailChangeRequest request, CancellationToken ct)
    {
        var result = await _service.ChangeFibcBailNumberAsync(request.CompanyName, request.TransId, request.BailNo, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("fibc-bailing")]
    public async Task<IActionResult> FibcBailing([FromBody] FibcBailRequest request, CancellationToken ct)
    {
        var result = await _service.BailFibcAsync(request, ct);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpGet("small-bag-bailing/setup")]
    public async Task<IActionResult> SmallBagBailingSetup(
        [FromQuery] string companyName,
        [FromQuery] string? buyerOrderNo,
        [FromQuery] string? partyName,
        [FromQuery] DateTime? searchDate,
        CancellationToken ct)
    {
        try
        {
            return Ok(await _service.GetSmallBagBailSetupAsync(companyName, buyerOrderNo, partyName, searchDate, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("small-bag-bailing")]
    public async Task<IActionResult> SmallBagBailing([FromBody] SmallBagBailRequest request, CancellationToken ct)
    {
        var result = await _service.BailSmallBagAsync(request, ct);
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