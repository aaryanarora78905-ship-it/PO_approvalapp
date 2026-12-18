using Microsoft.AspNetCore.Mvc;
using POApprovalAPI.Services;

namespace POApprovalAPI.Controllers;

[ApiController]
[Route("api/test-instance")]
public class TestInstanceController : ControllerBase
{
    private readonly TestInstanceService _service;
    private readonly SchemaCopyService _schema;

    public TestInstanceController(TestInstanceService service, SchemaCopyService schema)
    {
        _service = service;
        _schema = schema;
    }

    [HttpGet("survey")]
    public async Task<IActionResult> Survey(CancellationToken ct)
    {
        try
        {
            return Ok(await _service.SurveyAsync(ct));
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("copy-schema")]
    public IActionResult CopySchema()
    {
        try
        {
            return Ok(_schema.Start());
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("schema-status")]
    public IActionResult SchemaStatus() => Ok(_schema.Status());

    [HttpPost("seed-company")]
    public async Task<IActionResult> SeedCompany(CancellationToken ct)
    {
        try
        {
            return Ok(await _schema.SeedTestCompanyAsync(ct));
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
