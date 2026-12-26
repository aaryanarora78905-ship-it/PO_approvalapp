using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Playwright;
using POApprovalAPI.Models;

namespace POApprovalAPI.Services;

public sealed class GstPortalBrowserService : IAsyncDisposable
{
    private const string LoginUrl = "https://services.gst.gov.in/services/login";
    private const string DashboardUrl = "https://return.gst.gov.in/returns/auth/dashboard";
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan BrowserLaunchTimeout = TimeSpan.FromSeconds(60);
    private const float CaptchaClickTimeoutMs = 8_000;

    private readonly DatabaseService _database;
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _environment;
    private readonly IServiceScopeFactory _scopes;
    private readonly IMemoryCache _cache;
    private readonly ILogger<GstPortalBrowserService> _logger;
    private readonly ConcurrentDictionary<string, PortalSession> _sessions = new();
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private readonly SemaphoreSlim _browserLock = new(1, 1);
    private readonly SemaphoreSlim _portalLock = new(1, 1);

    public GstPortalBrowserService(
        DatabaseService database,
        IConfiguration configuration,
        IWebHostEnvironment environment,
        IServiceScopeFactory scopes,
        IMemoryCache cache,
        ILogger<GstPortalBrowserService> logger)
    {
        _database = database;
        _configuration = configuration;
        _environment = environment;
        _scopes = scopes;
        _cache = cache;
        _logger = logger;
    }

    public async Task<GstPortalStep> StartAsync(GstPortalStartRequest request, CancellationToken ct)
    {
        await EnterPortalAsync();
        PortalSession? session = null;
        try
        {
            await RemoveExpiredSessionsAsync();
            await CloseIdleSessionsAsync();
            if (request.DateTo.Date < request.DateFrom.Date)
                throw new ArgumentException("Date to is before date from.");

            var credentials = await ResolveCredentialsAsync(request.CompanyName, ct);
            using var scope = _scopes.CreateScope();
            var coverage = await scope.ServiceProvider.GetRequiredService<Gst2BSnapshotService>()
                .CoverageAsync(request.CompanyName, request.DateFrom, request.DateTo, ct);
            if (!coverage.NeedsDownload)
                throw new InvalidOperationException(coverage.Message);

            var id = Guid.NewGuid().ToString("N");
            session = new PortalSession
            {
                Id = id,
                Request = request,
                MonthsToDownload = coverage.MissingMonths,
                RemainingCredentials = new Queue<PortalCredential>(credentials),
                CreatedAt = DateTimeOffset.UtcNow
            };
            _sessions[id] = session;
            return await BeginNextCredentialAsync(session, ct);
        }
        catch (Exception ex)
        {
            if (session is not null)
                await RemoveSessionAsync(session.Id);
            if (ex is OperationCanceledException or TimeoutException or PlaywrightException)
            {
                _logger.LogWarning(ex, "GST login page did not open.");
                await ResetBrowserAsync();
                throw new InvalidOperationException(
                    "GST browser did not finish opening the login page. " + TrimLaunchError(ex.Message),
                    ex);
            }
            throw;
        }
        finally
        {
            _portalLock.Release();
        }
    }

    /// <summary>Opens the login page for one GSTIN to download its e-invoice details for one month.</summary>
    public async Task<GstPortalStep> StartEInvoiceAsync(string gstin, DateTime month, CancellationToken ct)
    {
        gstin = NormalizeGstin(gstin);
        if (!EInvoiceService.IsGstin(gstin))
            throw new ArgumentException("Pick one GSTIN first.");
        var period = new DateTime(month.Year, month.Month, 1);
        if (period > DateTime.Today)
            throw new ArgumentException("That month has not started yet.");
        var waiting = _sessions.Values.FirstOrDefault(x => x.Waiting && x.EInvoiceMonth == period
            && string.Equals(x.Gstin, gstin, StringComparison.OrdinalIgnoreCase));
        if (waiting is not null)
            return Step(waiting, "waiting", EInvoiceStatus(gstin, period).Message);

        await EnterPortalAsync();
        PortalSession? session = null;
        try
        {
            await RemoveExpiredSessionsAsync();
            await CloseIdleSessionsAsync();
            var credentials = MatchCredentials(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { gstin });
            if (credentials.Count == 0)
                throw new ArgumentException($"No saved GST login was found for {gstin}.");

            session = new PortalSession
            {
                Id = Guid.NewGuid().ToString("N"),
                Request = new GstPortalStartRequest { DateFrom = period, DateTo = period.AddMonths(1).AddDays(-1) },
                MonthsToDownload = [period],
                EInvoiceMonth = period,
                RemainingCredentials = new Queue<PortalCredential>(credentials),
                CreatedAt = DateTimeOffset.UtcNow
            };
            _sessions[session.Id] = session;
            return await BeginNextCredentialAsync(session, ct);
        }
        catch (Exception ex)
        {
            if (session is not null)
                await RemoveSessionAsync(session.Id);
            if (ex is OperationCanceledException or TimeoutException or PlaywrightException)
            {
                _logger.LogWarning(ex, "GST login page did not open for e-invoices.");
                await ResetBrowserAsync();
                throw new InvalidOperationException(
                    "GST browser did not finish opening the login page. " + TrimLaunchError(ex.Message), ex);
            }
            throw;
        }
        finally
        {
            _portalLock.Release();
        }
    }

    public async Task<GstPortalStep> SubmitCaptchaAsync(string sessionId, string captcha, CancellationToken ct)
    {
        await EnterPortalAsync();
        try
        {
            return await SubmitCaptchaCoreAsync(sessionId, captcha, ct);
        }
        catch (Exception ex) when (ex is OperationCanceledException or TimeoutException or PlaywrightException)
        {
            await RemoveSessionAsync(sessionId);
            await ResetBrowserAsync();
            throw new InvalidOperationException("GST login did not finish. Fetch from GST again.", ex);
        }
        finally
        {
            _portalLock.Release();
        }
    }

    private async Task<GstPortalStep> SubmitCaptchaCoreAsync(string sessionId, string captcha, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var session = GetSession(sessionId);
        var page = session.Page!;
        var credential = session.Credential ?? throw new InvalidOperationException("GST login is not ready.");

        // GST clears the password after a rejected login. The next CAPTCHA cannot be submitted until it is filled again.
        var passwordWasEmpty = string.IsNullOrEmpty(await page.Locator("#user_pass").InputValueAsync());
        await EnsureLoginFieldsAsync(page, credential);
        var captchaSrc = await page.Locator("#imgCaptcha").GetAttributeAsync("src") ?? "";
        if (passwordWasEmpty
            && !string.IsNullOrEmpty(session.CaptchaSrc)
            && !string.Equals(captchaSrc, session.CaptchaSrc, StringComparison.Ordinal))
        {
            var changed = await CaptureCaptchaAsync(page);
            session.CaptchaSrc = await page.Locator("#imgCaptcha").GetAttributeAsync("src") ?? "";
            return Step(session, "captcha", "The GST picture changed after the password was restored. Enter the new picture.", changed);
        }

        var captchaBox = page.Locator("#captcha");
        await captchaBox.ClickAsync(new LocatorClickOptions { Timeout = CaptchaClickTimeoutMs });
        await captchaBox.PressAsync("Control+A");
        await captchaBox.PressSequentiallyAsync(captcha.Trim(), new LocatorPressSequentiallyOptions { Delay = 40 });
        var typed = (await captchaBox.InputValueAsync()).Trim();
        if (!string.Equals(typed, captcha.Trim(), StringComparison.Ordinal))
            throw new InvalidOperationException($"The CAPTCHA box did not keep what was typed (it shows '{typed}').");

        var login = page.Locator("form[name='loginform'] button[type='submit']");
        if (await login.CountAsync() == 0)
            login = page.Locator("button.btn-primary");

        _logger.LogInformation(
            "GST captcha submit for {Gstin}: typed {Captcha}, password length {PasswordLength}, captcha src {CaptchaSrc}",
            session.Gstin,
            typed,
            (await page.Locator("#user_pass").InputValueAsync()).Length,
            await page.Locator("#imgCaptcha").GetAttributeAsync("src"));

        string authBody = "";
        try
        {
            var authResponse = await page.RunAndWaitForResponseAsync(
                async () => await login.First.ClickAsync(),
                response => response.Url.Contains("/services/authenticate", StringComparison.OrdinalIgnoreCase),
                new PageRunAndWaitForResponseOptions { Timeout = 15_000 });
            authBody = await authResponse.TextAsync();
        }
        catch (Exception ex) when (ex is TimeoutException or PlaywrightException)
        {
            // A successful login leaves the login page, and Playwright then cannot read that response body.
            authBody = "";
        }

        _logger.LogInformation("GST authenticate response for {Gstin}: {AuthBody}", session.Gstin, authBody);

        for (var i = 0; i < 16; i++)
        {
            await page.WaitForTimeoutAsync(500);
            if (!page.Url.Contains("/services/login", StringComparison.OrdinalIgnoreCase))
                break;
            if (await FindOtpInputAsync(page) is not null)
                break;
        }

        if (await IsVisibleAsync(page.Locator("#captcha"))
            && page.Url.Contains("/services/login", StringComparison.OrdinalIgnoreCase)
            && await FindOtpInputAsync(page) is null)
        {
            var errorCode = ReadAuthErrorCode(authBody);
            if (errorCode is "AUTH_9002" or "SWEB_9014" or "SWEB_8001")
            {
                return Step(
                    session,
                    "error",
                    errorCode == "SWEB_9014"
                        ? "GST locked this login after wrong passwords. Unlock it on the GST portal, then start again."
                        : "GST rejected the username or password for this GSTIN. Check the saved GST login, then start again.");
            }

            // A rejected login clears the password. Put it back before showing the next picture.
            await EnsureLoginFieldsAsync(page, credential);
            var image = await CaptureCaptchaAsync(page);
            session.CaptchaSrc = await page.Locator("#imgCaptcha").GetAttributeAsync("src") ?? "";
            var portalError = await ReadGstLoginErrorAsync(page);
            var message = string.IsNullOrWhiteSpace(authBody)
                ? "GST did not accept the login form. Enter the new picture."
                : string.IsNullOrWhiteSpace(portalError)
                    ? "GST rejected that CAPTCHA. Enter the new picture."
                    : portalError + " Enter the new picture.";
            return Step(session, "captcha", message, image);
        }

        var otp = await FindOtpInputAsync(page);
        if (otp is not null)
            return Step(session, "otp", "GST requested an OTP. Enter the OTP sent by the portal.");

        await DismissGstPopupsAsync(page);
        if (session.Request.ExploreOnly)
            return Step(session, "authenticated", "GST login succeeded. The diagnostic session is ready.");
        return await DownloadAsync(session, ct);
    }

