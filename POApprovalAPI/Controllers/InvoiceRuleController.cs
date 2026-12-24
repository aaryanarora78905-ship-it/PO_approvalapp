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
    private readonly FibcDespatchService _fibc;
    private readonly SmallBagDespatchService _smallBag;

    public InvoiceRuleController(InvoiceRuleDespatchService despatch, InvoiceDocumentService documents, FibcDespatchService fibc, SmallBagDespatchService smallBag)
    {
        _despatch = despatch;
        _documents = documents;
        _fibc = fibc;
        _smallBag = smallBag;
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

    [HttpGet("subsidiary/lookups")]
    public async Task<IActionResult> SubsidiaryLookups([FromQuery] string company, [FromQuery] string? buyer, [FromQuery] string? year, CancellationToken ct)
    {
        try
        {
            return Ok(await _documents.SubsidiaryLookupsAsync(company, buyer, year, ct));
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("subsidiary/save")]
    public Task<IActionResult> SaveSubsidiary([FromBody] SubsidiaryDocument body, CancellationToken ct)
        => Run(() => _documents.SaveSubsidiaryAsync(body, ct));

    [HttpGet("fibc/pending")]
    public Task<IActionResult> FibcPending([FromQuery] string company, [FromQuery] DateTime? date, CancellationToken ct)
        => Read(async () => await _fibc.PendingAsync(company, date ?? DateTime.Today, ct));

    [HttpGet("fibc/recent")]
    public Task<IActionResult> FibcRecent([FromQuery] string company, [FromQuery] DateTime? from, CancellationToken ct)
        => Read(async () => await _fibc.RecentAsync(company, from, ct));

    [HttpGet("fibc/internal-companies")]
    public Task<IActionResult> FibcInternalCompanies(CancellationToken ct)
        => Read(async () => await _fibc.InternalCompaniesAsync(ct));

    [HttpPost("fibc/save")]
    public Task<IActionResult> SaveFibc([FromBody] FibcDespatchDocument body, CancellationToken ct)
        => Read(async () =>
        {
            var (message, packingListNo) = await _fibc.SaveAsync(body, ct);
            return new { message, packingListNo };
        });

    [HttpPost("fibc/update")]
    public Task<IActionResult> UpdateFibc([FromBody] FibcUpdateDocument body, CancellationToken ct)
        => Run(() => _fibc.UpdateAsync(body, ct));

    [HttpDelete("fibc/{transId:int}")]
    public Task<IActionResult> DeleteFibc(int transId, [FromQuery] string company, CancellationToken ct)
        => Run(() => _fibc.DeleteAsync(company, transId, ct));

    public class PackingListEditBody
    {
        public string CompanyName { get; set; } = "";
        public string PackingListNo { get; set; } = "";
        public string? InvoiceNo { get; set; }
        public string? ReceivingCompany { get; set; }
    }

    [HttpPost("fibc/renumber")]
    public Task<IActionResult> RenumberFibc([FromBody] PackingListEditBody body, CancellationToken ct)
        => Run(() => _fibc.RenumberAsync(body.CompanyName, body.PackingListNo, ct));

    [HttpPost("fibc/packing-list")]
    public Task<IActionResult> UpdateFibcPackingList([FromBody] PackingListEditBody body, CancellationToken ct)
        => Run(() => _fibc.UpdatePackingListAsync(body.CompanyName, body.PackingListNo, body.InvoiceNo, body.InvoiceNo == null ? body.ReceivingCompany ?? "" : null, ct));

    [HttpGet("fibc/transfer-orders")]
    public Task<IActionResult> FibcTransferOrders([FromQuery] string company, CancellationToken ct)
        => Read(async () => await _fibc.TransferOrdersAsync(company, ct));

    [HttpPost("fibc/transfer")]
    public Task<IActionResult> TransferFibc([FromBody] FibcTransferDocument body, CancellationToken ct)
        => Run(() => _fibc.TransferAsync(body, ct));

    async Task<IActionResult> Read<T>(Func<Task<T>> action)
    {
        try
        {
            return Ok(await action());
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("small-bag/parties")]
    public Task<IActionResult> SmallBagParties([FromQuery] string company, CancellationToken ct)
        => Read(async () => await _smallBag.PartiesAsync(company, ct));

    [HttpGet("small-bag/pending")]
    public Task<IActionResult> SmallBagPending([FromQuery] string company, [FromQuery] string[]? party, CancellationToken ct)
        => Read(async () => await _smallBag.PendingAsync(company, party ?? Array.Empty<string>(), ct));

    [HttpGet("small-bag/recent")]
    public Task<IActionResult> SmallBagRecent([FromQuery] string company, [FromQuery] DateTime? date, CancellationToken ct)
        => Read(async () => await _smallBag.RecentAsync(company, date ?? DateTime.Today, ct));

    [HttpPost("small-bag/save")]
    public Task<IActionResult> SaveSmallBag([FromBody] SmallBagDespatchDocument body, CancellationToken ct)
        => Read(async () =>
        {
            var (message, packingListNo) = await _smallBag.SaveAsync(body, ct);
            return new { message, packingListNo };
        });

    [HttpPost("small-bag/update")]
    public Task<IActionResult> UpdateSmallBag([FromBody] SmallBagUpdateDocument body, CancellationToken ct)
        => Run(() => _smallBag.UpdateAsync(body, ct));

    [HttpDelete("small-bag/{transId:int}")]
    public Task<IActionResult> DeleteSmallBag(int transId, [FromQuery] string company, CancellationToken ct)
        => Run(() => _smallBag.DeleteAsync(company, transId, ct));

    [HttpPost("small-bag/internal")]
    public Task<IActionResult> SmallBagInternal([FromBody] PackingListEditBody body, CancellationToken ct)
        => Run(() => _smallBag.UpdateInternalAsync(body.CompanyName, body.PackingListNo, body.ReceivingCompany, ct));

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
