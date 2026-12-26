using POApprovalAPI.Services;
using QuestPDF.Infrastructure;
using POApprovalAPI.Interfaces;

// Render captures stdout. Flush each line so a startup failure is visible in the deploy log.
Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });

LoadDotEnvFiles();

var builder = WebApplication.CreateBuilder(args);

// Load secrets: env var first, then built-in defaults for Render/production.
var dbPassword = Environment.GetEnvironmentVariable("DB_PASSWORD");
if (string.IsNullOrWhiteSpace(dbPassword))
    dbPassword = AppSecretsDefaults.DbPassword;

var payrollDbPassword = Environment.GetEnvironmentVariable("PAYROLL_DB_PASSWORD");
if (string.IsNullOrWhiteSpace(payrollDbPassword))
    payrollDbPassword = AppSecretsDefaults.PayrollDbPassword;

var emailPassword = Environment.GetEnvironmentVariable("EMAIL_PASSWORD");
if (string.IsNullOrWhiteSpace(emailPassword))
    emailPassword = AppSecretsDefaults.EmailPassword;

// Build connection strings with secrets
var defaultConnection = builder.Configuration.GetConnectionString("DefaultConnection");
var loginConnection = builder.Configuration.GetConnectionString("LoginEntryConnection");
var productionConnection = builder.Configuration.GetConnectionString("ProductionConnection");
var payrollLoginConnection = builder.Configuration.GetConnectionString("PayrollLoginEntryConnection");

static bool UsesIntegratedSecurity(string? connection)
    => connection?.Contains("Integrated Security=true", StringComparison.OrdinalIgnoreCase) == true
       || connection?.Contains("Integrated Security=SSPI", StringComparison.OrdinalIgnoreCase) == true;

if (!string.IsNullOrEmpty(dbPassword))
{
    if (!UsesIntegratedSecurity(defaultConnection))
        defaultConnection = $"{defaultConnection}Password={dbPassword};";
    if (!UsesIntegratedSecurity(loginConnection))
        loginConnection = $"{loginConnection}Password={dbPassword};";
    if (!string.IsNullOrEmpty(productionConnection) && !UsesIntegratedSecurity(productionConnection))
        productionConnection = $"{productionConnection}Password={dbPassword};";
}

if (!string.IsNullOrEmpty(payrollDbPassword) && !string.IsNullOrEmpty(payrollLoginConnection))
    payrollLoginConnection = $"{payrollLoginConnection}Password={payrollDbPassword};";

if (!string.IsNullOrEmpty(emailPassword))
    builder.Configuration["EmailSettings:Password"] = emailPassword;

// Override connection strings in configuration
builder.Configuration["ConnectionStrings:DefaultConnection"] = defaultConnection;
builder.Configuration["ConnectionStrings:LoginEntryConnection"] = loginConnection;
builder.Configuration["ConnectionStrings:ProductionConnection"] = productionConnection;
builder.Configuration["ConnectionStrings:PayrollLoginEntryConnection"] = payrollLoginConnection;

var loomWipUrls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS")
    ?? builder.Configuration["urls"]
    ?? builder.Configuration["applicationUrl"]
    ?? "";
LoomWip.Configure(defaultConnection, loomWipUrls);

