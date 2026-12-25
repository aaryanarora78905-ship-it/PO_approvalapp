using System.Globalization;
using Microsoft.Playwright;

namespace POApprovalAPI.Services;

public sealed record IcegateFetchItem(string CompanyLabel, string PortCode, string SbNo, DateTime SbDate);

public sealed record IcegateFetchProgressDto(
    bool Running,
    int Total,
    int Completed,
    int Succeeded,
    int Failed,
    int Skipped,
    string CurrentSb,
    string Message,
    string? LastError,
    DateTime? StartedAtUtc,
    DateTime? FinishedAtUtc);

/// <summary>
/// Background Playwright worker that fetches Shipping Bill status (FOB, EGM No/Date,
/// SB Invoice No/Date &amp; IGST Paid) directly from the public ICEGATE enquiry page.
/// </summary>
public sealed class IcegateFetcherService
{
    private const string IcegateUrl = "https://foservices.icegate.gov.in/#/public-enquiries/document-status/ds-shipping-bill";

    private readonly IcegateService _icegate;
    private readonly ILogger<IcegateFetcherService> _logger;
    private readonly object _gate = new();
    private CancellationTokenSource? _cts;
    private IcegateFetchProgressDto _progress = new(false, 0, 0, 0, 0, 0, "", "Idle", null, null, null);

    public IcegateFetcherService(IcegateService icegate, ILogger<IcegateFetcherService> logger)
    {
        _icegate = icegate;
        _logger = logger;
    }

    public IcegateFetchProgressDto GetProgress()
    {
        lock (_gate)
            return _progress;
    }

    public bool Cancel()
    {
        lock (_gate)
        {
            if (_cts is null || !_progress.Running)
                return false;
            _cts.Cancel();
            _progress = _progress with { Message = "Cancelling..." };
            return true;
        }
    }

    public IcegateFetchProgressDto StartFetch(IReadOnlyList<IcegateFetchItem> items, int skippedCount)
    {
        lock (_gate)
        {
            if (_progress.Running)
                return _progress;

            if (items.Count == 0)
            {
                _progress = new IcegateFetchProgressDto(
                    false, 0, 0, 0, 0, skippedCount, "",
                    skippedCount > 0 ? $"All {skippedCount} shipping bills are already fetched." : "No shipping bills with Port Code & SB Number found in this period.",
                    null, DateTime.UtcNow, DateTime.UtcNow);
                return _progress;
            }

            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _progress = new IcegateFetchProgressDto(
                true, items.Count, 0, 0, 0, skippedCount, "",
                $"Starting ICEGATE fetch for {items.Count} shipping bill(s)...",
                null, DateTime.UtcNow, null);

            _ = Task.Run(() => RunAsync(items, token));
            return _progress;
        }
    }