    public async Task<GstPortalStep> SubmitOtpAsync(string sessionId, string otpValue, CancellationToken ct)
    {
        await EnterPortalAsync();
        try
        {
            return await SubmitOtpCoreAsync(sessionId, otpValue, ct);
        }
        catch (Exception ex) when (ex is OperationCanceledException or TimeoutException or PlaywrightException)
        {
            await RemoveSessionAsync(sessionId);
            await ResetBrowserAsync();
            throw new InvalidOperationException("GST OTP step did not finish. Fetch from GST again.", ex);
        }
        finally
        {
            _portalLock.Release();
        }
    }

    private async Task<GstPortalStep> SubmitOtpCoreAsync(string sessionId, string otpValue, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var session = GetSession(sessionId);
        var otp = await FindOtpInputAsync(session.Page!)
            ?? throw new ArgumentException("The GST portal is not currently requesting an OTP.");
        await TypeLikeUserAsync(otp, otpValue);
        await session.Page!.Locator("button.btn-primary").Last.ClickAsync();
        await session.Page.WaitForTimeoutAsync(2_500);

        var remaining = await FindOtpInputAsync(session.Page);
        if (remaining is not null)
            return Step(session, "otp", "GST rejected or expired the OTP. Enter the current OTP.");

        if (session.Request.ExploreOnly)
            return Step(session, "authenticated", "GST login succeeded. The diagnostic session is ready.");
        return await DownloadAsync(session, ct);
    }

    public async Task<GstPortalDiagnostic> DiagnoseNavigationAsync(string sessionId)
    {
        await EnterPortalAsync();
        try
        {
            return await DiagnoseNavigationCoreAsync(sessionId);
        }
        finally
        {
            _portalLock.Release();
        }
    }

    private async Task<GstPortalDiagnostic> DiagnoseNavigationCoreAsync(string sessionId)
    {
        var session = GetSession(sessionId);
        var page = session.Page ?? throw new ArgumentException("GST portal page is not available.");
        var stages = new List<string> { $"Authenticated: {page.Url}" };

        var services = await VisibleTextAsync(page, "Services");
        if (services is not null)
        {
            await services.ClickAsync();
            await page.WaitForTimeoutAsync(500);
            stages.Add("Services menu clicked.");
        }
        else
        {
            stages.Add("Visible Services menu was not found.");
        }

        var returns = await VisibleTextAsync(page, "Returns");
        if (returns is not null)
        {
            await returns.ClickAsync();
            await page.WaitForTimeoutAsync(500);
            stages.Add("Returns submenu clicked.");
        }
        else
        {
            stages.Add("Visible Returns submenu was not found.");
        }

        var dashboard = await VisibleTextAsync(page, "Returns Dashboard");
        if (dashboard is not null)
        {
            var pagesBefore = session.Context?.Pages.Count ?? 1;
            await dashboard.ClickAsync();
            await page.WaitForTimeoutAsync(8_000);
            if (session.Context is not null && session.Context.Pages.Count > pagesBefore)
            {
                page = session.Context.Pages.Last();
                session.Page = page;
                await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
                stages.Add("Returns Dashboard opened in a new page.");
            }
            else
            {
                stages.Add("Returns Dashboard click stayed in the current page.");
            }
        }
        else
        {
            stages.Add("Visible Returns Dashboard entry was not found.");
        }

        var links = new List<string>();
        var anchors = page.Locator("a");
        for (var index = 0; index < Math.Min(await anchors.CountAsync(), 150); index++)
        {
            var anchor = anchors.Nth(index);
            if (!await IsVisibleAsync(anchor))
                continue;
            var text = (await anchor.InnerTextAsync()).Trim();
            var href = await anchor.GetAttributeAsync("href") ?? "";
            if (text.Length > 0)
                links.Add($"{text} => {href}");
        }

        var selectDescriptions = new List<string>();
        var selects = page.Locator("select");
        for (var index = 0; index < await selects.CountAsync(); index++)
        {
            var select = selects.Nth(index);
            var id = await select.GetAttributeAsync("id") ?? "";
            var name = await select.GetAttributeAsync("name") ?? "";
            var options = await select.Locator("option").AllTextContentsAsync();
            selectDescriptions.Add(
                $"select[{index}] id='{id}' name='{name}' options=[{string.Join(" | ", options.Select(value => value.Trim()))}]");
        }

        var bodyText = await page.Locator("body").InnerTextAsync();
        if (bodyText.Length > 12_000)
            bodyText = bodyText[..12_000];

        return new GstPortalDiagnostic
        {
            SessionId = session.Id,
            Url = page.Url,
            Title = await page.TitleAsync(),
            PageCount = session.Context?.Pages.Count ?? 1,
            Stages = stages,
            VisibleLinks = links,
            Selects = selectDescriptions,
            BodyText = bodyText
        };
    }

