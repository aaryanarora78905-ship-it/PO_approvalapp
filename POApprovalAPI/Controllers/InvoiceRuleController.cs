using Microsoft.AspNetCore.Mvc;
using POApprovalAPI.Services;

namespace POApprovalAPI.Controllers;

/// <summary>
/// Same Despatch moves as the invoice-fix forms that are not a full screen in the portal yet:
/// export, export by order, packing list, challan 5A, subsidiary challan, FIBC despatch, small-bag despatch.
/// Domestic invoice save calls this service directly.
/// </summary>
[ApiController]
[Route("api/invoice-rule")]
public class InvoiceRuleController : ControllerBase
{
    private readonly InvoiceRuleDespatchService _despatch;
    private readonly InvoiceDocumentService _documents;

    public InvoiceRuleController(InvoiceRuleDespatchService despatch, InvoiceDocumentService documents)
    {
        _despatch = despatch;
        _documents = documents;
    }

    public class PackingListBody
    {
        public string CompanyName { get; set; } = "";
        public string? PackingListNo { get; set; }
        public bool RemoveFromDespatch { get; set; } = true;
    }

    public class BagBody
    {
        public string CompanyName { get; set; } = "";
        public string FromGodown { get; set; } = "";
        public string BagItemCode { get; set; } = "";
        public decimal Kg { get; set; }
    }

    [HttpPost("packing-list")]
    public async Task<IActionResult> PackingList([FromBody] PackingListBody body, CancellationToken ct)
    {
        try
        {
            await _despatch.AdjustPackingListAsync(body.CompanyName, body.PackingListNo, body.RemoveFromDespatch, ct);
            return Ok(new { message = body.RemoveFromDespatch ? "Despatch reduced for this packing list." : "Despatch restored for this packing list." });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("packing-list/save")]
    public Task<IActionResult> SavePackingList([FromBody] PackingListDocument body, CancellationToken ct)
        => Run(() => _documents.SavePackingListAsync(body, ct));

    [HttpPost("export/save")]
    public Task<IActionResult> SaveExport([FromBody] ExportDocument body, CancellationToken ct)
        => Run(() => _documents.SaveExportAsync(body, ct));

    [HttpPost("challan/save")]
    public Task<IActionResult> SaveChallan([FromBody] ChallanDocument body, CancellationToken ct)
        => Run(() => _documents.SaveChallanAsync(body, ct));

    [HttpPost("subsidiary/save")]
    public Task<IActionResult> SaveSubsidiary([FromBody] SubsidiaryDocument body, CancellationToken ct)
        => Run(() => _documents.SaveSubsidiaryAsync(body, ct));

    [HttpPost("fibc/save")]
    public Task<IActionResult> SaveFibc([FromBody] BagDespatchDocument body, CancellationToken ct)
        => Run(() => _documents.SaveFibcAsync(body, ct));

    [HttpPost("small-bag/save")]
    public Task<IActionResult> SaveSmallBag([FromBody] BagDespatchDocument body, CancellationToken ct)
        => Run(() => _documents.SaveSmallBagAsync(body, ct));

    async Task<IActionResult> Run(Func<Task<string>> action)
    {
        try
        {
            return Ok(new { message = await action() });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("bag-to-despatch")]
    public async Task<IActionResult> Bag([FromBody] BagBody body, CancellationToken ct)
    {
        try
        {
            await _despatch.MoveBagToDespatchAsync(body.CompanyName, body.FromGodown, body.BagItemCode, body.Kg, ct);
            return Ok(new { message = "Bag item moved onto Despatch." });
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
