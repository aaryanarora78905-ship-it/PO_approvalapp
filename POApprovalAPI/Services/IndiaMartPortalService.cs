using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Playwright;
using POApprovalAPI.Models;

namespace POApprovalAPI.Services;

public sealed class IndiaMartPortalService : IAsyncDisposable
{
    private const string LoginUrl = "https://buyer.indiamart.com/login?tabname=postbl";
    private const int MaxJobsPerBatch = 4;
    private static readonly TimeSpan BatchLifetime = TimeSpan.FromMinutes(45);

    private readonly IConfiguration _configuration;
    private readonly ILogger<IndiaMartPortalService> _logger;
    private readonly ConcurrentDictionary<string, BatchSession> _batches = new();
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private IBrowser? _headlessWorkerBrowser;
    private readonly SemaphoreSlim _browserLock = new(1, 1);

    public IndiaMartPortalService(IConfiguration configuration, ILogger<IndiaMartPortalService> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<IndiaMartBatchStatus> StartBatchAsync(IndiaMartStartBatchRequest request, CancellationToken ct)
    {
        await PurgeExpiredAsync();
        ValidateStart(request);

        var id = Guid.NewGuid().ToString("N");
        var session = new BatchSession
        {
            Id = id,
            Request = request,
            CreatedAt = DateTimeOffset.UtcNow,
            Jobs = request.Jobs.Select((j, index) => new IndiaMartRfqJobStatus
            {
                Index = index,
                IndentNo = j.IndentNo,
                IndentSubCode = j.IndentSubCode,
                ProductName = j.ProductName,
                Quantity = j.Quantity,
                QuantityUnit = j.QuantityUnit,
                Status = "queued"
            }).ToList()
        };
        _batches[id] = session;

        try
        {
            var (context, page) = await CreateContextPageAsync();
            session.Context = context;
            session.Page = page;

            await page.GotoAsync(LoginUrl, new PageGotoOptions
            {
                WaitUntil = WaitUntilState.DOMContentLoaded,
                Timeout = 60_000
            });
            await page.WaitForTimeoutAsync(1_500);

            if (await IsBuyerLoggedInAsync(page))
            {
                _logger.LogInformation("IndiaMART batch {BatchId}: reusing existing buyer session (no SMS).", id);
                session.Status = "processing";
                session.Message = "IndiaMART already logged in on server — posting without a new OTP SMS.";
                _ = Task.Run(() => ProcessJobsSafeAsync(session.Id), CancellationToken.None);
                return ToStatus(session);
            }

            await SendLoginOtpAsync(page, request.Mobile);

            session.Status = "otp";
            session.Message =
                $"OTP requested for {MaskMobile(request.Mobile)}. Enter the SMS code in the app (we only continue after IndiaMART shows the OTP screen).";
            return ToStatus(session);
        }
        catch (Exception ex)
        {
            session.Status = "error";
            session.Message = ex.Message;
            await DisposeSessionBrowserAsync(session);
            return ToStatus(session);
        }
    }

    public async Task<IndiaMartBatchStatus> ResendOtpAsync(string batchId, CancellationToken ct)
    {
        var session = GetSession(batchId);
        if (session.Status != "otp")
            throw new InvalidOperationException("This batch is not waiting for an OTP.");

        var page = session.Page ?? throw new InvalidOperationException("IndiaMART browser session is not available.");
        await DismissRfqOverlaysAsync(page);

        var resend = page.GetByRole(AriaRole.Button, new() { Name = "Resend OTP" });
        if (await resend.CountAsync() == 0)
            resend = page.GetByText("Resend", new() { Exact = false });

        if (await resend.CountAsync() == 0)
            throw new InvalidOperationException("IndiaMART is not showing Resend OTP yet. Wait 2–3 minutes (SMS rate limit) and try again.");

        await resend.First.ClickAsync();
        _logger.LogInformation("IndiaMART Resend OTP clicked for batch {BatchId}", batchId);

        var otpChallenge = page.Locator(
            "input[maxlength='1'], input[autocomplete='one-time-code'], input[inputmode='numeric']");
        await otpChallenge.First.WaitForAsync(new LocatorWaitForOptions
        {
            State = WaitForSelectorState.Visible,
            Timeout = 15_000
        });

        var hint = await ReadIndiaMartLoginErrorAsync(page);
        session.Message = string.IsNullOrWhiteSpace(hint)
            ? $"OTP resent to {MaskMobile(session.Request.Mobile)}. Check SMS (can take up to a minute)."
            : hint;
        return ToStatus(session);
    }

    public async Task<IndiaMartBatchStatus> SubmitOtpAsync(IndiaMartOtpRequest request, CancellationToken ct)
    {
        var session = GetSession(request.BatchId);
        if (session.Status != "otp")
            throw new InvalidOperationException("This batch is not waiting for an OTP.");

        var page = session.Page ?? throw new InvalidOperationException("IndiaMART browser session is not available.");
        var otp = (request.Otp ?? "").Trim();
        if (otp.Length < 4)
            throw new ArgumentException("Enter the 4-digit OTP.");

        await DismissRfqOverlaysAsync(page);
        await FillOtpAsync(page, otp);
        await WaitForLoginAfterOtpAsync(page);

        if (await page.GetByText("Verify OTP", new() { Exact = false }).IsVisibleAsync())
            throw new InvalidOperationException("IndiaMART did not accept the OTP. Try again.");

        await page.WaitForTimeoutAsync(1_500);
        await CloseRfqWizardCompletelyAsync(page);

        session.Status = "processing";
        session.Message =
            $"Logged in. Posting {session.Jobs.Count} requirement(s) one at a time on IndiaMART…";
        _ = Task.Run(() => ProcessJobsSafeAsync(session.Id), CancellationToken.None);

        return ToStatus(session);
    }

    public IndiaMartBatchStatus GetStatus(string batchId)
    {
        return ToStatus(GetSession(batchId));
    }

    private async Task ProcessJobsSafeAsync(string batchId)
    {
        if (!_batches.TryGetValue(batchId, out var session))
            return;

        try
        {
            await ProcessJobsAsync(session);
            session.Status = session.Jobs.All(j => j.Status == "submitted") ? "complete" : "partial";
            session.Message = session.Status == "complete"
                ? "All requirements were posted to IndiaMART."
                : "Batch finished with one or more failures. Review job cards below.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "IndiaMART batch {BatchId} failed", batchId);
            session.Status = "error";
            session.Message = ex.Message;
        }
        finally
        {
            await Task.Delay(2_000);
            await DisposeSessionBrowserAsync(session);
        }
    }

    private bool StopOnFirstJobFailure() =>
        _configuration.GetValue("IndiaMartSourcing:StopOnFirstJobFailure", true);

    private async Task ProcessJobsAsync(BatchSession session)
    {
        if (_configuration.GetValue("IndiaMartSourcing:ParallelJobs", false) && session.Request.Jobs.Count > 1)
        {
            _logger.LogWarning(
                "IndiaMartSourcing:ParallelJobs is enabled but ignored — posting is sequential one-by-one until the flow is stable.");
        }

        await ProcessJobsSequentialAsync(session);
    }

    private async Task ProcessJobsSequentialAsync(BatchSession session)
    {
        var page = session.Page ?? throw new InvalidOperationException("Browser page missing.");
        var req = session.Request;

        for (var i = 0; i < req.Jobs.Count; i++)
        {
            var jobReq = req.Jobs[i];
            var jobStatus = session.Jobs[i];
            jobStatus.Status = "running";
            jobStatus.Message = "Filling RFQ on IndiaMART…";
            session.Message = $"Posting requirement {i + 1} of {req.Jobs.Count} on IndiaMART…";

            try
            {
                await SubmitRfqAsync(page, jobReq, req);
                jobStatus.Status = "submitted";
                jobStatus.Message = "Requirement received on IndiaMART.";
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "IndiaMART RFQ failed for {Indent}/{Sub}", jobReq.IndentNo, jobReq.IndentSubCode);
                jobStatus.Status = "failed";
                jobStatus.Message = ex.Message;
            }
            finally
            {
                await EnsureRfqUiClearedAsync(page);
            }

            if (StopOnFirstJobFailure() && jobStatus.Status == "failed")
            {
                session.Message =
                    $"Stopped after requirement {i + 1} failed so you can fix the UI issue before continuing: {jobStatus.Message}";
                for (var j = i + 1; j < req.Jobs.Count; j++)
                {
                    session.Jobs[j].Status = "skipped";
                    session.Jobs[j].Message = "Not run — batch stopped after the first failure.";
                }

                return;
            }

            await page.WaitForTimeoutAsync(1_500);
        }

        if (StopOnFirstJobFailure())
            return;

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var retries = session.Jobs.Where(j => j.Status == "failed").ToList();
            if (retries.Count == 0)
                break;

            _logger.LogInformation("IndiaMART batch {BatchId}: retrying {Count} failed job(s), attempt {Attempt}",
                session.Id, retries.Count, attempt + 1);

            foreach (var jobStatus in retries)
            {
                var jobReq = req.Jobs[jobStatus.Index];
                jobStatus.Status = "running";
                jobStatus.Message = "Retrying RFQ on IndiaMART…";

                try
                {
                    await EnsureRfqUiClearedAsync(page);
                    await SubmitRfqAsync(page, jobReq, req);
                    jobStatus.Status = "submitted";
                    jobStatus.Message = "Requirement received on IndiaMART (retry).";
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "IndiaMART RFQ retry failed for {Indent}/{Sub}", jobReq.IndentNo, jobReq.IndentSubCode);
                    jobStatus.Status = "failed";
                    jobStatus.Message = ex.Message;
                }
                finally
                {
                    await EnsureRfqUiClearedAsync(page);
                }

                await page.WaitForTimeoutAsync(1_500);
            }
        }
    }

    private async Task ProcessJobsParallelAsync(BatchSession session)
    {
        var loginPage = session.Page ?? throw new InvalidOperationException("Browser page missing.");
        var loginContext = session.Context ?? throw new InvalidOperationException("Browser context missing.");
        var req = session.Request;

        await EnsureBuyerHomeAsync(loginPage);
        await loginPage.WaitForTimeoutAsync(1_000);

        var storagePath = Path.Combine(Path.GetTempPath(), $"indiamart-auth-{session.Id}.json");
        await loginContext.StorageStateAsync(new BrowserContextStorageStateOptions { Path = storagePath });
        session.StorageStatePath = storagePath;

        await CloseLoginBrowserAsync(session);

        var browser = await GetParallelWorkerBrowserAsync();
        var workers = req.Jobs.Select((jobReq, index) =>
            RunParallelJobAsync(session, browser, storagePath, index, jobReq)).ToArray();

        await Task.WhenAll(workers);
    }

    private static async Task CloseLoginBrowserAsync(BatchSession session)
    {
        if (session.Page is not null)
        {
            try { await session.Page.CloseAsync(); } catch { /* ignore */ }
            session.Page = null;
        }

        if (session.Context is not null)
        {
            try { await session.Context.DisposeAsync(); } catch { /* ignore */ }
            session.Context = null;
        }
    }

    private async Task RunParallelJobAsync(
        BatchSession session,
        IBrowser browser,
        string storagePath,
        int jobIndex,
        IndiaMartRfqJobRequest jobReq)
    {
        var jobStatus = session.Jobs[jobIndex];
        IBrowserContext? workerContext = null;
        IPage? workerPage = null;

        try
        {
            jobStatus.Status = "running";
            jobStatus.Message = $"Parallel tab {jobIndex + 1}: filling RFQ…";

            workerContext = await browser.NewContextAsync(new BrowserNewContextOptions
            {
                StorageStatePath = storagePath,
                Locale = "en-IN",
                IgnoreHTTPSErrors = true,
                ViewportSize = new ViewportSize { Width = 1280, Height = 900 },
                UserAgent =
                    "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36"
            });
            await workerContext.AddInitScriptAsync(
                "Object.defineProperty(navigator, 'webdriver', { get: () => undefined });");
            workerPage = await workerContext.NewPageAsync();
            workerPage.SetDefaultTimeout(90_000);

            await SubmitRfqAsync(workerPage, jobReq, session.Request);
            jobStatus.Status = "submitted";
            jobStatus.Message = "Requirement received on IndiaMART (parallel).";
            _logger.LogInformation(
                "IndiaMART parallel RFQ submitted for {Indent}/{Sub}",
                jobReq.IndentNo,
                jobReq.IndentSubCode);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "IndiaMART parallel RFQ failed for {Indent}/{Sub}", jobReq.IndentNo, jobReq.IndentSubCode);
            jobStatus.Status = "failed";
            jobStatus.Message = ex.Message;
        }
        finally
        {
            if (workerPage is not null)
            {
                try { await workerPage.CloseAsync(); } catch { /* ignore */ }
            }

            if (workerContext is not null)
            {
                try { await workerContext.DisposeAsync(); } catch { /* ignore */ }
            }
        }
    }

    private async Task SubmitRfqAsync(IPage page, IndiaMartRfqJobRequest job, IndiaMartStartBatchRequest buyer)
    {
        await PreparePageForRfqAsync(page);
        await CloseRfqWizardCompletelyAsync(page);
        await OpenPostRequirementModalAsync(page);

        var modal = RfqModal(page);
        await EnsureProductEntryTabAsync(modal, page);
        await FillProductNameForJobAsync(modal, page, job);
        await CloseExtraPagesAsync(page);

        if (!await TryWaitForModalNextEnabledAsync(modal, page, 12_000))
        {
            if (await TryRepostFromContinueCardAsync(page, modal, job))
                return;

            await EnsureProductEntryTabAsync(modal, page);
            throw new InvalidOperationException(
                "IndiaMART did not enable Next and no matching Repost today card was found for this product.");
        }

        await ClickModalNextButtonAsync(modal, page);

        await page.WaitForTimeoutAsync(1_500);

        var quantity = modal.GetByRole(AriaRole.Textbox, new() { Name = "Quantity" });
        if (await quantity.CountAsync() > 0)
            await quantity.FillAsync(job.Quantity.ToString(CultureInfo.InvariantCulture));

        await TrySelectUnitAsync(modal, job.QuantityUnit);
        await ClickModalNextButtonAsync(modal, page);
        await page.WaitForTimeoutAsync(1_200);

        await TryQuickSpecificationsAsync(modal, job);
        await TryClickModalNextIfPresentAsync(modal, page);
        await page.WaitForTimeoutAsync(800);
        await TryClickModalNextIfPresentAsync(modal, page);
        await page.WaitForTimeoutAsync(800);

        await FillDeliveryStepAsync(modal, job, buyer);
        await modal.GetByRole(AriaRole.Button, new() { Name = "Get Quotes" }).ClickAsync(new LocatorClickOptions { Timeout = 15_000 });

        await WaitForRequirementReceivedAsync(page);
        await PrepareForNextRfqInSessionAsync(page);
    }

    /// <summary>After success, leave the seller popup by loading buyer home. Do not click cards or the header X.</summary>
    private static async Task PrepareForNextRfqInSessionAsync(IPage page)
    {
        await CloseExtraPagesAsync(page);
        await page.GotoAsync("https://buyer.indiamart.com/", new PageGotoOptions
        {
            WaitUntil = WaitUntilState.DOMContentLoaded,
            Timeout = 60_000
        });
        await page.WaitForTimeoutAsync(1_200);
        await WaitForRfqWizardClosedAsync(page, 8_000);
    }

    /// <summary>Guaranteed escape from seller-results / wizard overlay (navigation if header X did not work).</summary>
    private static async Task ForceCloseRfqScopeForNextJobAsync(IPage page)
    {
        if (!await page.Locator("div.rfq-tw-scope").IsVisibleAsync())
            return;

        try
        {
            await page.Keyboard.PressAsync("Escape");
            await page.WaitForTimeoutAsync(400);
            await page.Keyboard.PressAsync("Escape");
            await page.WaitForTimeoutAsync(400);
        }
        catch
        {
            /* ignore */
        }

        if (!await page.Locator("div.rfq-tw-scope").IsVisibleAsync())
            return;

        await page.GotoAsync("https://buyer.indiamart.com/", new PageGotoOptions
        {
            WaitUntil = WaitUntilState.DOMContentLoaded,
            Timeout = 60_000
        });
        await page.WaitForTimeoutAsync(1_500);
        await CloseExtraPagesAsync(page);
        await WaitForRfqWizardClosedAsync(page, 12_000);

        if (await page.Locator("div.rfq-tw-scope").IsVisibleAsync())
        {
            try { await page.Keyboard.PressAsync("Escape"); } catch { /* ignore */ }
            await page.WaitForTimeoutAsync(500);
        }
    }

    private static async Task DismissRequirementReceivedPopupAsync(IPage page)
    {
        if (!await page.Locator("div.rfq-tw-scope").IsVisibleAsync())
            return;

        if (!await IsSellerResultsSuccessScreenAsync(page))
        {
            await TryDismissGenericRfqChromeAsync(RfqModal(page), page);
            return;
        }

        if (await TryClickSellerResultsHeaderCloseAsync(page))
            return;

        await TryDismissGenericRfqChromeAsync(RfqModal(page), page);
    }

    private static async Task<bool> IsSellerResultsSuccessScreenAsync(IPage page)
    {
        var modal = RfqModal(page);
        return await modal.GetByText("Requirement received", new() { Exact = false }).First.IsVisibleAsync()
            || await modal.GetByText("Top Picks", new() { Exact = false }).First.IsVisibleAsync();
    }

    private static async Task TryDismissGenericRfqChromeAsync(ILocator modal, IPage page)
    {
        foreach (var glyph in new[] { "×", "✕", "Close", "close" })
        {
            var btn = modal.GetByRole(AriaRole.Button, new() { Name = glyph, Exact = true });
            if (await btn.CountAsync() == 0)
                continue;
            try
            {
                await btn.First.ClickAsync(new LocatorClickOptions { Timeout = 4_000, Force = true });
                await page.WaitForTimeoutAsync(500);
                if (!await page.Locator("div.rfq-tw-scope").IsVisibleAsync())
                    return;
            }
            catch
            {
                /* next */
            }
        }

        try
        {
            await page.Keyboard.PressAsync("Escape");
            await page.WaitForTimeoutAsync(400);
        }
        catch
        {
            /* ignore */
        }
    }

    /// <summary>Header X only (beside Ahmedabad). Never scans seller cards or carousel arrows.</summary>
    private static async Task<bool> TryClickSellerResultsHeaderCloseAsync(IPage page)
    {
        var modal = RfqModal(page);
        var metrics = await ReadSellerResultsHeaderMetricsAsync(modal);
        if (metrics is null)
            return false;

        if (metrics.chipRight <= 0 || metrics.tabsTop <= metrics.chipCenterY + 20)
            return false;

        foreach (var offset in new[] { 40, 48, 36, 52, 28, 56 })
        {
            try
            {
                await page.Mouse.ClickAsync(
                    (float)(metrics.chipRight + offset),
                    (float)metrics.chipCenterY);
                await page.WaitForTimeoutAsync(700);
                if (!await page.Locator("div.rfq-tw-scope").IsVisibleAsync())
                    return true;
            }
            catch
            {
                /* next offset */
            }
        }

        if (await ClickHeaderCloseButtonInDomAsync(modal, metrics))
        {
            await page.WaitForTimeoutAsync(700);
            if (!await page.Locator("div.rfq-tw-scope").IsVisibleAsync())
                return true;
        }

        return false;
    }

    private sealed class SellerResultsHeaderMetrics
    {
        public double chipRight { get; init; }
        public double chipCenterY { get; init; }
        public double tabsTop { get; init; }
    }

    private static async Task<SellerResultsHeaderMetrics?> ReadSellerResultsHeaderMetricsAsync(ILocator modal)
    {
        try
        {
            return await modal.EvaluateAsync<SellerResultsHeaderMetrics?>(
                """
                root => {
                  const pickChip = () => {
                    const nodes = [...root.querySelectorAll('span, p, label, div')];
                    const hits = nodes
                      .map(el => ({ el, t: (el.innerText || '').trim() }))
                      .filter(x => x.t === 'Ahmedabad' || (x.t.includes('Ahmedabad') && x.t.length <= 24));
                    if (hits.length) {
                      hits.sort((a, b) => a.t.length - b.t.length);
                      return hits[0].el;
                    }
                    const recv = nodes.find(el => (el.innerText || '').trim().startsWith('Requirement received'));
                    return recv || null;
                  };

                  const chip = pickChip();
                  if (!chip) return null;
                  const c = chip.getBoundingClientRect();
                  const tabs = [...root.querySelectorAll('*')].find(
                    el => (el.innerText || '').trim() === 'Top Picks');
                  const tabsTop = tabs ? tabs.getBoundingClientRect().top : c.bottom + 100;
                  return {
                    chipRight: c.right,
                    chipCenterY: (c.top + c.bottom) / 2,
                    tabsTop
                  };
                }
                """);
        }
        catch
        {
            return null;
        }
    }

    private static async Task<bool> ClickHeaderCloseButtonInDomAsync(ILocator modal, SellerResultsHeaderMetrics metrics)
    {
        try
        {
            return await modal.EvaluateAsync<bool>(
                """
                (root, m) => {
                  const chipY = m.chipCenterY;
                  const minLeft = m.chipRight - 6;
                  const maxLeft = m.chipRight + 88;
                  const tabsTop = m.tabsTop;

                  const candidates = [...root.querySelectorAll('button')].filter(btn => {
                    const r = btn.getBoundingClientRect();
                    if (!r.width || r.width > 52 || r.height > 52) return false;
                    if (r.bottom > tabsTop - 6) return false;
                    const cy = (r.top + r.bottom) / 2;
                    if (Math.abs(cy - chipY) > 22) return false;
                    if (r.left < minLeft || r.left > maxLeft) return false;
                    const t = (btn.innerText || '').trim();
                    if (t.length > 3) return false;
                    if (/edit|send|call|enquiry|next|picks|nearby|useful|quote/i.test(t)) return false;
                    return true;
                  });

                  if (candidates.length === 0) return false;
                  candidates.sort((a, b) => a.getBoundingClientRect().left - b.getBoundingClientRect().left);
                  candidates[candidates.length - 1].click();
                  return true;
                }
                """,
                metrics);
        }
        catch
        {
            return false;
        }
    }

    private static async Task<string> DescribeRfqSuccessHeaderCloseAsync(ILocator modal)
    {
        try
        {
            return await modal.EvaluateAsync<string>(
                """
                root => {
                  const skip = /send|call|enquiry|next|edit|useful|picks|nearby|thumbs|quote/i;
                  const pickAnchor = () => {
                    const labels = ['Ahmedabad', 'Requirement received'];
                    const nodes = [...root.querySelectorAll('span, p, label, button, div, h1, h2, h3')];
                    for (const label of labels) {
                      const hit = nodes.find(el => {
                        const t = (el.innerText || '').trim();
                        return t && t.includes(label) && t.length < 120;
                      });
                      if (hit) return hit;
                    }
                    return null;
                  };
                  const anchor = pickAnchor();
                  if (!anchor) return 'header anchor not found in rfq-tw-scope';
                  const aRect = anchor.getBoundingClientRect();
                  const buttons = [...root.querySelectorAll('button, [role="button"]')].map(btn => {
                    const r = btn.getBoundingClientRect();
                    const t = (btn.innerText || '').trim().slice(0, 40);
                    const cy = (r.top + r.bottom) / 2;
                    const ay = (aRect.top + aRect.bottom) / 2;
                    return {
                      t,
                      row: Math.abs(cy - ay) <= 40,
                      r: [Math.round(r.x), Math.round(r.y), Math.round(r.width), Math.round(r.height)]
                    };
                  }).filter(b => b.row && !skip.test(b.t));
                  return 'header-row buttons: ' + JSON.stringify(buttons.slice(0, 8));
                }
                """);
        }
        catch (Exception ex)
        {
            return $"could not read header DOM: {ex.Message}";
        }
    }

    private static async Task PreparePageForRfqAsync(IPage page)
    {
        await CloseExtraPagesAsync(page);
        await EnsureBuyerHomeAsync(page);
        await DismissRfqOverlaysAsync(page);
    }

    /// <summary>IndiaMART autocomplete / viewed-product links open product pages in new tabs — keep a single tab.</summary>
    private static async Task CloseExtraPagesAsync(IPage mainPage)
    {
        foreach (var extra in mainPage.Context.Pages.ToList())
        {
            if (extra == mainPage)
                continue;
            try { await extra.CloseAsync(); } catch { /* ignore */ }
        }
    }

    private static async Task WaitForRequirementReceivedAsync(IPage page)
    {
        var success = page.GetByText("Requirement received", new() { Exact = false })
            .Or(page.GetByText("requirement has been posted", new() { Exact = false }))
            .Or(page.GetByText("successfully posted", new() { Exact = false }))
            .Or(page.GetByText("Buyers who have posted", new() { Exact = false }));
        await success.First.WaitForAsync(new LocatorWaitForOptions { Timeout = 120_000 });
    }

    private static async Task EnsureBuyerHomeAsync(IPage page)
    {
        if (page.Url.Contains("buyer.indiamart.com", StringComparison.OrdinalIgnoreCase)
            && !page.Url.Contains("/login", StringComparison.OrdinalIgnoreCase))
            return;

        await page.GotoAsync("https://buyer.indiamart.com/", new PageGotoOptions
        {
            WaitUntil = WaitUntilState.DOMContentLoaded,
            Timeout = 60_000
        });
    }

    /// <summary>Closes any half-finished RFQ wizard by loading buyer home (no header-X or card clicks).</summary>
    private static async Task CloseRfqWizardCompletelyAsync(IPage page)
    {
        if (!await page.Locator("div.rfq-tw-scope").IsVisibleAsync())
            return;

        await PrepareForNextRfqInSessionAsync(page);
    }

    private static async Task FillProductNameForJobAsync(ILocator modal, IPage page, IndiaMartRfqJobRequest job)
    {
        var product = RfqProductInput(modal);
        await product.First.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 20_000 });
        await product.First.ClickAsync();
        await product.First.FillAsync("");
        await page.WaitForTimeoutAsync(300);
        await product.First.FillAsync(job.ProductName.Trim());
        await page.WaitForTimeoutAsync(1_500);
    }

    /// <summary>Opens RFQ wizard: Quick actions → Post Requirement (not category Post RFQ chips).</summary>
    private static async Task OpenPostRequirementModalAsync(IPage page)
    {
        await CloseExtraPagesAsync(page);

        if (await page.Locator("div.rfq-tw-scope").IsVisibleAsync())
        {
            var modal = RfqModal(page);
            if (await ProductInputReadyAsync(RfqProductInput(modal))
                && !await page.GetByText("Requirement received", new() { Exact = false }).First.IsVisibleAsync())
                return;

            await CloseRfqWizardCompletelyAsync(page);
        }

        await WaitForRfqWizardClosedAsync(page);

        var quickActionsPost = page.GetByRole(AriaRole.Navigation, new() { Name = "Quick actions" })
            .GetByRole(AriaRole.Button, new() { Name = "Post Requirement" });
        var opener = await quickActionsPost.CountAsync() > 0
            ? quickActionsPost.First
            : page.GetByRole(AriaRole.Button, new() { Name = "Post Requirement" }).First;

        await opener.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 30_000 });

        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (await page.Locator("div.rfq-tw-scope").IsVisibleAsync())
            {
                if (await page.GetByText("Requirement received", new() { Exact = false }).First.IsVisibleAsync()
                    || await RfqModal(page).GetByText("Top Picks", new() { Exact = false }).First.IsVisibleAsync())
                {
                    await PrepareForNextRfqInSessionAsync(page);
                }
                else if (await ProductInputReadyAsync(RfqProductInput(RfqModal(page))))
                    return;
                else
                    await CloseRfqWizardCompletelyAsync(page);
            }

            try
            {
                await opener.ClickAsync(new LocatorClickOptions { Timeout = 15_000, Force = true });
            }
            catch (PlaywrightException) when (attempt < 2)
            {
                await CloseRfqWizardCompletelyAsync(page);
                await page.WaitForTimeoutAsync(600);
                continue;
            }

            try
            {
                await WaitForRfqProductInputAsync(page);
                await EnsureProductEntryTabAsync(RfqModal(page), page);
                return;
            }
            catch (TimeoutException) when (attempt < 2)
            {
                await CloseRfqWizardCompletelyAsync(page);
                await page.WaitForTimeoutAsync(600);
            }
        }

        throw new InvalidOperationException("IndiaMART did not open the Post Requirement product step after clicking Post Requirement.");
    }

    private static async Task WaitForRfqWizardClosedAsync(IPage page, int timeoutMs = 15_000)
    {
        if (!await page.Locator("div.rfq-tw-scope").IsVisibleAsync())
            return;

        try
        {
            await page.Locator("div.rfq-tw-scope").WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Hidden,
                Timeout = timeoutMs
            });
        }
        catch (TimeoutException)
        {
            /* handled by caller */
        }
    }

    private static async Task EnsureRfqUiClearedAsync(IPage page)
    {
        await CloseExtraPagesAsync(page);
        if (await page.GetByText("Requirement received", new() { Exact = false }).First.IsVisibleAsync())
        {
            await PrepareForNextRfqInSessionAsync(page);
            if (!await page.Locator("div.rfq-tw-scope").IsVisibleAsync())
                return;
        }

        await CloseRequirementOverlayAsync(page);

        if (!await page.Locator("div.rfq-tw-scope").IsVisibleAsync())
            return;

        await page.GotoAsync("https://buyer.indiamart.com/", new PageGotoOptions
        {
            WaitUntil = WaitUntilState.DOMContentLoaded,
            Timeout = 60_000
        });
        await page.WaitForTimeoutAsync(2_000);
        await DismissRfqOverlaysAsync(page);

        try
        {
            await page.Locator("div.rfq-tw-scope").WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Hidden,
                Timeout = 8_000
            });
        }
        catch (TimeoutException)
        {
            await page.Keyboard.PressAsync("Escape");
            await page.WaitForTimeoutAsync(500);
        }
    }

    private static async Task DismissRfqOverlaysAsync(IPage page)
    {
        var modal = RfqModal(page);
        foreach (var name in new[] { "Done", "OK", "Close", "Got it" })
        {
            var btn = modal.GetByRole(AriaRole.Button, new() { Name = name });
            if (await btn.CountAsync() > 0)
            {
                try { await btn.First.ClickAsync(new LocatorClickOptions { Force = true, Timeout = 2_000 }); } catch { /* ignore */ }
            }
        }

        for (var i = 0; i < 5; i++)
        {
            var backdrop = page.Locator("div.rfq-tw-scope div.absolute.inset-0");
            if (await backdrop.CountAsync() == 0 || !await backdrop.First.IsVisibleAsync())
                break;

            await page.Keyboard.PressAsync("Escape");
            await page.WaitForTimeoutAsync(400);
            var close = modal.GetByRole(AriaRole.Button, new() { Name = "Close" });
            if (await close.CountAsync() > 0)
            {
                try { await close.First.ClickAsync(new LocatorClickOptions { Force = true }); } catch { /* ignore */ }
            }

            try { await backdrop.First.ClickAsync(new LocatorClickOptions { Force = true, Timeout = 1_000 }); } catch { /* ignore */ }

            await page.WaitForTimeoutAsync(400);
        }
    }

    private static ILocator RfqModal(IPage page) => page.Locator("div.rfq-tw-scope");

    private static ILocator RfqProductInput(ILocator modal) =>
        modal.Locator("#rfqModalProductInput").Or(
            modal.GetByRole(AriaRole.Textbox, new() { Name = "Enter Product/Service name" }));

    private static async Task WaitForRfqProductInputAsync(IPage page)
    {
        var input = RfqProductInput(RfqModal(page));
        await input.First.WaitForAsync(new LocatorWaitForOptions { Timeout = 45_000 });
    }

    /// <summary>Ensure the product-name step is active (not RFQs / Viewed Products history).</summary>
    private static async Task EnsureProductEntryTabAsync(ILocator modal, IPage page)
    {
        var product = RfqProductInput(modal);
        if (await ProductInputReadyAsync(product))
            return;

        var tabs = modal.GetByRole(AriaRole.Tab);
        var tabCount = await tabs.CountAsync();
        for (var i = 0; i < tabCount; i++)
        {
            var tab = tabs.Nth(i);
            var label = (await tab.InnerTextAsync()).Trim();
            if (label.Contains("RFQs", StringComparison.OrdinalIgnoreCase)
                || label.Contains("Viewed Products", StringComparison.OrdinalIgnoreCase))
                continue;

            await tab.ClickAsync();
            await page.WaitForTimeoutAsync(700);
            if (await ProductInputReadyAsync(product))
                return;
        }

        var viewedTab = modal.GetByRole(AriaRole.Tab, new() { Name = "Viewed Products", Exact = false });
        if (await viewedTab.CountAsync() > 0
            && string.Equals(await viewedTab.First.GetAttributeAsync("aria-selected"), "true", StringComparison.OrdinalIgnoreCase))
        {
            await product.First.ClickAsync();
        }
    }

    private static async Task<bool> ProductInputReadyAsync(ILocator product)
    {
        if (await product.CountAsync() == 0 || !await product.First.IsVisibleAsync())
            return false;

        try
        {
            return await product.First.IsEditableAsync();
        }
        catch
        {
            return true;
        }
    }

    private static async Task SelectRfqHistoryTabAsync(ILocator modal)
    {
        var rfqTab = modal.GetByRole(AriaRole.Tab).Filter(new LocatorFilterOptions { HasText = "RFQs" });
        if (await rfqTab.CountAsync() > 0)
            await rfqTab.First.ClickAsync();
    }

    private static async Task<bool> TryWaitForModalNextEnabledAsync(ILocator modal, IPage page, int timeoutMs = 30_000)
    {
        var next = ModalNextButton(modal);
        try
        {
            await next.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = Math.Min(timeoutMs, 15_000) });
        }
        catch (TimeoutException)
        {
            return false;
        }

        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (!await next.IsDisabledAsync())
                return true;
            await page.WaitForTimeoutAsync(500);
        }

        return false;
    }

    private static ILocator ModalNextButton(ILocator modal) =>
        modal.GetByRole(AriaRole.Button, new() { Name = "Next", Exact = true });

    private static async Task TryClickModalNextIfPresentAsync(ILocator modal, IPage page)
    {
        var next = ModalNextButton(modal);
        if (await next.CountAsync() == 0 || !await next.IsVisibleAsync())
            return;
        if (await next.IsDisabledAsync(new LocatorIsDisabledOptions { Timeout = 3_000 }))
            return;
        await next.ClickAsync(new LocatorClickOptions { Timeout = 15_000, NoWaitAfter = true });
        await page.WaitForTimeoutAsync(1_000);
    }

    private static async Task ClickModalNextButtonAsync(ILocator modal, IPage page)
    {
        var next = ModalNextButton(modal);
        if (await next.CountAsync() == 0)
            throw new InvalidOperationException("Next button is not on the current IndiaMART wizard step.");

        if (await next.IsDisabledAsync(new LocatorIsDisabledOptions { Timeout = 5_000 }))
            throw new InvalidOperationException("Could not find an enabled Next button on the IndiaMART form.");

        await next.ClickAsync(new LocatorClickOptions { Timeout = 15_000, NoWaitAfter = true });
        await page.WaitForTimeoutAsync(1_200);
    }

    private static async Task<bool> TryRepostFromContinueCardAsync(IPage page, ILocator modal, IndiaMartRfqJobRequest job)
    {
        await SelectRfqHistoryTabAsync(modal);
        await page.WaitForTimeoutAsync(1_200);

        var needle = job.ProductName.Trim();
        ILocator repostCards = modal.Locator("button").Filter(new LocatorFilterOptions { HasText = "Repost today" });
        var count = await repostCards.CountAsync();
        if (count == 0)
            repostCards = modal.Locator("button").Filter(new LocatorFilterOptions { HasText = "Repost" });
        count = await repostCards.CountAsync();
        if (count == 0)
        {
            var anyButton = modal.GetByRole(AriaRole.Button);
            var total = await anyButton.CountAsync();
            for (var j = 0; j < total; j++)
            {
                var label = await anyButton.Nth(j).InnerTextAsync();
                if (label.Contains("Repost", StringComparison.OrdinalIgnoreCase)
                    && ProductMatchesContinueCard(needle, label))
                {
                    await anyButton.Nth(j).ClickAsync(new LocatorClickOptions { Timeout = 15_000 });
                    await page.WaitForTimeoutAsync(2_500);
                    await CompleteRepostOrQuoteStepAsync(page, modal);
                    await WaitForRequirementReceivedAsync(page);
                    await PrepareForNextRfqInSessionAsync(page);
                    return true;
                }
            }

            await EnsureProductEntryTabAsync(modal, page);
            return false;
        }

        for (var i = 0; i < count; i++)
        {
            var card = repostCards.Nth(i);
            if (!await card.IsVisibleAsync())
                continue;

            var label = await card.InnerTextAsync();
            if (!ProductMatchesContinueCard(needle, label))
                continue;

            await card.ClickAsync(new LocatorClickOptions { Timeout = 15_000 });
            await page.WaitForTimeoutAsync(2_500);

            await CompleteRepostOrQuoteStepAsync(page, modal);
            await WaitForRequirementReceivedAsync(page);
            await PrepareForNextRfqInSessionAsync(page);
            return true;
        }

        await EnsureProductEntryTabAsync(modal, page);
        return false;
    }

    private static async Task CompleteRepostOrQuoteStepAsync(IPage page, ILocator modal)
    {
        var next = ModalNextButton(modal);
        for (var step = 0; step < 6; step++)
        {
            var getQuotes = modal.GetByRole(AriaRole.Button, new() { Name = "Get Quotes" });
            if (await getQuotes.CountAsync() > 0 && await getQuotes.First.IsVisibleAsync() && !await getQuotes.First.IsDisabledAsync())
            {
                await getQuotes.First.ClickAsync();
                return;
            }

            if (await next.CountAsync() > 0 && await next.IsVisibleAsync() && !await next.IsDisabledAsync())
            {
                await next.ClickAsync(new LocatorClickOptions { NoWaitAfter = true });
                await page.WaitForTimeoutAsync(1_000);
                continue;
            }

            await page.WaitForTimeoutAsync(800);
        }
    }

    private static bool ProductMatchesContinueCard(string productName, string cardText)
    {
        if (cardText.Contains(productName, StringComparison.OrdinalIgnoreCase))
            return true;

        var productLower = productName.ToLowerInvariant();
        var cardLower = cardText.ToLowerInvariant();

        var codes = System.Text.RegularExpressions.Regex.Matches(productName, @"[A-Za-z]{2,}\d{3,}|\d{3,}x\d+")
            .Select(m => m.Value.ToLowerInvariant())
            .Where(v => v.Length >= 5)
            .ToList();
        foreach (var code in codes)
        {
            if (cardLower.Contains(code))
                return true;
        }

        var significant = productName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(w => w.Trim(',', '.', '(', ')'))
            .Where(w => w.Length >= 5 && !w.Equals("masterbatch", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var hits = significant.Count(w => cardLower.Contains(w.ToLowerInvariant()));
        if (hits >= 2)
            return true;

        if (productLower.Contains("conductive") && cardLower.Contains("conductive") && cardLower.Contains("black"))
            return true;
        if (productLower.Contains("karnavati") && cardLower.Contains("karnavati"))
            return true;
        if (productLower.Contains("green") && cardLower.Contains("green"))
            return true;
        if (productLower.Contains("endless") && cardLower.Contains("endless"))
            return true;
        if (productLower.Contains("4550") && cardLower.Contains("4550"))
            return true;

        return false;
    }

    private static async Task TrySelectUnitAsync(ILocator scope, string unit)
    {
        var label = unit.Trim();
        if (label.Length == 0) return;

        foreach (var candidate in new[] { label, label.TrimEnd('s'), label + "s" }.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var radio = scope.GetByRole(AriaRole.Radio, new() { Name = candidate, Exact = false });
            if (await radio.CountAsync() > 0)
            {
                await radio.First.ClickAsync();
                return;
            }
        }

        var ci = scope.GetByRole(AriaRole.Radio, new() { Name = label }).First;
        if (await ci.CountAsync() > 0)
            await ci.ClickAsync();
    }

    private static async Task TryQuickSpecificationsAsync(ILocator scope, IndiaMartRfqJobRequest job)
    {
        var white = scope.GetByRole(AriaRole.Radio, new() { Name = "White" });
        if (await white.CountAsync() > 0)
            await white.First.ClickAsync();

        if (!string.IsNullOrWhiteSpace(job.WidthNote))
        {
            var others = scope.GetByPlaceholder("Other...");
            var count = await others.CountAsync();
            if (count > 1)
                await others.Nth(1).FillAsync(job.WidthNote.Trim());
        }
    }

    private static async Task FillDeliveryStepAsync(ILocator modal, IndiaMartRfqJobRequest job, IndiaMartStartBatchRequest buyer)
    {
        var notes = BuildNotes(job, buyer);
        var notesBox = modal.GetByPlaceholder("Any specific requirement, grade, packaging…");
        if (await notesBox.CountAsync() > 0)
            await notesBox.FillAsync(notes);

        var flexible = modal.GetByRole(AriaRole.Radio, new() { Name = "Flexible" });
        if (await flexible.CountAsync() > 0)
            await flexible.First.ClickAsync();

        var mfr = modal.GetByRole(AriaRole.Radio, new() { Name = "Manufacturer" });
        if (await mfr.CountAsync() > 0)
            await mfr.First.ClickAsync();

        var industry = modal.GetByPlaceholder("e.g., Construction");
        if (await industry.CountAsync() > 0 && !string.IsNullOrWhiteSpace(buyer.CompanyName))
            await industry.FillAsync("Industrial");

        var firm = modal.GetByPlaceholder("Company / firm name");
        if (await firm.CountAsync() > 0 && !string.IsNullOrWhiteSpace(buyer.CompanyName))
            await firm.FillAsync(buyer.CompanyName.Trim());
    }

    private static string BuildNotes(IndiaMartRfqJobRequest job, IndiaMartStartBatchRequest buyer)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(job.SpecificationNotes))
            parts.Add(job.SpecificationNotes.Trim());
        parts.Add($"Indent {job.IndentNo} line {job.IndentSubCode}.");
        if (!string.IsNullOrWhiteSpace(buyer.City))
            parts.Add($"Delivery city: {buyer.City.Trim()}.");
        if (!string.IsNullOrWhiteSpace(buyer.BuyerName))
            parts.Add($"Contact: {buyer.BuyerName.Trim()}.");
        return string.Join(" ", parts);
    }

    private static async Task CloseRequirementOverlayAsync(IPage page)
    {
        if (!await page.Locator("div.rfq-tw-scope").IsVisibleAsync())
            return;

        await DismissRequirementReceivedPopupAsync(page);
        if (!await page.Locator("div.rfq-tw-scope").IsVisibleAsync())
        {
            await CloseExtraPagesAsync(page);
            return;
        }

        var modal = RfqModal(page);
        foreach (var name in new[] { "Close", "Done", "OK" })
        {
            var btn = modal.GetByRole(AriaRole.Button, new() { Name = name });
            if (await btn.CountAsync() > 0)
            {
                try { await btn.First.ClickAsync(new LocatorClickOptions { Timeout = 3_000, Force = true }); } catch { /* ignore */ }
            }
        }

        await TryClickSellerResultsHeaderCloseAsync(page);
        await WaitForRfqWizardClosedAsync(page, 10_000);
        await ForceCloseRfqScopeForNextJobAsync(page);
        await CloseExtraPagesAsync(page);
    }

    private static async Task<bool> IsBuyerLoggedInAsync(IPage page)
    {
        if (!page.Url.Contains("buyer.indiamart.com", StringComparison.OrdinalIgnoreCase)
            || page.Url.Contains("/login", StringComparison.OrdinalIgnoreCase))
            return false;

        if (await page.GetByPlaceholder("Enter your mobile number").CountAsync() > 0)
            return false;

        return await page.GetByRole(AriaRole.Button, new() { Name = "Post Requirement" }).CountAsync() > 0;
    }

    private async Task SendLoginOtpAsync(IPage page, string mobile)
    {
        var digits = NormalizeMobile(mobile);
        if (digits.Length < 10)
            throw new ArgumentException("Enter a valid 10-digit mobile number.");

        var mobileInput = page.Locator("#mobilemy");
        try
        {
            await mobileInput.WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Visible,
                Timeout = 45_000
            });
        }
        catch (TimeoutException)
        {
            throw new InvalidOperationException(
                $"IndiaMART login field was not shown. url={page.Url} text={await ReadVisiblePageTextAsync(page)} markup={await DescribeLoginMarkupAsync(page)}");
        }

        await EnsureIndiaCountryCodeAsync(page);

        await mobileInput.ClickAsync();
        await mobileInput.FillAsync("");
        await mobileInput.PressSequentiallyAsync(digits, new LocatorPressSequentiallyOptions { Delay = 40 });
        var typed = (await mobileInput.InputValueAsync()).Trim();
        if (!typed.Contains(digits[^10..], StringComparison.Ordinal))
            throw new InvalidOperationException(
                $"IndiaMART login field did not keep the mobile number (it shows '{typed}'). country={await ReadCountryCodeAsync(page)} text={await ReadVisiblePageTextAsync(page)}");

        var terms = page.GetByRole(AriaRole.Checkbox);
        if (await terms.CountAsync() > 0)
        {
            var box = terms.First;
            if (await box.IsVisibleAsync() && !await box.IsCheckedAsync())
                await box.CheckAsync();
        }

        var sendOtp = page.Locator("#signInSubmitButton");
        await sendOtp.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10_000 });
        for (var i = 0; i < 20 && await sendOtp.IsDisabledAsync(); i++)
            await page.WaitForTimeoutAsync(250);
        if (await sendOtp.IsDisabledAsync())
            throw new InvalidOperationException(
                $"IndiaMART did not enable Send OTP. country={await ReadCountryCodeAsync(page)} value={typed} text={await ReadVisiblePageTextAsync(page)}");

        var otpReply = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        async void OnResponse(object? _, IResponse response)
        {
            try
            {
                if (response.Url is null
                    || !response.Url.Contains("utils.imimg.com/header/js/login.php", StringComparison.OrdinalIgnoreCase))
                    return;
                var body = await response.TextAsync();
                if (body.Contains("OTP", StringComparison.OrdinalIgnoreCase)
                    || body.Contains("failure", StringComparison.OrdinalIgnoreCase)
                    || body.Contains("Code", StringComparison.Ordinal))
                    otpReply.TrySetResult(TrimOtpReply(body));
            }
            catch (Exception ex)
            {
                otpReply.TrySetResult(ex.Message);
            }
        }

        page.Response += OnResponse;
        try
        {
            await sendOtp.ClickAsync(new LocatorClickOptions { Timeout = 15_000, NoWaitAfter = true });
            _logger.LogInformation("IndiaMART Send OTP clicked for ******{Last4}", digits[^4..]);

            var finished = await Task.WhenAny(otpReply.Task, Task.Delay(20_000));
            if (finished != otpReply.Task)
                throw new InvalidOperationException(
                    $"IndiaMART did not answer the OTP request. country={await ReadCountryCodeAsync(page)} text={await ReadVisiblePageTextAsync(page)}");

            var reply = await otpReply.Task;
            if (!IndiaMartAcceptedOtp(reply))
                throw new InvalidOperationException(
                    "IndiaMART refused to send the SMS. " + reply);
        }
        finally
        {
            page.Response -= OnResponse;
        }
    }

    private static string TrimOtpReply(string body)
    {
        body = body.Replace('\n', ' ').Replace('\r', ' ').Trim();
        return body.Length > 500 ? body[..500] : body;
    }

    private static bool IndiaMartAcceptedOtp(string reply)
    {
        if (reply.Contains("Access Denied", StringComparison.OrdinalIgnoreCase)
            || reply.Contains("can't be sent", StringComparison.OrdinalIgnoreCase)
            || reply.Contains("Invalid Params", StringComparison.OrdinalIgnoreCase))
            return false;
        return reply.Contains("\"Code\":200", StringComparison.Ordinal)
            || reply.Contains("\"Code\": 200", StringComparison.Ordinal)
            || reply.Contains("\"Code\":\"200\"", StringComparison.Ordinal)
            || reply.Contains("\"Code\": \"200\"", StringComparison.Ordinal);
    }

    private static async Task EnsureIndiaCountryCodeAsync(IPage page)
    {
        if ((await ReadCountryCodeAsync(page)).Contains("91", StringComparison.Ordinal))
            return;

        var code = page.Locator(".nrp-country-code");
        if (await code.CountAsync() > 0)
            await code.First.ClickAsync();

        var india = page.GetByText("India", new() { Exact = true });
        await india.First.ClickAsync(new LocatorClickOptions { Timeout = 5_000 });
        await page.WaitForTimeoutAsync(400);
    }

    private static async Task<string> ReadCountryCodeAsync(IPage page)
    {
        var code = page.Locator(".nrp-country-code");
        if (await code.CountAsync() == 0)
            return "";
        return (await code.First.InnerTextAsync()).Trim();
    }

    private static async Task<ILocator> FindLoginMobileInputAsync(IPage page)
    {
        var deadline = DateTime.UtcNow.AddSeconds(25);
        while (DateTime.UtcNow < deadline)
        {
            foreach (var frame in page.Frames)
            {
                var boxes = frame.GetByRole(AriaRole.Textbox);
                var boxCount = await boxes.CountAsync();
                for (var i = 0; i < boxCount; i++)
                {
                    var box = boxes.Nth(i);
                    if (await box.IsVisibleAsync())
                        return box;
                }

                var inputs = frame.Locator("input, textarea");
                var count = await inputs.CountAsync();
                for (var i = 0; i < count; i++)
                {
                    var input = inputs.Nth(i);
                    if (await input.IsVisibleAsync())
                        return input;
                }
            }

            await page.WaitForTimeoutAsync(500);
        }

        throw new TimeoutException("No visible email or mobile input.");
    }

    private static async Task<string> DescribeLoginMarkupAsync(IPage page)
    {
        try
        {
            var frames = string.Join(", ", page.Frames.Select(frame => frame.Url));
            var markup = await page.EvaluateAsync<string>(
                """
                () => {
                  const btn = [...document.querySelectorAll('button, [role="button"]')]
                    .find(el => /send otp/i.test(el.innerText || el.getAttribute('aria-label') || ''));
                  const root = btn?.closest('form, section, div') || document.body;
                  const html = (root.innerHTML || '').replace(/\s+/g, ' ');
                  return html.slice(0, 500);
                }
                """);
            var combined = $"frames={frames} html={markup}";
            return combined.Length > 700 ? combined[..700] : combined;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    private static async Task SetInputValueAsync(ILocator input, string value)
    {
        await input.EvaluateAsync(
            """
            (el, value) => {
              el.focus();
              const proto = Object.getPrototypeOf(el);
              const setter = Object.getOwnPropertyDescriptor(proto, 'value')?.set
                || Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')?.set;
              setter?.call(el, value);
              el.dispatchEvent(new Event('input', { bubbles: true }));
              el.dispatchEvent(new Event('change', { bubbles: true }));
            }
            """,
            value);
    }

    private static string TrimUrl(string url)
    {
        var q = url.IndexOf('?', StringComparison.Ordinal);
        return q >= 0 ? url[..q] : url;
    }

    private static async Task<string> ReadVisiblePageTextAsync(IPage page)
    {
        try
        {
            var snippet = await page.Locator("body").InnerTextAsync();
            snippet = snippet.Replace('\n', ' ').Replace('\r', ' ').Trim();
            while (snippet.Contains("  ", StringComparison.Ordinal))
                snippet = snippet.Replace("  ", " ", StringComparison.Ordinal);
            if (snippet.Length > 360)
                snippet = snippet[..360];
            return snippet;
        }
        catch
        {
            return "";
        }
    }

    private static async Task<string?> ReadIndiaMartLoginErrorAsync(IPage page)
    {
        var patterns = new[] { "invalid", "limit", "wait", "try again", "error", "incorrect" };
        foreach (var pattern in patterns)
        {
            var line = page.GetByText(pattern, new() { Exact = false });
            if (await line.CountAsync() > 0)
            {
                var text = (await line.First.InnerTextAsync()).Trim();
                if (text.Length is > 0 and < 200)
                    return text;
            }
        }

        return null;
    }

    private static async Task FillOtpAsync(IPage page, string otp)
    {
        var digits = otp.Where(char.IsDigit).Take(4).Select(c => c.ToString()).ToArray();
        if (digits.Length < 4)
            throw new ArgumentException("OTP must be 4 digits.");

        var otpChallenge = page.Locator(
            "input[maxlength='1'], input[autocomplete='one-time-code'], input[inputmode='numeric']");
        await otpChallenge.First.WaitForAsync(new LocatorWaitForOptions
        {
            State = WaitForSelectorState.Visible,
            Timeout = 20_000
        });

        var singleField = page.GetByPlaceholder("Enter OTP", new() { Exact = false });
        if (await singleField.CountAsync() > 0 && await singleField.First.IsVisibleAsync())
        {
            await singleField.First.FillAsync(string.Concat(digits));
            await page.Keyboard.PressAsync("Enter");
            return;
        }

        var filled = 0;
        var otpCount = await otpChallenge.CountAsync();
        if (otpCount >= 4)
        {
            for (var i = 0; i < 4; i++)
                await otpChallenge.Nth(i).FillAsync(digits[i]);
            filled = 4;
        }

        if (filled == 0 && otpCount > 0)
        {
            await otpChallenge.First.FillAsync(string.Concat(digits));
            filled = 4;
        }

        if (filled == 0)
            throw new InvalidOperationException("Could not find IndiaMART OTP fields on the login page.");

        await page.Keyboard.PressAsync("Enter");
    }

    private static async Task WaitForLoginAfterOtpAsync(IPage page)
    {
        try
        {
            await page.WaitForURLAsync(
                url => url.Contains("buyer.indiamart.com", StringComparison.OrdinalIgnoreCase)
                       && !url.Contains("/login", StringComparison.OrdinalIgnoreCase),
                new PageWaitForURLOptions { Timeout = 45_000 });
        }
        catch (TimeoutException)
        {
            await page.GetByRole(AriaRole.Button, new() { Name = "Post Requirement" })
                .First.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15_000 });
        }
    }

    private async Task<(IBrowserContext Context, IPage Page)> CreateContextPageAsync()
    {
        var browser = await GetLoginBrowserAsync();
        var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            Locale = "en-IN",
            IgnoreHTTPSErrors = true,
            ViewportSize = new ViewportSize { Width = 1280, Height = 900 },
            UserAgent =
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36"
        });
        await context.AddCookiesAsync(
        [
            new Cookie
            {
                Name = "iploc",
                Value = "gcniso=IN|gcnnm=India",
                Domain = ".indiamart.com",
                Path = "/",
            }
        ]);
        await context.AddInitScriptAsync(
            """
            document.cookie = "iploc=gcniso=IN|gcnnm=India; path=/";
            Object.defineProperty(navigator, 'webdriver', { get: () => undefined });
            window.open = function () {
              return null;
            };
            document.addEventListener('click', (e) => {
              const a = e.target && e.target.closest ? e.target.closest('a[target="_blank"]') : null;
              if (a) {
                e.preventDefault();
                e.stopPropagation();
              }
            }, true);
            """);
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(30_000);
        return (context, page);
    }

    private IBrowser? _loginBrowser;

    private async Task<IBrowser> GetLoginBrowserAsync()
    {
        var loginHeadless = _configuration.GetValue("IndiaMartSourcing:LoginHeadless",
            !_configuration.GetValue("IndiaMartSourcing:Headless", true));
        if (loginHeadless)
            return await GetBrowserAsync();

        await _browserLock.WaitAsync();
        try
        {
            if (_loginBrowser is not null)
                return _loginBrowser;

            _playwright ??= await Playwright.CreateAsync();
            _loginBrowser = await LaunchChromiumAsync(headless: false, onScreen: ShowAutomationBrowserOnScreen());
            return _loginBrowser;
        }
        finally
        {
            _browserLock.Release();
        }
    }

    private async Task<IBrowser> GetBrowserAsync()
    {
        await _browserLock.WaitAsync();
        try
        {
            if (_browser is not null)
                return _browser;

            _playwright ??= await Playwright.CreateAsync();
            var headless = _configuration.GetValue("IndiaMartSourcing:Headless", true);
            _browser = await LaunchChromiumAsync(headless, onScreen: ShowAutomationBrowserOnScreen() && !headless);
            return _browser;
        }
        finally
        {
            _browserLock.Release();
        }
    }

    /// <summary>Parallel RFQ workers always run headless so no extra Chromium windows steal focus on the API PC.</summary>
    private async Task<IBrowser> GetParallelWorkerBrowserAsync()
    {
        var workersHeadless = _configuration.GetValue("IndiaMartSourcing:ParallelWorkersHeadless", true);
        if (!workersHeadless)
            return await GetBrowserAsync();

        await _browserLock.WaitAsync();
        try
        {
            _playwright ??= await Playwright.CreateAsync();
            if (_headlessWorkerBrowser is not null)
                return _headlessWorkerBrowser;

            _headlessWorkerBrowser = await LaunchChromiumAsync(headless: true);
            return _headlessWorkerBrowser;
        }
        finally
        {
            _browserLock.Release();
        }
    }

    private bool ShowAutomationBrowserOnScreen() =>
        _configuration.GetValue("IndiaMartSourcing:ShowAutomationBrowserOnScreen", false);

    private async Task<IBrowser> LaunchChromiumAsync(bool headless, bool onScreen = false)
    {
        if (OperatingSystem.IsLinux())
            LinuxVirtualDisplay.Ensure();
        _playwright ??= await Playwright.CreateAsync();
        // On Render, match the GST portal browser: real Chrome on the Xvfb display.
        // Headless Chrome is what IndiaMART stalls; GST never uses it.
        var linuxHeaded = OperatingSystem.IsLinux();
        var options = new BrowserTypeLaunchOptions
        {
            Headless = linuxHeaded ? false : headless,
            Args = AutomationChromiumArgs(linuxHeaded ? false : headless, onScreen)
        };
        if (linuxHeaded)
        {
            options.Channel = "chrome";
            options.IgnoreDefaultArgs = ["--enable-automation"];
        }

        return await _playwright.Chromium.LaunchAsync(options);
    }

    private static string[] AutomationChromiumArgs(bool headless, bool onScreen)
    {
        if (OperatingSystem.IsLinux())
        {
            return
            [
                "--disable-blink-features=AutomationControlled",
                "--no-sandbox",
                "--disable-dev-shm-usage"
            ];
        }

        if (headless)
            return ["--disable-blink-features=AutomationControlled"];

        if (onScreen)
        {
            return new[]
            {
                "--disable-blink-features=AutomationControlled",
                "--window-position=80,40",
                "--window-size=1280,900"
            };
        }

        return new[]
        {
            "--disable-blink-features=AutomationControlled",
            "--window-position=-32000,0",
            "--window-size=1280,900"
        };
    }

    private static void ValidateStart(IndiaMartStartBatchRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Mobile))
            throw new ArgumentException("Buyer mobile number is required.");
        if (string.IsNullOrWhiteSpace(request.BuyerName))
            throw new ArgumentException("Buyer name is required.");
        if (string.IsNullOrWhiteSpace(request.City))
            throw new ArgumentException("City is required.");
        if (request.Jobs.Count == 0)
            throw new ArgumentException("Select at least one line to send as an inquiry.");
        if (request.Jobs.Count > MaxJobsPerBatch)
            throw new ArgumentException($"At most {MaxJobsPerBatch} inquiries per batch.");

        foreach (var job in request.Jobs)
        {
            if (string.IsNullOrWhiteSpace(job.ProductName))
                throw new ArgumentException($"Product name is required for {job.IndentSubCode}.");
            if (job.Quantity <= 0)
                throw new ArgumentException($"Quantity must be greater than zero for {job.IndentSubCode}.");
        }
    }

    private BatchSession GetSession(string batchId)
    {
        if (!_batches.TryGetValue(batchId, out var session))
            throw new ArgumentException("IndiaMART batch session was not found or expired.");
        return session;
    }

    private async Task PurgeExpiredAsync()
    {
        var cutoff = DateTimeOffset.UtcNow - BatchLifetime;
        foreach (var id in _batches.Where(p => p.Value.CreatedAt < cutoff).Select(p => p.Key).ToList())
        {
            if (_batches.TryRemove(id, out var session))
                await DisposeSessionBrowserAsync(session);
        }
    }

    private static async Task DisposeSessionBrowserAsync(BatchSession session)
    {
        if (session.Page is not null)
        {
            try { await session.Page.CloseAsync(); } catch { /* ignore */ }
            session.Page = null;
        }

        if (session.Context is not null)
        {
            try { await session.Context.DisposeAsync(); } catch { /* ignore */ }
            session.Context = null;
        }

        if (!string.IsNullOrEmpty(session.StorageStatePath))
        {
            try { File.Delete(session.StorageStatePath); } catch { /* ignore */ }
            session.StorageStatePath = null;
        }
    }

    private static IndiaMartBatchStatus ToStatus(BatchSession session) =>
        new()
        {
            BatchId = session.Id,
            Status = session.Status,
            Message = session.Message,
            NeedsOtp = session.Status == "otp",
            Jobs = session.Jobs.Select(j => new IndiaMartRfqJobStatus
            {
                Index = j.Index,
                IndentNo = j.IndentNo,
                IndentSubCode = j.IndentSubCode,
                ProductName = j.ProductName,
                Quantity = j.Quantity,
                QuantityUnit = j.QuantityUnit,
                Status = j.Status,
                Message = j.Message
            }).ToList()
        };

    private static string NormalizeMobile(string mobile) =>
        new((mobile ?? "").Where(char.IsDigit).ToArray());

    private static string MaskMobile(string mobile)
    {
        var digits = NormalizeMobile(mobile);
        return digits.Length <= 4 ? "****" : $"******{digits[^4..]}";
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var id in _batches.Keys.ToList())
        {
            if (_batches.TryRemove(id, out var session))
                await DisposeSessionBrowserAsync(session);
        }

        if (_headlessWorkerBrowser is not null)
            await _headlessWorkerBrowser.DisposeAsync();
        if (_loginBrowser is not null)
            await _loginBrowser.DisposeAsync();
        if (_browser is not null)
            await _browser.DisposeAsync();
        _playwright?.Dispose();
        _browserLock.Dispose();
    }

    private sealed class BatchSession
    {
        public string Id { get; set; } = "";
        public IndiaMartStartBatchRequest Request { get; set; } = new();
        public IBrowserContext? Context { get; set; }
        public IPage? Page { get; set; }
        public string Status { get; set; } = "otp";
        public string Message { get; set; } = "";
        public DateTimeOffset CreatedAt { get; set; }
        public List<IndiaMartRfqJobStatus> Jobs { get; set; } = new();
        public string? StorageStatePath { get; set; }
    }
}