    private async Task RunAsync(IReadOnlyList<IcegateFetchItem> items, CancellationToken ct)
    {
        IPlaywright? playwright = null;
        IBrowser? browser = null;
        var batch = new List<IcegateShippingBill>();

        try
        {
            playwright = await Playwright.CreateAsync();
            browser = await LaunchBrowserAsync(playwright);
            var context = await browser.NewContextAsync(new BrowserNewContextOptions
            {
                ViewportSize = new ViewportSize { Width = 1600, Height = 1000 },
            });
            var page = await context.NewPageAsync();
            page.SetDefaultTimeout(25000);

            for (var i = 0; i < items.Count; i++)
            {
                if (ct.IsCancellationRequested)
                    break;

                var item = items[i];
                Update(p => p with
                {
                    CurrentSb = item.SbNo,
                    Message = $"Fetching {i + 1} / {items.Count}: SB {item.SbNo} ({item.PortCode})",
                });

                try
                {
                    var bill = await FetchOneAsync(page, item, ct);
                    if (bill is not null)
                    {
                        batch.Add(bill);
                        if (batch.Count >= 3 || i == items.Count - 1)
                        {
                            _icegate.UpsertBills(batch, $"ICEGATE Auto-Fetch ({DateTime.Now:dd-MMM HH:mm})");
                            batch.Clear();
                        }
                        Update(p => p with { Completed = i + 1, Succeeded = p.Succeeded + 1 });
                    }
                    else
                    {
                        Update(p => p with { Completed = i + 1, Failed = p.Failed + 1, LastError = $"No data returned for SB {item.SbNo}" });
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "ICEGATE fetch failed for SB {SbNo} ({Port})", item.SbNo, item.PortCode);
                    Update(p => p with { Completed = i + 1, Failed = p.Failed + 1, LastError = $"SB {item.SbNo}: {ex.Message}" });
                }
            }

            if (batch.Count > 0)
                _icegate.UpsertBills(batch, $"ICEGATE Auto-Fetch ({DateTime.Now:dd-MMM HH:mm})");

            Update(p => p with
            {
                Running = false,
                CurrentSb = "",
                Message = ct.IsCancellationRequested
                    ? $"Cancelled after {p.Completed} / {p.Total} ({p.Succeeded} fetched)."
                    : $"Done: {p.Succeeded} fetched, {p.Failed} failed" + (p.Skipped > 0 ? $", {p.Skipped} already cached." : "."),
                FinishedAtUtc = DateTime.UtcNow,
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "ICEGATE background fetch crashed");
            Update(p => p with
            {
                Running = false,
                CurrentSb = "",
                Message = $"Fetch failed: {ex.Message}",
                LastError = ex.Message,
                FinishedAtUtc = DateTime.UtcNow,
            });
        }
        finally
        {
            if (browser is not null)
                try { await browser.CloseAsync(); } catch { }
            playwright?.Dispose();
        }
    }

    private static async Task<IBrowser> LaunchBrowserAsync(IPlaywright playwright)
    {
        var args = new[] { "--disable-notifications", "--disable-popup-blocking", "--no-sandbox" };
        try
        {
            return await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true, Args = args });
        }
        catch
        {
            return await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true, Channel = "chrome", Args = args });
        }
    }

    private static async Task<IcegateShippingBill?> FetchOneAsync(IPage page, IcegateFetchItem item, CancellationToken ct)
    {
        await page.GotoAsync(IcegateUrl, new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle, Timeout = 35000 });
        await page.WaitForSelectorAsync("input[placeholder='Enter Shipping Bill No.']", new PageWaitForSelectorOptions { Timeout = 20000 });

        // Select Port Code in ng-select (matching ICEGATE's Angular form)
        var portInput = page.Locator("ng-select input, input[placeholder*='Port'], input[placeholder*='Location'], input[role='combobox']").First;
        if (await portInput.CountAsync() > 0)
        {
            await portInput.ClickAsync();
            await portInput.FillAsync(item.PortCode);
            await page.WaitForTimeoutAsync(600);
            var opt = page.Locator($".ng-option:has-text('{item.PortCode}'), mat-option:has-text('{item.PortCode}'), li:has-text('{item.PortCode}')").First;
            if (await opt.CountAsync() > 0)
                await opt.ClickAsync();
            else
                await portInput.PressAsync("Enter");
        }

        // Enter Shipping Bill No.
        var sbBox = page.Locator("input[placeholder='Enter Shipping Bill No.']").First;
        await sbBox.FillAsync(item.SbNo);

        // Enter Date (DD-MM-YYYY) — the Angular Material date input has readonly="true", so set via JS + events
        var dateStr = item.SbDate.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);
        var dateBox = page.Locator("input[placeholder='DD-MM-YYYY']").First;
        await dateBox.EvaluateAsync(@"(input, value) => {
            input.focus();
            input.value = '';
            input.dispatchEvent(new Event('input', { bubbles: true }));
            input.value = value;
            input.dispatchEvent(new Event('input', { bubbles: true }));
            input.dispatchEvent(new Event('change', { bubbles: true }));
            input.dispatchEvent(new Event('blur', { bubbles: true }));
        }", dateStr);

        // Click Search
        await page.Locator("button:has-text('Search')").First.ClickAsync();
        await page.WaitForTimeoutAsync(2500);
        ct.ThrowIfCancellationRequested();

        var bill = new IcegateShippingBill
        {
            CompanyLabel = item.CompanyLabel,
            PortCode = item.PortCode.Trim().ToUpperInvariant(),
            SbNo = IcegateService.NormSb(item.SbNo),
            SbDate = item.SbDate.Date,
        };

        // 1. Shipping Bill Details -> FOB
        var sbRows = await ReadTabTableAsync(page, "Shipping Bill Details");
        foreach (var r in sbRows)
        {
            bill.Fob ??= TryDecimal(r, "FOB", "FOB Value", "Total FOB", "FOB Val");
        }

        // 2. LEGM Status (fallback Gateway EGM Status Enquiry) -> EGM No, EGM Date
        var egmRows = await ReadTabTableAsync(page, "LEGM Status");
        if (egmRows.Count == 0)
            egmRows = await ReadTabTableAsync(page, "Gateway EGM Status Enquiry");
        foreach (var r in egmRows)
        {
            if (string.IsNullOrEmpty(bill.EgmNo))
                bill.EgmNo = TryText(r, "EGM No", "EGM Number", "Gateway EGM No", "Local EGM No");
            bill.EgmDate ??= TryDate(r, "EGM Date", "Gateway EGM Date", "Local EGM Date");
        }

        // 3. IGST Invoice Details -> Invoice No, Invoice Date, IGST Paid
        var invRows = await ReadTabTableAsync(page, "IGST Invoice Details");
        foreach (var r in invRows)
        {
            var invNo = TryText(r, "Invoice No", "Invoice Number", "Inv No");
            var invDate = TryDate(r, "Invoice Date", "Inv Date");
            var igstPaid = TryDecimal(r, "IGST Amount", "IGST Paid", "IGST Amt", "Total IGST");
            if (!string.IsNullOrEmpty(invNo) || igstPaid.HasValue)
            {
                bill.Invoices.Add(new IcegateInvoice { No = invNo, Date = invDate, IgstPaid = igstPaid });
            }
        }

        if (bill.Fob is null && string.IsNullOrEmpty(bill.EgmNo) && bill.Invoices.Count == 0)
            return null;

        return bill;
    }

    private static async Task<List<Dictionary<string, string>>> ReadTabTableAsync(IPage page, string tabName)
    {
        var result = new List<Dictionary<string, string>>();
        try
        {
            var tab = page.Locator($"[role='tab']:has-text('{tabName}'), button:has-text('{tabName}'), a:has-text('{tabName}')").First;
            if (await tab.CountAsync() == 0)
                return result;
            await tab.ClickAsync();
            await page.WaitForTimeoutAsync(1200);

            var data = await page.EvaluateAsync<string[][][]>(@"() => {
                const tables = Array.from(document.querySelectorAll('table')).filter(t => t.offsetParent !== null);
                return tables.map(t => Array.from(t.querySelectorAll('tr')).map(tr =>
                    Array.from(tr.querySelectorAll('th,td')).map(c => (c.innerText || '').trim())
                ).filter(r => r.length > 0));
            }");

            foreach (var table in data ?? [])
            {
                if (table.Length < 2) continue;
                var headers = table[0];
                for (var i = 1; i < table.Length; i++)
                {
                    var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    for (var c = 0; c < Math.Min(headers.Length, table[i].Length); c++)
                    {
                        if (!string.IsNullOrWhiteSpace(headers[c]))
                            dict[headers[c].Trim()] = table[i][c].Trim();
                    }
                    if (dict.Count > 0)
                        result.Add(dict);
                }
            }
        }
        catch { }
        return result;
    }

    private static string TryText(Dictionary<string, string> row, params string[] keys)
    {
        foreach (var k in keys)
        {
            var match = row.FirstOrDefault(kv => kv.Key.Contains(k, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(match.Value) && !match.Value.Equals("N.A.", StringComparison.OrdinalIgnoreCase))
                return match.Value.Trim();
        }
        return "";
    }

    private static decimal? TryDecimal(Dictionary<string, string> row, params string[] keys)
    {
        var txt = TryText(row, keys).Replace(",", "").Trim();
        return decimal.TryParse(txt, NumberStyles.Any, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    private static DateTime? TryDate(Dictionary<string, string> row, params string[] keys)
    {
        var txt = TryText(row, keys);
        if (string.IsNullOrWhiteSpace(txt)) return null;
        string[] fmts = ["dd-MM-yyyy", "dd/MM/yyyy", "yyyy-MM-dd", "dd-MMM-yyyy", "dd MMM yyyy"];
        if (DateTime.TryParseExact(txt, fmts, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            return dt.Date;
        return DateTime.TryParse(txt, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt) ? dt.Date : null;
    }

    private void Update(Func<IcegateFetchProgressDto, IcegateFetchProgressDto> fn)
    {
        lock (_gate)
            _progress = fn(_progress);
    }
}