QuestPDF.Settings.License = LicenseType.Community;

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNameCaseInsensitive = true;
        options.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
    });
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = 60_000_000;
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddSingleton<DatabaseService>();
builder.Services.AddScoped<TestWalkService>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<DailyReportService>();
builder.Services.AddScoped<HtmlParserService>();
builder.Services.AddScoped<MessageFormatterService>();
builder.Services.AddScoped<ManagerService>();
builder.Services.Configure<GupshupOptions>(builder.Configuration.GetSection(GupshupOptions.SectionName));
builder.Services.PostConfigure<GupshupOptions>(o =>
{
    var key = Environment.GetEnvironmentVariable("GUPSHUP_API_KEY");
    if (!string.IsNullOrWhiteSpace(key))
        o.ApiKey = key;
});
builder.Services.AddHttpClient<IWhatsAppService, WhatsAppService>(client => client.Timeout = TimeSpan.FromSeconds(30));
builder.Services.Configure<DailyReportDigestOptions>(builder.Configuration.GetSection(DailyReportDigestOptions.SectionName));
builder.Services.AddScoped<DailyReportDigestService>();
builder.Services.AddHostedService<DailyReportDigestBackgroundService>();
builder.Services.AddScoped<DailyReportProcessorService>();
builder.Services.AddScoped<EmailService>();
builder.Services.AddScoped<PoApprovalService>();
builder.Services.AddScoped<IndentApprovalService>();
builder.Services.AddScoped<WorkOrderApprovalService>();
builder.Services.AddScoped<AdvancePaymentService>();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient(nameof(DmsRemoteFileService), client =>
{
    client.Timeout = TimeSpan.FromSeconds(90);
});
builder.Services.AddScoped<DmsAttachmentService>();
builder.Services.AddScoped<DmsRemoteFileService>();
builder.Services.AddScoped<SalesDashboardService>();
builder.Services.AddScoped<BankRequirementsService>();
builder.Services.AddScoped<BankDocumentPackService>();
builder.Services.AddScoped<BobLodgementService>();
builder.Services.AddScoped<GstLiabilityService>();
builder.Services.AddScoped<TdsLiabilityService>();
builder.Services.AddScoped<TdsSectionSheetService>();
builder.Services.AddScoped<ImportJvService>();
builder.Services.AddScoped<GstItc04Service>();
builder.Services.AddScoped<CustomReportService>();
builder.Services.Configure<OrderBookSummaryOptions>(
    builder.Configuration.GetSection(OrderBookSummaryOptions.SectionName));