    private async Task<GstPortalStep> BeginNextCredentialAsync(PortalSession session, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (session.RemainingCredentials.Count == 0)
            throw new InvalidOperationException("No GST registration remains in this session.");
        if (session.Context is not null)
            await session.Context.DisposeAsync();

        var credential = session.RemainingCredentials.Dequeue();
        session.Credential = credential;
        var browser = await GetBrowserAsync(ct);
        var linuxHost = OperatingSystem.IsLinux();
        session.Context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            AcceptDownloads = true,
            IgnoreHTTPSErrors = false,
            Locale = "en-IN",
            ViewportSize = linuxHost
                ? new ViewportSize { Width = 1280, Height = 800 }
                : new ViewportSize { Width = 1440, Height = 900 },
            UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36"
        });
        await session.Context.AddInitScriptAsync(
            "Object.defineProperty(navigator, 'webdriver', { get: () => undefined });");
        session.Page = await session.Context.NewPageAsync();
        session.Page.SetDefaultTimeout(30_000);
        session.Gstin = credential.Gstin;

        await OpenLoginPageAsync(session.Page, ct);
        await session.Page.Locator("#username").FillAsync(credential.Login);
        await session.Page.Locator("#user_pass").FillAsync(credential.Password);
        await session.Page.WaitForTimeoutAsync(600);
        var captchaImage = await CaptureCaptchaAsync(session.Page);
        session.CaptchaSrc = await session.Page.Locator("#imgCaptcha").GetAttributeAsync("src") ?? "";
        var months = Gst2BSnapshotService.FormatMonthSpan(session.MonthsToDownload);
        var remaining = session.RemainingCredentials.Count;
        var message = remaining == 0
            ? $"Enter the CAPTCHA to fetch {months}."
            : $"Enter the CAPTCHA to fetch {months}. {remaining} more registration(s) will follow.";
        return Step(session, "captcha", message, captchaImage);
    }

    /// <summary>
    /// State is idle, waiting (this login stays open and collects the large file), requested (GST is preparing it and
    /// the user fetches again later), ready or failed.
    /// </summary>
    public sealed record EInvoiceWait(string State, string Message, DateTime? RequestedAtUtc);

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, EInvoiceWait> _eInvoiceWaits = new();
    private static readonly TimeSpan EInvoicePrepareTime = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan EInvoiceRecheck = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan EInvoiceGiveUp = TimeSpan.FromMinutes(75);
    private static readonly TimeSpan EInvoiceKeepAlive = TimeSpan.FromMinutes(4);

    private static string WaitKey(string gstin, DateTime month) => $"{NormalizeGstin(gstin)}|{month:yyyy-MM}";

    public EInvoiceWait EInvoiceStatus(string gstin, DateTime month) =>
        _eInvoiceWaits.TryGetValue(WaitKey(gstin, month), out var wait) ? wait : new EInvoiceWait("idle", "", null);

    private async Task<GstPortalStep> DownloadEInvoiceAsync(PortalSession session, DateTime month, CancellationToken ct)
    {
        try
        {
            ct.ThrowIfCancellationRequested();
            // Asked for already: look in the download history instead of making GST start over.
            var earlier = EInvoiceStatus(session.Gstin, month).RequestedAtUtc;
            var asked = earlier is { } at && DateTime.UtcNow - at < TimeSpan.FromHours(2);
            var (files, shown) = await RequestEInvoiceFilesAsync(session, month, asked ? earlier : null);
            if (files is null)
            {
                var requestedAt = asked ? earlier!.Value : DateTime.UtcNow;
                _logger.LogInformation("GST is preparing the e-invoice file for {Gstin} {Month}: {Shown}", session.Gstin, month.ToString("yyyy-MM"), shown);
                // The live host (Linux, 512 MB) cannot keep Chrome open for 20 minutes beside the app.
                var stay = !OperatingSystem.IsLinux();
                var wait = new EInvoiceWait(stay ? "waiting" : "requested",
                    $"GST is preparing the e-invoice file for {month:MMM yyyy}. Over 500 rows this takes about 20 minutes. "
                    + (stay ? "The app will collect it by itself; keep this PC on." : "After that, click Fetch e-invoices again to collect it."),
                    requestedAt);
                _eInvoiceWaits[WaitKey(session.Gstin, month)] = wait;
                if (!stay)
                {
                    var later = Step(session, "waiting", wait.Message);
                    await RemoveSessionAsync(session.Id);
                    return later;
                }
                session.Waiting = true;
                _ = Task.Run(() => CollectEInvoiceLaterAsync(session, month, wait.RequestedAtUtc!.Value), CancellationToken.None);
                return Step(session, "waiting", wait.Message);
            }
            var completed = Step(session, "complete", SaveEInvoiceFiles(session.Gstin, month, files));
            await RemoveSessionAsync(session.Id);
            return completed;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "E-invoice download failed for {Gstin} {Month}.", session.Gstin, month.ToString("yyyy-MM"));
            var failed = Step(session, "error", "GST login succeeded, but the e-invoice file could not be fetched: " + TrimLaunchError(ex.Message));
            await RemoveSessionAsync(session.Id);
            return failed;
        }
    }

    private string SaveEInvoiceFiles(string gstin, DateTime month, IReadOnlyList<byte[]> files)
    {
        using var scope = _scopes.CreateScope();
        var (documents, parts) = scope.ServiceProvider.GetRequiredService<EInvoiceService>().Save(gstin, month, files);
        var message = $"Fetched {documents} e-invoice document(s) for {month:MMM yyyy}" + (parts > 1 ? $" from {parts} files." : ".");
        _eInvoiceWaits[WaitKey(gstin, month)] = new EInvoiceWait("ready", message, null);
        return message;
    }

    /// <summary>
    /// Stays logged in while GST prepares a large file, then collects it. GST ends an idle login after about
    /// 15 minutes, so the return page is reopened every few minutes until the file is due.
    /// </summary>
    private async Task CollectEInvoiceLaterAsync(PortalSession session, DateTime month, DateTime requestedAtUtc)
    {
        var next = requestedAtUtc + EInvoicePrepareTime;
        try
        {
            while (DateTime.UtcNow - requestedAtUtc < EInvoiceGiveUp)
            {
                var pause = next - DateTime.UtcNow;
                await Task.Delay(pause < TimeSpan.Zero ? TimeSpan.Zero : pause < EInvoiceKeepAlive ? pause : EInvoiceKeepAlive);
                if (DateTime.UtcNow < next)
                {
                    session.Page = await EnsureReturnsDashboardAsync(session.Page!);
                    await SearchReturnPeriodAsync(session.Page, month);
                    continue;
                }

                var (files, shown) = await RequestEInvoiceFilesAsync(session, month, requestedAtUtc);
                if (files is not null)
                {
                    _logger.LogInformation("{Message}", SaveEInvoiceFiles(session.Gstin, month, files));
                    return;
                }
                _logger.LogInformation("E-invoice file for {Gstin} {Month} is still not ready: {Shown}", session.Gstin, month.ToString("yyyy-MM"), shown);
                next = DateTime.UtcNow + EInvoiceRecheck;
            }
            _eInvoiceWaits[WaitKey(session.Gstin, month)] = new EInvoiceWait("failed",
                "GST has not given the e-invoice file after more than an hour. Click Fetch e-invoices again.", requestedAtUtc);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Waiting for the e-invoice file of {Gstin} {Month} stopped.", session.Gstin, month.ToString("yyyy-MM"));
            _eInvoiceWaits[WaitKey(session.Gstin, month)] = new EInvoiceWait("failed",
                "The app could not collect the e-invoice file by itself. About 20 minutes after the first request, click Fetch e-invoices again. Reason: "
                + TrimLaunchError(ex.Message), requestedAtUtc);
        }
        finally
        {
            session.Waiting = false;
            await RemoveSessionAsync(session.Id);
        }
    }

    // Read-only on the portal: it opens the GSTR-1 page and clicks only the e-invoice download. Never save, submit or file.
    // Files is null when GST gave no file yet, which is what happens over 500 rows; Shown is what its page says.
    // With requestedAtUtc set, the file was asked for earlier and only the download history is read.
    private async Task<(List<byte[]>? Files, string Shown)> RequestEInvoiceFilesAsync(PortalSession session, DateTime month, DateTime? requestedAtUtc)
    {
        string traceFolder;
        using (var scope = _scopes.CreateScope())
            traceFolder = scope.ServiceProvider.GetRequiredService<EInvoiceService>().EnsureFolder();
        var page = await EnsureReturnsDashboardAsync(session.Page!);
        session.Page = page;
        await SearchReturnPeriodAsync(page, month);

        var open = await FindGstr1TileButtonAsync(page)
            ?? throw new InvalidOperationException($"The GSTR-1 tile was not found for {month:MMM yyyy}.");
        page = await ClickAndFollowAsync(page, open);
        session.Page = page;

        const string label = "DOWNLOAD\\s+DETAILS\\s+FROM\\s+E-?\\s*INVOICES?";
        ILocator? download = null;
        var deadline = DateTime.UtcNow.AddSeconds(45);
        while (download is null && DateTime.UtcNow < deadline)
        {
            download = await FirstVisibleRoleAsync(page, AriaRole.Button, label)
                ?? await FirstVisibleRoleAsync(page, AriaRole.Link, label);
            if (download is null)
                await page.WaitForTimeoutAsync(1_000);
        }
        if (download is null)
            throw new InvalidOperationException(
                $"The e-invoice download button was not on the GSTR-1 page for {month:MMM yyyy}. Visible controls: "
                + await VisibleControlLabelsAsync(page));

        // The file may come from this page or from a tab the portal opens, so listen on every page of the login.
        var context = page.Context;
        var direct = new TaskCompletionSource<IDownload>(TaskCreationOptions.RunContinuationsAsynchronously);
        var trace = new EInvoiceTrace(traceFolder);
        void OnDownload(object? _, IDownload file) => direct.TrySetResult(file);
        void OnPage(object? _, IPage opened) => opened.Download += OnDownload;
        void OnResponse(object? _, IResponse response) => trace.Add(response);
        foreach (var existing in context.Pages)
            existing.Download += OnDownload;
        context.Page += OnPage;
        context.Response += OnResponse;
        try
        {
            if (requestedAtUtc is { } asked)
            {
                var due = DateTime.UtcNow - asked >= EInvoicePrepareTime;
                var ready = await ReadEInvoiceHistoryAsync(page, IndiaDate(asked), acceptUndated: due);
                var history = await trace.CaptureAsync(context, "4-history");
                return ready.Count == 0 ? (null, history) : (await DownloadAllAsync(page, ready), "");
            }

            await trace.CaptureAsync(context, "1-before-click");
            var preparingBefore = await PreparingNoticesAsync(context);
            await download.ClickAsync();

            var clicked = DateTime.UtcNow;
            var captured = false;
            while (DateTime.UtcNow < clicked.AddSeconds(100))
            {
                if (direct.Task.IsCompletedSuccessfully)
                    return ([await SaveDownloadAsync(direct.Task.Result)], "");
                foreach (var candidate in context.Pages.ToList())
                {
                    if (candidate.IsClosed)
                        continue;
                    var links = await VisibleRolesAsync(candidate, AriaRole.Link, EInvoiceFileLink);
                    if (links.Count == 0)
                        continue;
                    await trace.CaptureAsync(context, "2-files-ready");
                    return (await DownloadAllAsync(candidate, links), "");
                }
                if (!captured && DateTime.UtcNow > clicked.AddSeconds(8))
                {
                    captured = true;
                    await trace.CaptureAsync(context, "2-after-click");
                }
                if (captured && await PreparingNoticesAsync(context) > preparingBefore)
                    break;
                await page.WaitForTimeoutAsync(2_000);
            }
            // A file asked for earlier today is already in the history. One without a date could be old, so it has to wait.
            var today = await ReadEInvoiceHistoryAsync(page, IndiaDate(DateTime.UtcNow), acceptUndated: false);
            var shown = await trace.CaptureAsync(context, "4-history");
            return today.Count == 0 ? (null, shown) : (await DownloadAllAsync(page, today), "");
        }
        finally
        {
            context.Page -= OnPage;
            context.Response -= OnResponse;
            trace.WriteResponses();
        }
    }

    private static DateTime IndiaDate(DateTime utc) => utc.AddMinutes(330).Date;

    private static async Task<List<byte[]>> DownloadAllAsync(IPage page, IReadOnlyList<ILocator> controls)
    {
        var files = new List<byte[]>();
        foreach (var control in controls)
            files.Add(await ClickAndReadDownloadAsync(page, control));
        return files;
    }

    /// <summary>
    /// Opens "E-INVOICE DOWNLOAD HISTORY" on the GSTR-1 page and returns the download controls of the files made on or
    /// after the given day. Files without a readable date are returned only when acceptUndated is set.
    /// </summary>
    private static async Task<List<ILocator>> ReadEInvoiceHistoryAsync(IPage page, DateTime from, bool acceptUndated)
    {
        var titles = page.GetByText(new Regex("^\\s*E-?\\s*INVOICE\\s+DOWNLOAD\\s+HISTORY\\s*$", RegexOptions.IgnoreCase));
        ILocator? title = null;
        for (var index = 0; index < await titles.CountAsync() && title is null; index++)
        {
            if (await IsVisibleAsync(titles.Nth(index)))
                title = titles.Nth(index);
        }
        if (title is null)
            throw new InvalidOperationException("E-INVOICE DOWNLOAD HISTORY was not found on the GSTR-1 page.");
        await title.ClickAsync();

        var fileText = new Regex("download|click|file|part|excel|zip", RegexOptions.IgnoreCase);
        var dated = new List<ILocator>();
        var undated = new List<ILocator>();
        var onlyOld = false;
        var deadline = DateTime.UtcNow.AddSeconds(12);
        while (DateTime.UtcNow < deadline && dated.Count + undated.Count == 0)
        {
            await page.WaitForTimeoutAsync(1_500);
            var rows = page.Locator("xpath=//tr[not(.//tr) and (.//a or .//button)]");
            for (var index = 0; index < await rows.CountAsync(); index++)
            {
                var row = rows.Nth(index);
                if (!await IsVisibleAsync(row))
                    continue;
                var made = LatestDate(await row.InnerTextAsync());
                if (made < from)
                {
                    onlyOld = true;
                    continue;
                }
                var controls = row.Locator("a, button");
                for (var c = 0; c < await controls.CountAsync(); c++)
                {
                    var control = controls.Nth(c);
                    if (await IsVisibleAsync(control) && fileText.IsMatch(await control.InnerTextAsync()))
                        (made is null ? undated : dated).Add(control);
                }
            }
            // Not when the list has older files: these links would be theirs.
            if (dated.Count + undated.Count == 0 && !onlyOld)
                undated.AddRange(await VisibleRolesAsync(page, AriaRole.Link, EInvoiceFileLink));
        }
        return dated.Count > 0 ? dated : acceptUndated ? undated : [];
    }

    private static DateTime? LatestDate(string text)
    {
        DateTime? latest = null;
        foreach (Match match in Regex.Matches(text, "\\b\\d{1,2}[-/ ](\\d{1,2}|[A-Za-z]{3})[-/ ]\\d{4}\\b"))
        {
            var value = match.Value.Replace('/', '-').Replace(' ', '-');
            if (DateTime.TryParseExact(value, ["d-M-yyyy", "d-MMM-yyyy"], System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var date) && (latest is null || date > latest))
                latest = date;
        }
        return latest;
    }

    private const string EInvoiceFileLink =
        "click here to download|download\\s+excel|^\\s*(download\\s+)?(file|part)\\s*-?\\s*\\d+|\\.zip\\s*$";

    /// <summary>
    /// How many times the open pages say a file is being prepared. Compared before and after the click, because the
    /// page can carry the same words as standing help text.
    /// </summary>
    private static async Task<int> PreparingNoticesAsync(IBrowserContext context)
    {
        var count = 0;
        foreach (var page in context.Pages.ToList())
        {
            try
            {
                if (page.IsClosed) continue;
                var text = await page.Locator("body").InnerTextAsync(new LocatorInnerTextOptions { Timeout = 5_000 });
                count += Regex.Matches(text, "20\\s*min|download\\s+is\\s+in\\s+progress|come\\s+back\\s+in\\s+some\\s+time|being\\s+(generated|prepared)|generation\\s+(is\\s+)?in\\s+progress|request\\s+(for|has|is)[^.]{0,80}(accepted|received|submitted|queued)",
                    RegexOptions.IgnoreCase).Count;
            }
            catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
            {
                // The page is changing; the next round reads it again.
            }
        }
        return count;
    }

    /// <summary>
    /// Keeps what the portal showed during the last e-invoice fetch (picture, text, server replies), because a failed
    /// fetch cannot be explained afterwards. Stays in the e-invoice data folder, which git ignores; each fetch overwrites it.
    /// </summary>
    private sealed class EInvoiceTrace(string folder)
    {
        private readonly List<string> _responses = [];

        public void Add(IResponse response) => _ = AddAsync(response);

        private async Task AddAsync(IResponse response)
        {
            try
            {
                if (response.Request.ResourceType is not ("xhr" or "fetch" or "document"))
                    return;
                var body = "";
                if (response.Headers.TryGetValue("content-type", out var type) && type.Contains("json", StringComparison.OrdinalIgnoreCase))
                {
                    body = await response.TextAsync();
                    if (body.Length > 600) body = body[..600] + "...";
                }
                // The query string is left out because it can carry session values.
                var line = $"{DateTime.Now:HH:mm:ss} {response.Status} {response.Request.Method} {response.Url.Split('?')[0]} {body}";
                lock (_responses)
                    _responses.Add(line);
            }
            catch (Exception ex) when (ex is PlaywrightException or TimeoutException or ObjectDisposedException)
            {
                // The page moved on before the reply could be read.
            }
        }

        /// <summary>Saves every open page and returns a short text of the newest one.</summary>
        public async Task<string> CaptureAsync(IBrowserContext context, string name)
        {
            var shown = "(nothing readable)";
            var index = 0;
            foreach (var page in context.Pages.ToList())
            {
                index++;
                try
                {
                    if (page.IsClosed)
                        continue;
                    var body = await page.Locator("body").InnerTextAsync(new LocatorInnerTextOptions { Timeout = 5_000 });
                    var file = Path.Combine(folder, $"last-fetch-{name}-page{index}");
                    await File.WriteAllTextAsync(file + ".txt", page.Url.Split('?')[0] + Environment.NewLine + body);
                    var main = page.Locator("[ng-view], [ui-view], #main, .content-pane-returns, .content-pane").First;
                    var text = await IsVisibleAsync(main) ? await main.InnerTextAsync() : body;
                    text = Regex.Replace(text, "\\s+", " ").Trim();
                    shown = $"{(text.Length > 350 ? text[..350] + "..." : text)} [{new Uri(page.Url).AbsolutePath}]";
                    await page.ScreenshotAsync(new PageScreenshotOptions { Path = file + ".png", FullPage = true, Timeout = 15_000 });
                }
                catch (Exception ex) when (ex is PlaywrightException or TimeoutException or IOException or UriFormatException)
                {
                    // Evidence only: a page that cannot be captured must not stop the download.
                }
            }
            return shown;
        }

        public void WriteResponses()
        {
            try
            {
                lock (_responses)
                    File.WriteAllLines(Path.Combine(folder, "last-fetch-replies.txt"), _responses);
            }
            catch (IOException)
            {
            }
        }
    }

    private static async Task<ILocator?> FindGstr1TileButtonAsync(IPage page)
    {
        // Anchored, so the GSTR-1A tile is never opened by mistake.
        var titles = page.GetByText(new Regex("^\\s*GSTR\\s*-?\\s*1(\\s*/\\s*IFF)?\\s*$", RegexOptions.IgnoreCase));
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (DateTime.UtcNow < deadline)
        {
            for (var index = 0; index < await titles.CountAsync(); index++)
            {
                var title = titles.Nth(index);
                if (!await IsVisibleAsync(title))
                    continue;
                var button = title.Locator("xpath=ancestor::*[self::div or self::section][.//button][1]")
                    .GetByRole(AriaRole.Button, new LocatorGetByRoleOptions
                    {
                        NameRegex = new Regex("^\\s*(PREPARE\\s+ONLINE|VIEW)\\s*$", RegexOptions.IgnoreCase)
                    }).First;
                if (await IsVisibleAsync(button))
                    return button;
            }
            await page.WaitForTimeoutAsync(1_000);
        }
        return null;
    }

    private async Task<GstPortalStep> DownloadAsync(PortalSession session, CancellationToken ct)
    {
        if (session.EInvoiceMonth is { } einvoiceMonth)
            return await DownloadEInvoiceAsync(session, einvoiceMonth, ct);

        try
        {
            ct.ThrowIfCancellationRequested();
            var page = session.Page!;
            await DismissGstPopupsAsync(page);
            var months = session.MonthsToDownload.Count > 0
                ? session.MonthsToDownload
                : Months(session.Request.DateFrom, session.Request.DateTo).ToList();
            foreach (var month in months)
            {
                ct.ThrowIfCancellationRequested();
                var downloaded = await DownloadMonthAsync(page, month);
                page = downloaded.Page;
                session.Page = page;
                await StoreMonthAsync(downloaded.File, month);
            }

            if (session.RemainingCredentials.Count > 0)
                return await BeginNextCredentialAsync(session, ct);

            var completed = Step(session, "complete", $"Fetched {Gst2BSnapshotService.FormatMonthSpan(months)} and stored them.");
            await RemoveSessionAsync(session.Id);
            return completed;
        }
        catch (Exception ex) when (ex is OperationCanceledException or TimeoutException or PlaywrightException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Step(
                session,
                "error",
                "GST login succeeded, but the GSTR-2B download could not be completed: " + ex.Message);
        }
    }

    private async Task StoreMonthAsync(byte[] file, DateTime month)
    {
        try
        {
            using var scope = _scopes.CreateScope();
            var store = scope.ServiceProvider.GetRequiredService<Gst2BSnapshotService>();
            await using var stream = new MemoryStream(file, writable: false);
            var result = await store.SavePortalFileAsync(stream, $"{month:yyyy-MM}.xlsx");
            if (result.AlreadyFrozen)
                _logger.LogInformation("GSTR-2B {Period} for {Gstin} is already frozen.", month.ToString("yyyy-MM"), result.BuyerGstin);
            else
                _logger.LogInformation("GSTR-2B {Period} for {Gstin} stored: {Sections}.", month.ToString("yyyy-MM"), result.BuyerGstin, result.Sections);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "GSTR-2B {Period} downloaded but was not stored.", month.ToString("yyyy-MM"));
            throw new InvalidOperationException(
                $"GSTR-2B for {month:MMM yyyy} downloaded but could not be saved to the database: {ex.Message}", ex);
        }
    }

    private static async Task<(IPage Page, byte[] File)> DownloadMonthAsync(IPage page, DateTime month)
    {
        page = await EnsureReturnsDashboardAsync(page);
        await SearchReturnPeriodAsync(page, month);

        var gstr2b = page.GetByText("GSTR-2B", new PageGetByTextOptions { Exact = false }).First;
        await gstr2b.WaitForAsync();
        var tile = gstr2b.Locator("xpath=ancestor::*[self::div or self::section][.//button][1]");
        var downloadButton = tile.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions
        {
            NameRegex = new Regex("DOWNLOAD", RegexOptions.IgnoreCase)
        }).First;
        await downloadButton.ClickAsync();
        await page.WaitForTimeoutAsync(1_500);

        var directExcel = page.GetByRole(AriaRole.Button, new PageGetByRoleOptions
        {
            NameRegex = new Regex("DOWNLOAD.*(SUMMARY)?.*EXCEL", RegexOptions.IgnoreCase)
        });
        if (await directExcel.CountAsync() > 0 && await IsVisibleAsync(directExcel.First))
            return (page, NormalizeWorkbook(await ClickAndReadDownloadAsync(page, directExcel.First)));

        return (page, await DownloadGeneratedExcelAsync(page, month));
    }

    private static async Task SearchReturnPeriodAsync(IPage page, DateTime month)
    {
        var financialYearStart = month.Month >= 4 ? month.Year : month.Year - 1;
        var financialYear = $"{financialYearStart}-{(financialYearStart + 1) % 100:00}";
        await SelectPortalFieldAsync(
            page,
            "Financial Year",
            "fin",
            financialYear,
            $"{financialYearStart} - {(financialYearStart + 1) % 100:00}",
            $"{financialYearStart}-{financialYearStart + 1}");
        await page.WaitForTimeoutAsync(750);
        await SelectPortalFieldAsync(page, "Quarter", "quarter", QuarterLabel(month.Month));
        await page.WaitForTimeoutAsync(750);
        await SelectPortalFieldAsync(
            page,
            "Period",
            "mon",
            month.ToString("MMMM", CultureInfo.InvariantCulture),
            month.ToString("MMM", CultureInfo.InvariantCulture));

        var search = page.GetByRole(AriaRole.Button, new PageGetByRoleOptions
        {
            NameRegex = new Regex("^SEARCH$", RegexOptions.IgnoreCase)
        });
        await search.ClickAsync();
        await page.WaitForTimeoutAsync(2_000);
    }

    private static async Task<byte[]> DownloadGeneratedExcelAsync(IPage page, DateTime month)
    {
        var ready = await ReadReadyExcelFilesAsync(page);
        if (ready is not null)
            return ready;

        var generate = await WaitForGenerateExcelAsync(page);
        var direct = page.WaitForDownloadAsync(new PageWaitForDownloadOptions { Timeout = 240_000 });
        _ = direct.ContinueWith(task => task.Exception, TaskContinuationOptions.OnlyOnFaulted);
        await generate.ClickAsync();

        var confirmed = false;
        var deadline = DateTime.UtcNow.AddMinutes(4);
        while (DateTime.UtcNow < deadline)
        {
            if (direct.IsCompletedSuccessfully)
                return NormalizeWorkbook(await SaveDownloadAsync(direct.Result));

            if (await IsVisibleAsync(page.GetByText("no record for GSTR 2B", new PageGetByTextOptions { Exact = false }).First))
                throw new InvalidOperationException(
                    $"GSTR-2B for {month:MMM yyyy} is not available on the GST portal yet.");

            var downloaded = await ReadReadyExcelFilesAsync(page);
            if (downloaded is not null)
                return downloaded;

            if (!confirmed)
            {
                var ok = await FirstVisibleRoleAsync(page, AriaRole.Button, "^OK$");
                if (ok is not null)
                {
                    await ok.ClickAsync();
                    confirmed = true;
                }
            }
            await page.WaitForTimeoutAsync(3_000);
        }

        var labels = await VisibleControlLabelsAsync(page);
        throw new InvalidOperationException(
            $"The GSTR-2B Excel did not download for {month:MMM yyyy}. Visible controls: {labels}");
    }

    private static async Task<ILocator> WaitForGenerateExcelAsync(IPage page)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            var generate = await FirstVisibleRoleAsync(page, AriaRole.Button, "GENERATE\\s+EXCEL\\s+FILE\\s+TO\\s+DOWNLOAD");
            if (generate is not null)
                return generate;
            await page.WaitForTimeoutAsync(1_000);
        }
        throw new InvalidOperationException("GENERATE EXCEL FILE TO DOWNLOAD was not visible. Visible controls: " + await VisibleControlLabelsAsync(page));
    }

    private static async Task<IPage> EnsureReturnsDashboardAsync(IPage page)
    {
        await DismissGstPopupsAsync(page);
        var offline = await FirstVisibleRoleAsync(page, AriaRole.Button, "GENERATE\\s+EXCEL\\s+FILE\\s+TO\\s+DOWNLOAD");
        var back = await FirstVisibleRoleAsync(page, AriaRole.Button, "^BACK$");
        if (offline is not null && back is not null)
        {
            await back.ClickAsync();
            if (await DashboardReadyAsync(page, 25))
                return page;
        }
        if (page.Url.Contains("return.gst.gov.in/returns", StringComparison.OrdinalIgnoreCase) &&
            await DashboardReadyAsync(page, 5))
            return page;
        return await NavigateToReturnsDashboardAsync(page);
    }

    private static async Task<byte[]?> ReadReadyExcelFilesAsync(IPage page)
    {
        var links = await VisibleDetailPartLinksAsync(page);
        if (links.Count == 0)
            links = await VisibleRolesAsync(page, AriaRole.Link, "download\\s+excel|click here to download");
        if (links.Count == 0)
            return null;
        var files = new List<byte[]>();
        foreach (var link in links)
            files.Add(NormalizeWorkbook(await ClickAndReadDownloadAsync(page, link)));
        return CombineWorkbooks(files);
    }

    private static async Task<string> VisibleControlLabelsAsync(IPage page)
    {
        var labels = new List<string>();
        foreach (var frame in page.Frames)
        {
            var controls = frame.Locator("a, button, input[type='button'], input[type='submit']");
            for (var index = 0; index < Math.Min(await controls.CountAsync(), 80); index++)
            {
                var control = controls.Nth(index);
                if (!await IsVisibleAsync(control))
                    continue;
                var label = await control.InnerTextAsync();
                if (string.IsNullOrWhiteSpace(label))
                    label = await control.GetAttributeAsync("value") ?? "";
                label = Regex.Replace(label, "\\s+", " ").Trim();
                if (label.Length == 0 || label.Length > 80)
                    continue;
                if (label.Contains("excel", StringComparison.OrdinalIgnoreCase) ||
                    label.Contains("download", StringComparison.OrdinalIgnoreCase) ||
                    label.Contains("generate", StringComparison.OrdinalIgnoreCase) ||
                    label.Contains("json", StringComparison.OrdinalIgnoreCase))
                    labels.Add(label);
            }
        }
        var text = string.Join(" || ", labels.Distinct(StringComparer.OrdinalIgnoreCase));
        return text.Length == 0 ? "(none)" : text;
    }

    // Large returns are split into a Summary file (Read me with GSTIN and period) and "Details - Part N" files (B2B, B2BA, ...).
    private static async Task<List<ILocator>> VisibleDetailPartLinksAsync(IPage page)
    {
        var links = page.Locator(
            "xpath=//td[not(.//td) and (contains(normalize-space(.), 'Details') or contains(normalize-space(.), 'Summary'))]/following-sibling::td//a");
        var found = new List<ILocator>();
        for (var index = 0; index < await links.CountAsync(); index++)
        {
            var link = links.Nth(index);
            if (await IsVisibleAsync(link))
                found.Add(link);
        }
        return found;
    }

    private static async Task<ILocator?> FirstVisibleRoleAsync(IPage page, AriaRole role, string pattern)
    {
        var matches = await VisibleRolesAsync(page, role, pattern);
        return matches.Count == 0 ? null : matches[0];
    }

    private static async Task<List<ILocator>> VisibleRolesAsync(IPage page, AriaRole role, string pattern)
    {
        var regex = new Regex(pattern, RegexOptions.IgnoreCase);
        var found = new List<ILocator>();
        foreach (var frame in page.Frames)
        {
            var matches = frame.GetByRole(role, new FrameGetByRoleOptions { NameRegex = regex });
            for (var index = 0; index < await matches.CountAsync(); index++)
            {
                var candidate = matches.Nth(index);
                if (await IsVisibleAsync(candidate))
                    found.Add(candidate);
            }
        }
        return found;
    }

    private static byte[] NormalizeWorkbook(byte[] data)
    {
        if (data.Length < 4 || data[0] != (byte)'P' || data[1] != (byte)'K')
            return data;
        using var archive = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read, leaveOpen: false);
        var workbooks = new List<byte[]>();
        foreach (var entry in archive.Entries)
        {
            if (!entry.Name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) || entry.Length == 0)
                continue;
            using var source = entry.Open();
            using var copy = new MemoryStream();
            source.CopyTo(copy);
            workbooks.Add(copy.ToArray());
        }
        if (workbooks.Count == 0)
            return data;
        return CombineWorkbooks(workbooks);
    }

    private static async Task<IPage> NavigateToReturnsDashboardAsync(IPage page)
    {
        await DismissGstPopupsAsync(page);
        if (await DashboardReadyAsync(page, 2))
            return page;

        // A direct jump to return.gst.gov.in lands on Access Denied. Open Returns from the logged-in welcome page.
        page = await OpenServicesWelcomeAsync(page);

        var quick = await FirstVisibleAsync(page, "button, a", "Return Dashboard");
        if (quick is not null)
        {
            try
            {
                var opened = await ClickAndFollowAsync(page, quick);
                if (await DashboardReadyAsync(opened, 20))
                    return opened;
                if (opened != page && !opened.IsClosed)
                    await opened.CloseAsync();
            }
            catch (PlaywrightException)
            {
                await DismissGstPopupsAsync(page);
            }
        }

        for (var attempt = 0; attempt < 3; attempt++)
        {
            await DismissGstPopupsAsync(page);
            if (page.Url.Contains("accessdenied", StringComparison.OrdinalIgnoreCase) ||
                !page.Url.Contains("services.gst.gov.in", StringComparison.OrdinalIgnoreCase))
                page = await OpenServicesWelcomeAsync(page);

            var services = await VisibleTextAsync(page, "Services");
            if (services is not null)
                await services.ClickAsync();
            await page.WaitForTimeoutAsync(700);
            var returns = await VisibleTextAsync(page, "Returns");
            if (returns is not null)
                await returns.ClickAsync();

            var dashboard = await WaitForVisibleAsync(page, "a, button, span, li", "Returns Dashboard", TimeSpan.FromSeconds(15));
            if (dashboard is null)
                continue;

            var target = await ClickAndFollowAsync(page, dashboard);
            if (target.Url.Contains("accessdenied", StringComparison.OrdinalIgnoreCase))
            {
                if (target != page && !target.IsClosed)
                    await target.CloseAsync();
                page = await OpenServicesWelcomeAsync(page);
                continue;
            }
            if (await DashboardReadyAsync(target, 25))
                return target;
            page = target;
        }

        throw new InvalidOperationException("Returns Dashboard did not open. Fetch from GST again.");
    }

    private static async Task<IPage> OpenServicesWelcomeAsync(IPage page)
    {
        if (!page.Url.Contains("/services/auth/fowelcome", StringComparison.OrdinalIgnoreCase))
        {
            await page.GotoAsync("https://services.gst.gov.in/services/auth/fowelcome", new PageGotoOptions
            {
                WaitUntil = WaitUntilState.DOMContentLoaded,
                Timeout = 60_000
            });
        }
        await page.WaitForTimeoutAsync(1_000);
        await DismissGstPopupsAsync(page);
        return page;
    }

    private static async Task<bool> TryOpenReturnsDashboardAsync(IPage page)
    {
        try
        {
            await page.GotoAsync(DashboardUrl, new PageGotoOptions
            {
                WaitUntil = WaitUntilState.DOMContentLoaded,
                Timeout = 60_000
            });
            if (page.Url.Contains("accessdenied", StringComparison.OrdinalIgnoreCase) || page.Url.Contains("/login", StringComparison.OrdinalIgnoreCase))
                return false;
            return await DashboardReadyAsync(page, 25);
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    private static async Task<ILocator?> WaitForVisibleAsync(IPage page, string selector, string text, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow.Add(timeout);
        while (DateTime.UtcNow < deadline)
        {
            var found = await FirstVisibleAsync(page, selector, text);
            if (found is not null)
                return found;
            await page.WaitForTimeoutAsync(500);
        }
        return null;
    }

    private static async Task<IPage> ClickAndFollowAsync(IPage page, ILocator control)
    {
        var popup = page.Context.WaitForPageAsync(new BrowserContextWaitForPageOptions { Timeout = 8_000 });
        await control.ClickAsync();
        try
        {
            var opened = await popup;
            await opened.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
            return opened;
        }
        catch (TimeoutException)
        {
            await page.WaitForLoadStateAsync(LoadState.DOMContentLoaded);
            return page;
        }
    }

    private static async Task<ILocator?> FirstVisibleAsync(IPage page, string selector, string text)
    {
        var filter = new LocatorFilterOptions
        {
            HasTextRegex = new Regex(Regex.Escape(text), RegexOptions.IgnoreCase)
        };
        var matches = page.Locator(selector).Filter(filter);
        for (var index = 0; index < await matches.CountAsync(); index++)
        {
            var match = matches.Nth(index);
            if (!await IsVisibleAsync(match) || await HasVisibleMatchInsideAsync(match, selector, filter))
                continue;
            return match;
        }
        return null;
    }

    // A wrapper such as a full-width <li> also matches the text, but clicking its centre misses the link inside it.
    private static async Task<bool> HasVisibleMatchInsideAsync(ILocator element, string selector, LocatorFilterOptions filter)
    {
        var inner = element.Locator(selector).Filter(filter);
        for (var index = 0; index < await inner.CountAsync(); index++)
        {
            if (await IsVisibleAsync(inner.Nth(index)))
                return true;
        }
        return false;
    }

    private static string NavigationSnapshotPath() => Path.Combine(Path.GetTempPath(), "gst-nav-debug.txt");

    private static async Task<ILocator?> MenuLinkAsync(IPage page, string text)
    {
        var anchors = page.Locator("a");
        ILocator? fallback = null;
        for (var index = 0; index < await anchors.CountAsync(); index++)
        {
            var anchor = anchors.Nth(index);
            if (!await IsVisibleAsync(anchor))
                continue;
            var label = (await anchor.InnerTextAsync()).Replace("\n", " ").Trim();
            if (!label.Contains(text, StringComparison.OrdinalIgnoreCase))
                continue;
            var href = await anchor.GetAttributeAsync("href") ?? "";
            if (href.Contains("return.gst.gov.in", StringComparison.OrdinalIgnoreCase))
                return anchor;
            fallback ??= anchor;
        }
        return fallback;
    }

    private static async Task WriteNavigationSnapshotAsync(IPage page, string stage)
    {
        var lines = new List<string> { $"stage={stage}", $"url={page.Url}" };
        var controls = page.Locator("a, button");
        for (var index = 0; index < Math.Min(await controls.CountAsync(), 250); index++)
        {
            var control = controls.Nth(index);
            if (!await IsVisibleAsync(control))
                continue;
            var label = (await control.InnerTextAsync()).Replace("\n", " ").Trim();
            if (label.Length == 0 || label.Length > 120)
                continue;
            var href = await control.GetAttributeAsync("href") ?? "";
            var onclick = await control.GetAttributeAsync("onclick") ?? "";
            if (label.Contains("Return", StringComparison.OrdinalIgnoreCase) ||
                label.Contains("Service", StringComparison.OrdinalIgnoreCase) ||
                href.Contains("return", StringComparison.OrdinalIgnoreCase) ||
                onclick.Contains("return", StringComparison.OrdinalIgnoreCase))
                lines.Add($"{label} | {href} | {onclick}");
        }
        await File.WriteAllLinesAsync(NavigationSnapshotPath(), lines);
    }

    private static async Task WaitForReturnsDashboardAsync(IPage page)
    {
        if (page.Url.Contains("accessdenied", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("GST redirected the browser to Access Denied while opening Returns Dashboard.");
        if (!await DashboardReadyAsync(page, 25))
            throw new InvalidOperationException("Returns Dashboard opened, but the period list was not ready.");
        await page.WaitForTimeoutAsync(750);
    }

    private static async Task<bool> DashboardReadyAsync(IPage page, int seconds)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < deadline)
        {
            if (page.Url.Contains("accessdenied", StringComparison.OrdinalIgnoreCase))
                return false;
            var selects = page.Locator("select");
            var selectCount = await selects.CountAsync();
            for (var index = 0; index < selectCount; index++)
            {
                if (await IsVisibleAsync(selects.Nth(index)))
                    return true;
            }
            await page.WaitForTimeoutAsync(500);
        }
        return false;
    }

    private static async Task<ILocator?> VisibleTextAsync(IPage page, string text)
    {
        var matches = page.GetByText(text, new PageGetByTextOptions { Exact = true });
        for (var index = 0; index < await matches.CountAsync(); index++)
        {
            var match = matches.Nth(index);
            if (await IsVisibleAsync(match))
                return match;
        }
        return null;
    }

    private static async Task SelectPortalFieldAsync(IPage page, string label, string selectName, params string[] choices)
    {
        for (var attempt = 0; attempt < 60; attempt++)
        {
            var named = page.Locator($"select[name='{selectName}']");
            if (await named.CountAsync() > 0)
            {
                if (await SelectFromElementAsync(named.First, choices))
                    return;
                await page.WaitForTimeoutAsync(500);
                continue;
            }

            var labelled = page.GetByLabel(label, new PageGetByLabelOptions { Exact = false });
            for (var index = 0; index < await labelled.CountAsync(); index++)
            {
                var control = labelled.Nth(index);
                if (!await IsVisibleAsync(control))
                    continue;
                var tag = await control.EvaluateAsync<string>("element => element.tagName.toLowerCase()");
                if (tag == "select" && await SelectFromElementAsync(control, choices))
                    return;

                await control.ClickAsync();
                foreach (var choice in choices)
                {
                    var option = page.GetByRole(AriaRole.Option, new PageGetByRoleOptions
                    {
                        NameRegex = new Regex(Regex.Escape(choice), RegexOptions.IgnoreCase)
                    });
                    for (var optionIndex = 0; optionIndex < await option.CountAsync(); optionIndex++)
                    {
                        if (!await IsVisibleAsync(option.Nth(optionIndex)))
                            continue;
                        await option.Nth(optionIndex).ClickAsync();
                        return;
                    }
                }
            }

            var selects = page.Locator("select");
            for (var index = 0; index < await selects.CountAsync(); index++)
            {
                if (await SelectFromElementAsync(selects.Nth(index), choices))
                    return;
            }
            await page.WaitForTimeoutAsync(500);
        }
        throw new InvalidOperationException(
            $"GST portal {label} option '{choices[0]}' was not found after opening Services > Returns > Returns Dashboard.");
    }

    private static async Task<bool> SelectFromElementAsync(ILocator select, IReadOnlyList<string> choices)
    {
        var options = await select.Locator("option").AllTextContentsAsync();
        foreach (var choice in choices)
        {
            var normalizedChoice = Normalize(choice);
            var match = options.FirstOrDefault(option =>
                Normalize(option).Contains(normalizedChoice, StringComparison.OrdinalIgnoreCase));
            if (match is null)
                continue;
            await select.SelectOptionAsync(new SelectOptionValue { Label = match });
            return true;
        }
        return false;
    }

    private static async Task<byte[]> ClickAndReadDownloadAsync(IPage page, ILocator control)
    {
        var download = await page.RunAndWaitForDownloadAsync(
            async () => await control.ClickAsync(),
            new PageRunAndWaitForDownloadOptions { Timeout = 120_000 });
        return await SaveDownloadAsync(download);
    }

    private static async Task<byte[]> SaveDownloadAsync(IDownload download)
    {
        var tempPath = Path.Combine(Path.GetTempPath(), "gst-2b-" + Guid.NewGuid().ToString("N") + ".xlsx");
        try
        {
            await download.SaveAsAsync(tempPath);
            return await File.ReadAllBytesAsync(tempPath);
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }

    private static byte[] CombineWorkbooks(IReadOnlyList<byte[]> files)
    {
        if (files.Count == 0)
            throw new InvalidOperationException("GST did not download a GSTR-2B workbook.");
        if (files.Count == 1)
            return files[0];

        // The 2B store needs the portal layout back in one workbook: Read me from the Summary, B2B, B2BA, ... from the parts.
        using var output = new XLWorkbook(new MemoryStream(files[0]));
        for (var fileIndex = 1; fileIndex < files.Count; fileIndex++)
        {
            using var input = new XLWorkbook(new MemoryStream(files[fileIndex]));
            foreach (var source in input.Worksheets)
            {
                if (!output.Worksheets.TryGetWorksheet(source.Name, out var target))
                {
                    source.CopyTo(output, source.Name);
                    continue;
                }
                if (!Gst2BSnapshotService.TryFindHeader(source, out var headerRow))
                    continue;

                var lastRow = source.LastRowUsed()?.RowNumber() ?? headerRow;
                var lastColumn = source.LastColumnUsed()?.ColumnNumber() ?? 0;
                var destinationRow = (target.LastRowUsed()?.RowNumber() ?? 0) + 1;
                for (var row = headerRow + 1; row <= lastRow; row++)
                {
                    if (source.Row(row).IsEmpty())
                        continue;
                    for (var column = 1; column <= lastColumn; column++)
                        target.Cell(destinationRow, column).Value = source.Cell(row, column).Value;
                    destinationRow++;
                }
            }
        }

        using var stream = new MemoryStream();
        output.SaveAs(stream);
        return stream.ToArray();
    }

    private async Task<List<PortalCredential>> ResolveCredentialsAsync(string groupLabel, CancellationToken ct)
    {
        var gstins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var connection = _database.CreateConnection())
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = @"
SELECT LTRIM(RTRIM(ISNULL(NewGSTNo, '')))
FROM FactoryInfo WITH (NOLOCK)
WHERE COALESCE(NULLIF(LTRIM(RTRIM(GroupName)), ''), LTRIM(RTRIM(Name))) = @GroupLabel";
            command.Parameters.Add("@GroupLabel", System.Data.SqlDbType.NVarChar, 150).Value = groupLabel.Trim();
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var gstin = NormalizeGstin(Convert.ToString(reader.GetValue(0)));
                if (gstin.Length > 0)
                    gstins.Add(gstin);
            }
        }
        if (gstins.Count == 0)
            throw new ArgumentException($"No GSTIN is configured for company group {groupLabel}.");

        var distinct = MatchCredentials(gstins);
        if (distinct.Count == 0)
            throw new ArgumentException($"No GST portal credential matches the GSTINs in {groupLabel}.");
        return distinct;
    }

    private List<PortalCredential> MatchCredentials(HashSet<string> gstins)
    {
        var matches = new List<PortalCredential>();
        foreach (var workbookPath in CredentialWorkbookPaths())
            matches.AddRange(ReadCredentialWorkbook(workbookPath, gstins));

        if (matches.Count == 0)
        {
            matches.AddRange(GstPortalCredentials.All
                .Where(item => gstins.Contains(item.Gstin))
                .Select(item => new PortalCredential(item.Gstin, item.Login, item.Password)));
        }

        return matches.GroupBy(item => item.Gstin, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First()).ToList();
    }

    private static List<PortalCredential> ReadCredentialWorkbook(string workbookPath, HashSet<string> gstins)
    {
        var matches = new List<PortalCredential>();
        if (!File.Exists(workbookPath))
            return matches;

        using var file = new FileStream(workbookPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var workbook = new XLWorkbook(file);
        var sheet = workbook.Worksheets.First();
        var header = sheet.FirstRowUsed()?.RowNumber() ?? 1;
        var columns = Enumerable.Range(1, sheet.LastColumnUsed()?.ColumnNumber() ?? 0)
            .ToDictionary(column => Normalize(sheet.Cell(header, column).GetString()), column => column);
        var gstinColumn = RequiredColumn(columns, "GSTIN");
        var loginColumn = RequiredColumn(columns, "LOGIN");
        var passwordColumn = RequiredColumn(columns, "PASSWORD");

        for (var row = header + 1; row <= (sheet.LastRowUsed()?.RowNumber() ?? header); row++)
        {
            var gstin = NormalizeGstin(sheet.Cell(row, gstinColumn).GetString());
            if (!gstins.Contains(gstin))
                continue;
            var login = sheet.Cell(row, loginColumn).GetString().Trim();
            var password = sheet.Cell(row, passwordColumn).GetString();
            if (login.Length > 0 && password.Length > 0)
                matches.Add(new PortalCredential(gstin, login, password));
        }

        return matches;
    }

    private IEnumerable<string> CredentialWorkbookPaths()
    {
        var configured = _configuration["GstPortal:CredentialWorkbook"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            yield return Path.GetFullPath(configured);
            yield break;
        }

        var folder = Path.GetFullPath(Path.Combine(_environment.ContentRootPath, ".."));
        var updated = Path.Combine(folder, "password_new.xlsx");
        if (File.Exists(updated))
            yield return updated;

        var match = Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*.xlsx")
                .FirstOrDefault(path => string.Equals(Path.GetFileName(path), "gst login credential.xls.xlsx", StringComparison.OrdinalIgnoreCase))
            : null;
        yield return match ?? Path.Combine(folder, "gst login credential.xls.xlsx");
    }

    private async Task EnterPortalAsync()
    {
        if (!await _portalLock.WaitAsync(TimeSpan.Zero))
            throw new InvalidOperationException("GST login is already running.");
    }

    private async Task CloseIdleSessionsAsync()
    {
        // A login that waits for a large e-invoice file is in use, not idle.
        foreach (var id in _sessions.Values.Where(x => !x.Waiting).Select(x => x.Id).ToArray())
            await RemoveSessionAsync(id);
    }

    private async Task ResetBrowserAsync()
    {
        await _browserLock.WaitAsync();
        try
        {
            if (_browser is not null)
            {
                try { await _browser.DisposeAsync(); }
                catch (PlaywrightException) { }
                _browser = null;
            }
            try { _playwright?.Dispose(); }
            catch (PlaywrightException) { }
            _playwright = null;
        }
        finally
        {
            _browserLock.Release();
        }
    }

    private async Task<IBrowser> GetBrowserAsync(CancellationToken ct)
    {
        if (_browser is { IsConnected: true })
            return _browser;
        await _browserLock.WaitAsync(ct);
        try
        {
            if (_browser is { IsConnected: true })
                return _browser;
            if (_browser is not null)
            {
                try { await _browser.DisposeAsync(); }
                catch (PlaywrightException) { }
                _browser = null;
            }

            LinuxVirtualDisplay.Ensure();
            LiveHostMemory.PrepareForChrome(_cache, _logger);
            _playwright ??= await Playwright.CreateAsync();
            var errors = new List<string>();
            foreach (var options in GstBrowserLaunchAttempts())
            {
                ct.ThrowIfCancellationRequested();
                options.Timeout = (float)BrowserLaunchTimeout.TotalMilliseconds;
                try
                {
                    _browser = await _playwright.Chromium.LaunchAsync(options).WaitAsync(BrowserLaunchTimeout, ct);
                    if (_browser.IsConnected)
                        return _browser;
                    errors.Add("Chrome started but disconnected.");
                    await _browser.DisposeAsync();
                    _browser = null;
                    break;
                }
                catch (TimeoutException)
                {
                    errors.Add("Chrome launch timed out.");
                    _browser = null;
                    try { _playwright?.Dispose(); }
                    catch (PlaywrightException) { }
                    _playwright = null;
                    break;
                }
                catch (PlaywrightException ex)
                {
                    errors.Add(TrimLaunchError(ex.Message));
                    _browser = null;
                    if (OperatingSystem.IsLinux())
                        break;
                }
            }

            throw new InvalidOperationException(
                "GST browser failed to start on the API host. " + string.Join(" | ", errors));
        }
        catch (PlaywrightException ex) when (_browser is null)
        {
            throw new InvalidOperationException(
                "GST browser failed to start on the API host. " + TrimLaunchError(ex.Message),
                ex);
        }
        finally
        {
            _browserLock.Release();
        }
    }

    private static IEnumerable<BrowserTypeLaunchOptions> GstBrowserLaunchAttempts()
    {
        // Headed, but parked off the screen. GST rejects a headless login, and a normal window covers the user's screen.
        var windowsArgs = new[]
        {
            "--disable-blink-features=AutomationControlled",
            "--window-position=-32000,0",
            "--window-size=1280,900"
        };
        var linuxArgs = new[]
        {
            "--disable-blink-features=AutomationControlled",
            "--no-sandbox",
            "--disable-dev-shm-usage",
            "--disable-gpu",
            "--disable-extensions",
            "--disable-background-networking",
            "--disable-sync",
            "--disable-default-apps",
            "--no-first-run",
            "--mute-audio",
            "--renderer-process-limit=2",
            "--window-size=1280,800"
        };

        if (!OperatingSystem.IsLinux())
        {
            yield return new BrowserTypeLaunchOptions
            {
                Headless = false,
                Channel = "chrome",
                Timeout = (float)BrowserLaunchTimeout.TotalMilliseconds,
                IgnoreDefaultArgs = ["--enable-automation"],
                Args = windowsArgs
            };
            yield return new BrowserTypeLaunchOptions
            {
                Headless = false,
                Channel = "msedge",
                Timeout = (float)BrowserLaunchTimeout.TotalMilliseconds,
                IgnoreDefaultArgs = ["--enable-automation"],
                Args = windowsArgs
            };
            yield break;
        }

        // One headed Chrome start on the Xvfb display. A second launch in the same request can take the live host down.
        var chromePath = new[] { "/usr/bin/google-chrome-stable", "/usr/bin/google-chrome", "/opt/google/chrome/chrome" }
            .FirstOrDefault(File.Exists);
        if (chromePath is not null)
            yield return LinuxChromeLaunch(headless: false, channel: null, executablePath: chromePath, linuxArgs);
        else
            yield return LinuxChromeLaunch(headless: false, channel: "chrome", executablePath: null, linuxArgs);
    }

    private static BrowserTypeLaunchOptions LinuxChromeLaunch(bool headless, string? channel, string? executablePath, string[] args)
    {
        return new BrowserTypeLaunchOptions
        {
            Headless = headless,
            Channel = channel,
            ExecutablePath = executablePath,
            Timeout = (float)BrowserLaunchTimeout.TotalMilliseconds,
            IgnoreDefaultArgs = ["--enable-automation"],
            Args = args
        };
    }

    private static string TrimLaunchError(string message)
    {
        message = message.Replace('\n', ' ').Replace('\r', ' ').Trim();
        return message.Length > 700 ? message[..700] : message;
    }

    private PortalSession GetSession(string id)
    {
        if (!_sessions.TryGetValue((id ?? "").Trim(), out var session))
            throw new ArgumentException("GST portal session was not found or has expired.");
        if (DateTimeOffset.UtcNow - session.CreatedAt > SessionLifetime)
        {
            _ = RemoveSessionAsync(session.Id);
            throw new ArgumentException("GST portal session expired. Start again.");
        }
        return session;
    }

    private async Task RemoveExpiredSessionsAsync()
    {
        var expired = _sessions.Values
            .Where(session => !session.Waiting && DateTimeOffset.UtcNow - session.CreatedAt > SessionLifetime)
            .Select(session => session.Id).ToList();
        foreach (var id in expired)
            await RemoveSessionAsync(id);
    }

    private async Task RemoveSessionAsync(string id)
    {
        if (!_sessions.TryRemove(id, out var session))
            return;
        if (session.Context is not null)
        {
            try
            {
                await session.Context.DisposeAsync();
            }
            catch (PlaywrightException)
            {
            }
        }

        // Free the Chrome process once no GST login is waiting. The 512MB live host
        // cannot keep Chrome and a full-year reco in memory together.
        if (_sessions.IsEmpty)
            await ResetBrowserAsync();
    }

    private static async Task OpenLoginPageAsync(IPage page, CancellationToken ct)
    {
        await page.GotoAsync(LoginUrl, new PageGotoOptions
        {
            WaitUntil = WaitUntilState.DOMContentLoaded,
            Timeout = 60_000
        }).WaitAsync(ct);

        try
        {
            await page.Locator("#username").WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Visible,
                Timeout = 30_000
            });
        }
        catch (Exception ex) when (ex is TimeoutException or PlaywrightException)
        {
            var title = "";
            try { title = await page.TitleAsync(); }
            catch (PlaywrightException) { }
            throw new PlaywrightException(
                "GST login fields did not appear. url=" + page.Url + " title=" + title + ". " + ex.Message);
        }
    }

    private static async Task<string> CaptureCaptchaAsync(IPage page)
    {
        var image = page.Locator("#imgCaptcha");
        await image.WaitForAsync(new LocatorWaitForOptions
        {
            State = WaitForSelectorState.Visible,
            Timeout = 30_000
        });

        for (var attempt = 0; attempt < 40; attempt++)
        {
            var ready = await image.EvaluateAsync<bool>(
                "element => element.tagName === 'IMG' && element.complete && element.naturalWidth > 20 && element.naturalHeight > 10");
            if (ready)
            {
                try
                {
                    var dataUrl = await image.EvaluateAsync<string>(
                        """
                        element => {
                            const canvas = document.createElement('canvas');
                            canvas.width = element.naturalWidth;
                            canvas.height = element.naturalHeight;
                            const context = canvas.getContext('2d');
                            context.drawImage(element, 0, 0);
                            return canvas.toDataURL('image/png');
                        }
                        """);
                    if (!string.IsNullOrWhiteSpace(dataUrl) && dataUrl.Length > 200)
                        return dataUrl;
                }
                catch (PlaywrightException)
                {
                    break;
                }
            }
            await page.WaitForTimeoutAsync(250);
        }

        var bytes = await image.ScreenshotAsync();
        return "data:image/png;base64," + Convert.ToBase64String(bytes);
    }

    private static async Task DismissGstPopupsAsync(IPage page)
    {
        // The Aadhaar prompt uses an anchor, not a button, and it can appear a moment after login.
        var modal = page.Locator("#adhrtableV");
        if (await modal.CountAsync() > 0 && !await GstModalOpenAsync(page))
            return;
        if (!await GstModalOpenAsync(page))
        {
            if (!page.Url.Contains("/services/auth/fowelcome", StringComparison.OrdinalIgnoreCase))
                return;
            try
            {
                await modal.WaitForAsync(new LocatorWaitForOptions
                {
                    State = WaitForSelectorState.Visible,
                    Timeout = 8_000
                });
            }
            catch (TimeoutException)
            {
                return;
            }
            catch (PlaywrightException)
            {
                return;
            }
        }

        var remind = modal.Locator("a, button").Filter(new LocatorFilterOptions
        {
            HasTextRegex = new Regex("remind me later", RegexOptions.IgnoreCase)
        });
        if (await remind.CountAsync() > 0)
        {
            try
            {
                await remind.First.ClickAsync(new LocatorClickOptions { Timeout = 5_000 });
            }
            catch (PlaywrightException)
            {
                // The script click below is the fallback when the overlay ignores the first click.
            }
        }

        if (await GstModalOpenAsync(page))
        {
            await page.EvaluateAsync(@"() => {
                const prompt = document.querySelector('#adhrtableV');
                const link = prompt && [...prompt.querySelectorAll('a, button')]
                    .find((el) => /remind me later/i.test(el.innerText || ''));
                if (link) link.click();
            }");
        }

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline && await GstModalOpenAsync(page))
            await page.WaitForTimeoutAsync(200);
    }

    private static async Task<bool> GstModalOpenAsync(IPage page)
    {
        try
        {
            return await page.EvaluateAsync<bool>(@"() => {
                const modal = document.querySelector('#adhrtableV');
                if (!modal) return false;
                const style = getComputedStyle(modal);
                return modal.classList.contains('in') || style.display === 'block';
            }");
        }
        catch
        {
            return false;
        }
    }

    private static async Task EnsureLoginFieldsAsync(IPage page, PortalCredential credential)
    {
        var username = page.Locator("#username");
        var password = page.Locator("#user_pass");
        if (await username.CountAsync() > 0 && string.IsNullOrWhiteSpace(await username.InputValueAsync()))
            await username.FillAsync(credential.Login);
        if (await password.CountAsync() > 0 && string.IsNullOrEmpty(await password.InputValueAsync()))
            await password.FillAsync(credential.Password);
        if (await page.Locator("#imgCaptcha").CountAsync() > 0)
        {
            await page.Locator("#imgCaptcha").WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Visible,
                Timeout = 15_000
            });
        }
    }

    private static string ReadAuthErrorCode(string authBody)
    {
        if (string.IsNullOrWhiteSpace(authBody))
            return "";
        var match = Regex.Match(authBody, "\"errorCode\"\\s*:\\s*\"([^\"]+)\"");
        return match.Success ? match.Groups[1].Value : "";
    }

    private static async Task<string> ReadGstLoginErrorAsync(IPage page)
    {
        try
        {
            var text = await page.Locator("body").InnerTextAsync();
            foreach (var line in text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.Contains("invalid", StringComparison.OrdinalIgnoreCase)
                    || line.Contains("incorrect", StringComparison.OrdinalIgnoreCase)
                    || line.Contains("wrong", StringComparison.OrdinalIgnoreCase)
                    || line.Contains("expired", StringComparison.OrdinalIgnoreCase)
                    || line.Contains("locked", StringComparison.OrdinalIgnoreCase)
                    || line.Contains("does not match", StringComparison.OrdinalIgnoreCase)
                    || line.Contains("letters shown", StringComparison.OrdinalIgnoreCase)
                    || line.Contains("enter valid", StringComparison.OrdinalIgnoreCase))
                    return line.Length > 180 ? line[..180] : line;
            }
        }
        catch
        {
            // The login page text is only a hint.
        }

        return "";
    }

    // The portal clears its "invalid CAPTCHA" flag only on keydown, so a plain fill leaves the form blocked after one rejection.
    private static async Task TypeLikeUserAsync(ILocator input, string? value)
    {
        await input.FillAsync("");
        await input.PressSequentiallyAsync((value ?? "").Trim(), new LocatorPressSequentiallyOptions { Delay = 40 });
    }

    private static async Task<ILocator?> FindOtpInputAsync(IPage page)
    {
        foreach (var selector in new[] { "#otp", "#mobileOtp", "input[name*='otp']", "input[id*='otp']" })
        {
            var locator = page.Locator(selector).First;
            if (await IsVisibleAsync(locator))
                return locator;
        }
        return null;
    }

    private static async Task<bool> IsVisibleAsync(ILocator locator)
    {
        try
        {
            return await locator.IsVisibleAsync();
        }
        catch
        {
            return false;
        }
    }

    private static IEnumerable<DateTime> Months(DateTime from, DateTime to)
    {
        var current = new DateTime(from.Year, from.Month, 1);
        var last = new DateTime(to.Year, to.Month, 1);
        while (current <= last)
        {
            yield return current;
            current = current.AddMonths(1);
        }
    }

    private static string QuarterLabel(int month) => month switch
    {
        >= 4 and <= 6 => "Apr - Jun",
        >= 7 and <= 9 => "Jul - Sep",
        >= 10 and <= 12 => "Oct - Dec",
        _ => "Jan - Mar"
    };

    private static int RequiredColumn(Dictionary<string, int> columns, string name)
    {
        var match = columns.FirstOrDefault(pair => pair.Key == name || pair.Key.Contains(name, StringComparison.Ordinal));
        return match.Value > 0
            ? match.Value
            : throw new InvalidOperationException($"GST credential workbook is missing the {name} column.");
    }

    private static string Normalize(string? value) =>
        new((value ?? "").Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static string NormalizeGstin(string? value) =>
        new((value ?? "").Where(character => !char.IsWhiteSpace(character)).Select(char.ToUpperInvariant).ToArray());

    private static GstPortalStep Step(PortalSession session, string status, string message, string captcha = "") =>
        new()
        {
            SessionId = session.Id,
            Status = status,
            Gstin = session.Gstin,
            CaptchaImage = captcha,
            Message = message,
            CompanyName = session.Request.CompanyName,
            DateFrom = session.Request.DateFrom,
            DateTo = session.Request.DateTo,
            AmountTolerance = session.Request.AmountTolerance
        };

    public async ValueTask DisposeAsync()
    {
        foreach (var id in _sessions.Keys)
            await RemoveSessionAsync(id);
        if (_browser is not null)
            await _browser.DisposeAsync();
        _playwright?.Dispose();
        _browserLock.Dispose();
        _portalLock.Dispose();
    }

    private sealed record PortalCredential(string Gstin, string Login, string Password);

    private sealed class PortalSession
    {
        public string Id { get; set; } = "";
        public IBrowserContext? Context { get; set; }
        public IPage? Page { get; set; }
        public GstPortalStartRequest Request { get; set; } = new();
        public string Gstin { get; set; } = "";
        public PortalCredential? Credential { get; set; }
        public string CaptchaSrc { get; set; } = "";
        public List<DateTime> MonthsToDownload { get; set; } = [];
        /// <summary>Set when this login is for the GSTR-1 e-invoice file instead of GSTR-2B.</summary>
        public DateTime? EInvoiceMonth { get; set; }
        /// <summary>True while GST prepares a large e-invoice file and this login waits for it.</summary>
        public volatile bool Waiting;
        public Queue<PortalCredential> RemainingCredentials { get; set; } = new();
        public DateTimeOffset CreatedAt { get; set; }
    }
}