builder.Services.AddScoped<OrderBookSummaryService>();
builder.Services.AddScoped<ExportBillOverdueService>();
builder.Services.AddScoped<OnAccountOutstandingService>();
builder.Services.AddScoped<ExcelLedgerService>();
builder.Services.AddScoped<BillWiseTransactionService>();
builder.Services.AddScoped<LedgerSummaryService>();
builder.Services.AddScoped<CopyLedgerService>();
builder.Services.AddScoped<ItemStockService>();
builder.Services.AddScoped<StockAnalysisService>();
builder.Services.AddScoped<TestInstanceService>();
builder.Services.AddSingleton<SchemaCopyService>();
builder.Services.AddScoped<MrnService>();
builder.Services.AddScoped<MrnPostService>();
builder.Services.AddScoped<MrnScreenService>();
builder.Services.AddScoped<LaminationEntryService>();
builder.Services.AddScoped<MrnRollMaterialService>();
builder.Services.AddScoped<WarehouseTransferService>();
builder.Services.AddScoped<ItemWarehouseTransferService>();
builder.Services.AddScoped<RmAutoMailReportService>();
builder.Services.AddScoped<PendingPaymentService>();
builder.Services.AddScoped<InvoiceRuleDespatchService>();
builder.Services.AddScoped<InvoiceDocumentService>();
builder.Services.AddScoped<FibcDespatchService>();
builder.Services.AddScoped<SmallBagDespatchService>();
builder.Services.AddScoped<DomesticInvoiceService>();
builder.Services.AddScoped<SalesInvoiceViewerService>();
builder.Services.AddScoped<PlantConsumptionService>();
builder.Services.AddScoped<PlantProductionService>();
builder.Services.AddScoped<PlantAccessService>();
builder.Services.AddScoped<LoomAllocationService>();
builder.Services.AddScoped<Gst2BSnapshotService>();
builder.Services.AddScoped<GstRecoDecisionService>();
builder.Services.AddScoped<GstBillRecoService>();
builder.Services.AddScoped<GstErpVoucherService>();
builder.Services.AddScoped<GstJournalEditService>();
builder.Services.AddSingleton<GstPortalBrowserService>();
builder.Services.AddScoped<IndiaMartSourcingService>();
builder.Services.AddSingleton<IndiaMartPortalService>();
builder.Services.AddScoped<PnlService>();
builder.Services.AddScoped<IntercompanyBalanceService>();
builder.Services.AddScoped<IntercompanyTransactionService>();
builder.Services.AddScoped<GstDocumentSummaryService>();
builder.Services.AddScoped<Gstr1ReturnService>();
builder.Services.AddSingleton<IcegateService>();
builder.Services.AddSingleton<EInvoiceService>();
builder.Services.AddSingleton<IcegateFetcherService>();
builder.Services.AddSingleton<HsnOverrideService>();
builder.Services.AddScoped<BomService>();
builder.Services.AddScoped<BomCreationService>();
builder.Services.AddHttpClient<ForexRateService>(client =>
{
    client.BaseAddress = new Uri("https://api.frankfurter.dev/");
    client.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddScoped<DailyProductionPriceService>();
builder.Services.AddScoped<FibcBuyersService>();
builder.Services.AddScoped<ExhibitionLeadService>();
builder.Services.AddScoped<GateService>();
builder.Services.AddScoped<WovenQuoteService>();
builder.Services.AddScoped<BankStatementService>();
builder.Services.Configure<HrReportsOptions>(
    builder.Configuration.GetSection(HrReportsOptions.SectionName));
builder.Services.Configure<AuthOptions>(
    builder.Configuration.GetSection(AuthOptions.SectionName));
builder.Services.AddScoped<HrAccessService>();
builder.Services.AddScoped<HrReportsService>();
builder.Services.AddScoped<HrSelfServiceService>();
builder.Services.AddScoped<HrEmployeeMasterService>();
builder.Services.AddScoped<HrEmployeeDocumentService>();
builder.Services.AddScoped<HrAttendanceEditService>();
builder.Services.AddScoped<HrMasterService>();
builder.Services.AddSingleton<BomEmailBackgroundService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<BomEmailBackgroundService>());
builder.Services.AddHostedService<BomCacheWarmupService>();
builder.Services.AddHostedService<SalesDashboardCacheWarmupService>();
builder.Services.AddHostedService<GstLiabilityCacheWarmupService>();
builder.Services.AddHostedService<ExportBillOverdueCacheWarmupService>();
builder.Services.AddHostedService<HrMasterCacheWarmupService>();
builder.Services.AddScoped<HrCelebrationService>();
builder.Services.AddScoped<HrPolicyDocumentService>();
builder.Services.AddScoped<HrPayslipService>();
builder.Services.AddScoped<AgeingReportService>();
builder.Services.AddScoped<LedgerStatementChatService>();
builder.Services.AddScoped<ErpFinanceReportService>();
builder.Services.AddScoped<ErpInventoryReportService>();

builder.Services.AddSingleton<SchemaRetrievalService>();
builder.Services.AddSingleton<SchemaCatalogService>();
builder.Services.AddSingleton<SqlGuardService>();

var llmProvider = (Environment.GetEnvironmentVariable("LLM_PROVIDER")
                   ?? builder.Configuration["Llm:Provider"]
                   ?? "gemini").Trim().ToLowerInvariant();
if (llmProvider == "groq")
{
    builder.Services.AddHttpClient<GroqChatService>();
    builder.Services.AddScoped<IChatCompletionService>(sp => sp.GetRequiredService<GroqChatService>());
}
else
{
    builder.Services.AddHttpClient<GeminiChatService>();
    builder.Services.AddScoped<IChatCompletionService>(sp => sp.GetRequiredService<GeminiChatService>());
}

builder.Services.AddScoped<ChatEntityResolutionService>();
builder.Services.AddScoped<ChatOrchestratorService>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod()
              .WithExposedHeaders("X-Row-Count", "X-Truncated", "X-Total-Count", "Content-Disposition");
    });
});

var app = builder.Build();

app.UseCors("AllowFrontend");

// After UseCors so the CORS headers survive; the browser then sees { message } instead of an empty 500.
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var error = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
    if (error != null)
        context.RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger("UnhandledException")
            .LogError(error, "Unhandled exception on {Method} {Path}", context.Request.Method, context.Request.Path);

    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    context.Response.ContentType = "application/json";
    var message = error is null
        ? "Unexpected server error. Please retry."
        : $"Unexpected server error: {(error.Message.Length > 300 ? error.Message[..300] + "…" : error.Message)}";
    await context.Response.WriteAsJsonAsync(new { message });
}));

app.UseSwagger();
app.UseSwaggerUI();

app.MapControllers();
app.MapGet("/", () => Results.Ok("PO Approval API is running!"));
app.MapGet("/api/health", () => Results.Ok(new { ok = true, service = "PO Approval API" }));

if (!LoomWip.Enabled)
{
    try
    {
        using var scope = app.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<DatabaseService>();
        await using var live = database.CreateConnection();
        await LoomWip.PurgeLiveAsync(live, CancellationToken.None);
    }
    catch (Exception ex)
    {
        Console.WriteLine("Loom WIP live purge: " + ex.Message);
    }
}

if (OperatingSystem.IsLinux())
{
    try
    {
        LinuxVirtualDisplay.Ensure();
        Console.WriteLine("GST virtual display ready on " + Environment.GetEnvironmentVariable("DISPLAY"));
    }
    catch (Exception ex)
    {
        Console.WriteLine("GST virtual display: " + ex.Message);
    }
}

var portalImport = Array.FindIndex(args, arg => arg.Equals("--import-2b-portal", StringComparison.OrdinalIgnoreCase));
if (portalImport >= 0)
{
    using var scope = app.Services.CreateScope();
    var store = scope.ServiceProvider.GetRequiredService<Gst2BSnapshotService>();
    var paths = args.Skip(portalImport + 1).TakeWhile(arg => !arg.StartsWith('-')).ToList();
    if (paths.Count == 0)
        throw new ArgumentException("Pass the monthly GSTR-2B workbook paths.");
    foreach (var path in paths)
    {
        await using var stream = File.OpenRead(path);
        var result = await store.SavePortalFileAsync(stream, Path.GetFileName(path));
        var state = result.AlreadyFrozen ? "already frozen" : "stored";
        Console.WriteLine($"{result.GroupName} {result.BuyerGstin} {result.ReturnPeriod:yyyy-MM} {state} rows={result.InsertedRows} {result.Sections}");
    }
    return;
}

var importAt = Array.FindIndex(args, arg => arg.Equals("--import-2b", StringComparison.OrdinalIgnoreCase));
if (importAt >= 0)
{
    var importPath = importAt + 1 < args.Length ? args[importAt + 1] : "";
    using var scope = app.Services.CreateScope();
    var importer = scope.ServiceProvider.GetRequiredService<GstBillRecoService>();
    var saved = importer.ImportFileAsync(importPath).GetAwaiter().GetResult();
    Console.WriteLine($"Saved {saved} 2B bills.");
    return;
}

if (args.Contains("--restore-woven-rates"))
{
    using var scope = app.Services.CreateScope();
    var woven = scope.ServiceProvider.GetRequiredService<WovenQuoteService>();
    var restored = await woven.ReplaceRatesFromSeedAsync();
    Console.WriteLine($"Restored {restored} woven raw-material rates from the workbook.");
    return;
}

app.Run();

static void LoadDotEnvFiles()
{
    var candidates = new[]
    {
        Path.Combine(Directory.GetCurrentDirectory(), ".env"),
        Path.Combine(AppContext.BaseDirectory, ".env"),
        Path.Combine(Directory.GetCurrentDirectory(), "..", ".env"),
    };

    foreach (var path in candidates)
    {
        LoadDotEnvFile(path);
    }
}

static void LoadDotEnvFile(string path)
{
    if (!File.Exists(path))
        return;

    foreach (var rawLine in File.ReadAllLines(path))
    {
        var line = rawLine.Trim();
        if (line.Length == 0 || line.StartsWith('#'))
            continue;

        var separator = line.IndexOf('=');
        if (separator <= 0)
            continue;

        var key = line[..separator].Trim();
        var value = line[(separator + 1)..].Trim();
        if (value.Length >= 2 &&
            ((value.StartsWith('"') && value.EndsWith('"')) ||
             (value.StartsWith('\'') && value.EndsWith('\''))))
        {
            value = value[1..^1];
        }

        if (string.IsNullOrEmpty(key))
            continue;

        // Do not override variables already set (e.g. launchSettings / shell)
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
            Environment.SetEnvironmentVariable(key, value);
    }
}
