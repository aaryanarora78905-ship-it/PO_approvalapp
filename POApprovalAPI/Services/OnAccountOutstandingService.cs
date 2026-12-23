using System.Collections.Concurrent;
using Dapper;
using Microsoft.Extensions.Caching.Memory;
using POApprovalAPI.Models;

namespace POApprovalAPI.Services;

public class OnAccountOutstandingService
{
    private const int CommandTimeoutSeconds = 120;
    private const int AllCompaniesCommandTimeoutSeconds = 300;
    private const string AllCompaniesLabel = "All Companies";
    private const string GroupCompaniesLabel = "Group Companies";
    public const string AllGroupsValue = "all";
    private const string CompaniesCacheKey = "on-account-outstanding-companies-v1";
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(10);

    // One in-flight computation per cache key, so concurrent requests (e.g. warm-up + first user load) share a single DB run.
    private static readonly ConcurrentDictionary<string, Lazy<Task<CachedReport>>> InFlight = new();

    private static readonly string BillRefSqlSingle = BuildBillRefSql(allCompanies: false);
    private static readonly string BillRefSqlAll = BuildBillRefSql(allCompanies: true);
    private static readonly string OnAccountSqlSingle = BuildOnAccountSql(allCompanies: false);
    private static readonly string OnAccountSqlAll = BuildOnAccountSql(allCompanies: true);
    private static readonly string LedgerSummarySqlSingle = BuildLedgerSummarySql(allCompanies: false);
    private static readonly string LedgerSummarySqlAll = BuildLedgerSummarySql(allCompanies: true);

    private readonly DatabaseService _database;
    private readonly IMemoryCache _cache;

    public OnAccountOutstandingService(DatabaseService database, IMemoryCache cache)
    {
        _database = database;
        _cache = cache;
    }

    public async Task<List<OnAccountCompanyOption>> GetCompaniesAsync(CancellationToken ct = default)
    {
        using var connection = _database.CreateConnection();
        const string sql = """
            SELECT fi.srno AS Id, LTRIM(RTRIM(fi.Name)) AS Name, NULLIF(LTRIM(RTRIM(fi.GroupName)), N'') AS GroupName
            FROM dbo.FactoryInfo fi WITH (NOLOCK)
            WHERE ISNULL(LTRIM(RTRIM(fi.Name)), '') <> ''
            ORDER BY LTRIM(RTRIM(fi.Name))
            """;

        var rows = await connection.QueryAsync<OnAccountCompanyOption>(
            new CommandDefinition(sql, commandTimeout: CommandTimeoutSeconds, cancellationToken: ct));

        return rows.ToList();
    }

    private async Task<List<OnAccountCompanyOption>> GetCompaniesCachedAsync(bool refresh, CancellationToken ct)
    {
        if (!refresh && _cache.TryGetValue(CompaniesCacheKey, out List<OnAccountCompanyOption>? cached) && cached is not null)
            return cached;

        var companies = await GetCompaniesAsync(ct);
        _cache.Set(CompaniesCacheKey, companies, CacheTtl);
        return companies;
    }

    /// <param name="group">
    /// Group scope from FactoryInfo.GroupName: <c>"all"</c> = every company that belongs to a group,
    /// any other value = that group's companies. Overrides <paramref name="companyId"/> and is served
    /// by filtering the cached All Companies report.
    /// </param>
    public async Task<OnAccountOutstandingResponse> GetReportAsync(
        int? companyId,
        DateTime? asOnDate,
        string? category,
        string? search,
        bool excludeInterCompany = true,
        bool onlyWithOnAccount = true,
        bool refresh = false,
        string? group = null,
        CancellationToken ct = default)
    {
        var normalizedGroup = string.IsNullOrWhiteSpace(group) ? null : group.Trim();
        var isGroupScope = normalizedGroup is not null;
        var isAllCompanies = isGroupScope || companyId is null or <= 0;
        var effectiveCompanyId = isAllCompanies ? 0 : companyId!.Value;
        var effectiveDate = (asOnDate ?? DateTime.Today).Date;
        var normalizedCategory = (category ?? "all").Trim().ToLowerInvariant();
        var normalizedSearch = (search ?? string.Empty).Trim();

        var reportTask = GetOrComputeAsync(effectiveCompanyId, effectiveDate, refresh, ct);
        HashSet<int>? groupCompanyIds = null;
        string? groupLabel = null;
        if (isGroupScope)
        {
            var companies = await GetCompaniesCachedAsync(refresh, ct);
            var isAllGroups = string.Equals(normalizedGroup, AllGroupsValue, StringComparison.OrdinalIgnoreCase);
            var members = companies
                .Where(c => !string.IsNullOrEmpty(c.GroupName) &&
                            (isAllGroups || string.Equals(c.GroupName, normalizedGroup, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            if (members.Count == 0)
                throw new ArgumentException($"Unknown group company '{normalizedGroup}'.");

            groupCompanyIds = members.Select(c => c.Id).ToHashSet();
            groupLabel = isAllGroups ? GroupCompaniesLabel : $"{members[0].GroupName} (Group)";
            normalizedGroup = isAllGroups ? AllGroupsValue : members[0].GroupName;
        }

        var (report, fromCache) = await reportTask;

        var rows = report.Rows
            .Where(r => groupCompanyIds is null || groupCompanyIds.Contains(r.Row.CompanyId))
            .Where(r => !(excludeInterCompany && r.IsInterCompany))
            .Where(r => !(onlyWithOnAccount && r.Row.OnAccountSum == 0m))
            .Where(r => MatchesCategory(normalizedCategory, r.Row.Category, r.Row.Under))
            .Where(r => string.IsNullOrEmpty(normalizedSearch) ||
                        r.Row.LedgerName.Contains(normalizedSearch, StringComparison.OrdinalIgnoreCase) ||
                        r.Row.Under.Contains(normalizedSearch, StringComparison.OrdinalIgnoreCase))
            .Select(r => r.Row)
            .ToList();

        return new OnAccountOutstandingResponse
        {
            CompanyId = report.CompanyId,
            CompanyName = groupLabel ?? report.CompanyName,
            IsAllCompanies = report.IsAllCompanies && !isGroupScope,
            IsGroupScope = isGroupScope,
            GroupName = normalizedGroup,
            AsOnDate = report.AsOnDate.ToString("yyyy-MM-dd"),
            GeneratedAt = report.GeneratedAt,
            FromCache = fromCache,
            Summary = new OnAccountOutstandingSummary
            {
                TotalLedgers = rows.Count,
                TotalOnAccountSum = Math.Round(rows.Sum(r => r.OnAccountSum), 2, MidpointRounding.AwayFromZero),
                TotalLedgerOutstandingSum = Math.Round(rows.Sum(r => r.LedgerOutstandingSum), 2, MidpointRounding.AwayFromZero),
                TotalAutoFifoBillOutstanding = Math.Round(rows.Sum(r => r.AutoFifoBillOutstanding), 2, MidpointRounding.AwayFromZero),
            },
            Rows = rows,
        };
    }

    private async Task<(CachedReport Report, bool FromCache)> GetOrComputeAsync(
        int companyId, DateTime asOnDate, bool refresh, CancellationToken ct)
    {
        var key = $"on-account-outstanding-v2|{(companyId <= 0 ? "all" : companyId.ToString())}|{asOnDate:yyyy-MM-dd}";

        if (!refresh && _cache.TryGetValue(key, out CachedReport? cached) && cached is not null)
            return (cached, true);

        var lazy = InFlight.GetOrAdd(key, k => new Lazy<Task<CachedReport>>(async () =>
        {
            try
            {
                var computed = await ComputeReportAsync(companyId, asOnDate);
                _cache.Set(key, computed, CacheTtl);
                return computed;
            }
            finally
            {
                InFlight.TryRemove(key, out _);
            }
        }));

        var report = await lazy.Value.WaitAsync(ct);
        return (report, false);
    }

    private async Task<CachedReport> ComputeReportAsync(int companyId, DateTime asOnDate)
    {
        // Shared computation: not tied to any single request's cancellation token.
        var ct = CancellationToken.None;
        var isAllCompanies = companyId <= 0;
        var timeout = isAllCompanies ? AllCompaniesCommandTimeoutSeconds : CommandTimeoutSeconds;
        var parameters = new { CompanyId = companyId, AsOnDate = asOnDate };

        var billRefTask = QueryListAsync<RawBillRow>(
            isAllCompanies ? BillRefSqlAll : BillRefSqlSingle, parameters, timeout, ct);
        var onAccountTask = QueryListAsync<RawBillRow>(
            isAllCompanies ? OnAccountSqlAll : OnAccountSqlSingle, parameters, timeout, ct);
        var ledgerSumTask = QueryListAsync<RawLedgerSumRow>(
            isAllCompanies ? LedgerSummarySqlAll : LedgerSummarySqlSingle, parameters, timeout, ct);
        var companyNameTask = isAllCompanies
            ? Task.FromResult<string?>(AllCompaniesLabel)
            : GetCompanyNameAsync(companyId, ct);
        var companyNamesTask = isAllCompanies
            ? GetCompaniesAsync(ct)
            : Task.FromResult(new List<OnAccountCompanyOption>());

        await Task.WhenAll(billRefTask, onAccountTask, ledgerSumTask, companyNameTask, companyNamesTask);

        var companyName = companyNameTask.Result ?? string.Empty;
        var companyNames = companyNamesTask.Result
            .GroupBy(c => c.Id)
            .ToDictionary(g => g.Key, g => g.First().Name);
        var ledgerSums = ledgerSumTask.Result
            .GroupBy(r => (r.CompanyId, r.LedgerId))
            .ToDictionary(g => g.Key, g => g.Sum(r => r.LedgerOutstandingSum));

        var billRows = MergeBillRows(billRefTask.Result, onAccountTask.Result);
        var resultRows = new List<CachedRow>();

        foreach (var group in billRows.GroupBy(r => (r.CompanyId, r.LedgerId)))
        {
            var first = group.First();

            var onAccountSum = group
                .Where(r => string.IsNullOrEmpty(r.BillNo))
                .Sum(r => r.NetAmount);
            onAccountSum = Math.Round(onAccountSum, 2, MidpointRounding.AwayFromZero);

            var bills = group
                .Where(r => !string.IsNullOrEmpty(r.BillNo) && r.NetAmount != 0m)
                .ToList();

            var drBillsSum = bills.Where(b => b.NetAmount > 0m).Sum(b => b.NetAmount);
            var crBillsAbsSum = bills.Where(b => b.NetAmount < 0m).Sum(b => Math.Abs(b.NetAmount));
            var naturalIsDr = drBillsSum >= crBillsAbsSum;

            decimal autoFifoBillOutstanding;
            decimal unadjustedOnAccount;
            int openBillsAfterFifo = 0;

            if (naturalIsDr)
            {
                var oppositeOnAccountAbs = onAccountSum < 0m ? Math.Abs(onAccountSum) : 0m;
                var pool = oppositeOnAccountAbs + crBillsAbsSum;

                var naturalBills = bills
                    .Where(b => b.NetAmount > 0m)
                    .OrderBy(b => b.BillDate ?? DateTime.MaxValue)
                    .ThenBy(b => b.BillNo, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                decimal remainingSum = 0m;
                foreach (var bill in naturalBills)
                {
                    var rem = bill.NetAmount;
                    if (pool > 0m)
                    {
                        var deduct = Math.Min(pool, rem);
                        rem -= deduct;
                        pool -= deduct;
                    }

                    if (rem > 0.005m)
                    {
                        openBillsAfterFifo++;
                        remainingSum += rem;
                    }
                }

                autoFifoBillOutstanding = Math.Round(remainingSum, 2, MidpointRounding.AwayFromZero);
                unadjustedOnAccount = Math.Round((onAccountSum > 0m ? onAccountSum : 0m) - pool, 2, MidpointRounding.AwayFromZero);
            }
            else
            {
                var oppositeOnAccountAbs = onAccountSum > 0m ? onAccountSum : 0m;
                var pool = oppositeOnAccountAbs + drBillsSum;

                var naturalBills = bills
                    .Where(b => b.NetAmount < 0m)
                    .OrderBy(b => b.BillDate ?? DateTime.MaxValue)
                    .ThenBy(b => b.BillNo, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                decimal remainingSum = 0m;
                foreach (var bill in naturalBills)
                {
                    var rem = Math.Abs(bill.NetAmount);
                    if (pool > 0m)
                    {
                        var deduct = Math.Min(pool, rem);
                        rem -= deduct;
                        pool -= deduct;
                    }

                    if (rem > 0.005m)
                    {
                        openBillsAfterFifo++;
                        remainingSum += rem;
                    }
                }

                autoFifoBillOutstanding = -Math.Round(remainingSum, 2, MidpointRounding.AwayFromZero);
                unadjustedOnAccount = Math.Round((onAccountSum < 0m ? onAccountSum : 0m) + pool, 2, MidpointRounding.AwayFromZero);
            }

            var rawBillSum = Math.Round(bills.Sum(b => b.NetAmount), 2, MidpointRounding.AwayFromZero);
            var ledgerOutstandingSum = ledgerSums.TryGetValue(group.Key, out var ls)
                ? Math.Round(ls, 2, MidpointRounding.AwayFromZero)
                : Math.Round(rawBillSum + onAccountSum, 2, MidpointRounding.AwayFromZero);

            string rowCompanyName;
            if (!isAllCompanies)
                rowCompanyName = string.IsNullOrEmpty(companyName) ? first.CompanyName : companyName;
            else
                rowCompanyName = !string.IsNullOrEmpty(first.CompanyName)
                    ? first.CompanyName
                    : companyNames.GetValueOrDefault(first.CompanyId, string.Empty);

            resultRows.Add(new CachedRow(
                new OnAccountOutstandingRow
                {
                    CompanyId = first.CompanyId,
                    CompanyName = rowCompanyName,
                    LedgerId = first.LedgerId,
                    LedgerName = first.LedgerName,
                    Under = first.Under,
                    Category = first.Category,
                    OnAccountSum = onAccountSum,
                    LedgerOutstandingSum = ledgerOutstandingSum,
                    RawBillOutstandingSum = rawBillSum,
                    AutoFifoBillOutstanding = autoFifoBillOutstanding,
                    UnadjustedOnAccount = unadjustedOnAccount,
                    OpenBillsBeforeFifo = bills.Count,
                    OpenBillsAfterFifo = openBillsAfterFifo,
                },
                IsInterCompanyFlag(first.IsInterCompany)));
        }

        resultRows = resultRows
            .OrderByDescending(r => Math.Abs(r.Row.OnAccountSum))
            .ThenByDescending(r => Math.Abs(r.Row.LedgerOutstandingSum))
            .ThenBy(r => r.Row.LedgerName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new CachedReport(
            companyId,
            companyName,
            isAllCompanies,
            asOnDate,
            DateTime.Now,
            resultRows);
    }

    /// <summary>
    /// The bill-reference query aggregates per (company, ledger, BillNo); the on-account query only ever
    /// contributes to the empty-BillNo bucket, so its partial sum is added to that bucket here. Sums arrive
    /// unrounded and are rounded once after merging, matching ROUND(SUM(...), 2) over the combined rows.
    /// </summary>
    private static List<RawBillRow> MergeBillRows(List<RawBillRow> billRefRows, List<RawBillRow> onAccountRows)
    {
        var onAccountBuckets = new Dictionary<(int, int), RawBillRow>();
        foreach (var row in billRefRows)
        {
            if (string.IsNullOrEmpty(row.BillNo))
                onAccountBuckets[(row.CompanyId, row.LedgerId)] = row;
        }

        var merged = new List<RawBillRow>(billRefRows.Count + onAccountRows.Count);
        merged.AddRange(billRefRows);

        foreach (var row in onAccountRows)
        {
            if (onAccountBuckets.TryGetValue((row.CompanyId, row.LedgerId), out var bucket))
            {
                bucket.NetAmount += row.NetAmount;
                if (string.Compare(row.CompanyName, bucket.CompanyName, StringComparison.OrdinalIgnoreCase) > 0)
                    bucket.CompanyName = row.CompanyName;
            }
            else
            {
                row.BillNo = string.Empty;
                merged.Add(row);
            }
        }

        foreach (var row in merged)
            row.NetAmount = Math.Round(row.NetAmount, 2, MidpointRounding.AwayFromZero);

        merged.RemoveAll(r => r.NetAmount == 0m);
        return merged;
    }

    private async Task<List<T>> QueryListAsync<T>(string sql, object parameters, int timeout, CancellationToken ct)
    {
        using var connection = await Task.Run(() => _database.CreateConnection(), ct);
        var rows = await connection.QueryAsync<T>(
            new CommandDefinition(sql, parameters, commandTimeout: timeout, cancellationToken: ct));
        return rows.AsList();
    }

    private async Task<string?> GetCompanyNameAsync(int companyId, CancellationToken ct)
    {
        using var connection = _database.CreateConnection();
        return await connection.ExecuteScalarAsync<string?>(
            new CommandDefinition(
                "SELECT TOP 1 LTRIM(RTRIM(Name)) FROM dbo.FactoryInfo WITH (NOLOCK) WHERE srno = @CompanyId",
                new { CompanyId = companyId },
                commandTimeout: CommandTimeoutSeconds,
                cancellationToken: ct));
    }

    // ---------------------------------------------------------------------------------------------
    // SQL builders.
    //
    // These inline the branches of dbo.vw_BillWiseTransactionWithOnAccount (and its inner
    // dbo.vw_BillWiseTransaction) with the company / as-on date / bill-wise-ledger filters pushed into
    // every branch. Every filter column is part of each branch's output (and GROUP BY where present),
    // so filtering before the branch's GROUP BY / UNION de-duplication gives the same rows as the view
    // filtered afterwards. Branch expressions must stay in sync with the view definitions.
    // ---------------------------------------------------------------------------------------------

    private const string BillWiseLedgerCheck =
        "LOWER(LTRIM(RTRIM(ISNULL(bwl.IsBillWise, '')))) = 'yes'";

    private static string Filter(bool allCompanies, string companyCol, string? dateCol, string ledgerIdCol, string ledgerNameCol, string companyNameCol)
    {
        var parts = new List<string>();
        if (!allCompanies) parts.Add($"{companyCol} = @CompanyId");
        if (dateCol is not null) parts.Add($"{dateCol} <= @AsOnDate");
        parts.Add(
            $"EXISTS (SELECT 1 FROM dbo.LedgerMaster bwl WITH (NOLOCK) WHERE bwl.srno = {ledgerIdCol} " +
            $"AND bwl.LedgerName = {ledgerNameCol} AND bwl.CompanyName = {companyNameCol} AND {BillWiseLedgerCheck})");
        return string.Join(" AND ", parts);
    }

    private const string LedgerAttributesSelect = """
        COALESCE(NULLIF(LTRIM(RTRIM(lm.LedgerName)), ''), a.LedgerName) AS LedgerName,
        ISNULL(LTRIM(RTRIM(lm.Under)), '') AS Under,
        ISNULL(LTRIM(RTRIM(lm.Category)), '') AS Category,
        ISNULL(LTRIM(RTRIM(CONVERT(nvarchar(20), lm.IsInterCompany))), '') AS IsInterCompany
        """;

    /// <summary>Bill-reference rows (inner vw_BillWiseTransaction), aggregated per bill.</summary>
    private static string BuildBillRefSql(bool allCompanies)
    {
        string F(string co, string? dt, string lid, string lname, string cname) =>
            Filter(allCompanies, co, dt, lid, lname, cname);

        return $"""
            WITH Src AS (
                SELECT pvr.CompanyName AS CompanyName, vendorname AS LedgerName, pv.SysDate AS VoucherDate, RefNo AS BillNo, Date AS BillDate,
                    -Amount AS Amount, pvr.companyId, pvr.VendorID AS LedgerID
                FROM dbo.PurchaseVoucherREF pvr WITH (NOLOCK)
                INNER JOIN dbo.PurchaseVoucher pv WITH (NOLOCK) ON pvr.companyname = pv.CompanyName AND pvr.StoreInwardNo = pv.StoreInwardNo AND pvr.yr = pv.yr
                    AND pvr.vendorname = pv.SupplierName AND pv.companyId = pvr.companyId AND pv.SupplierID = pvr.VendorID
                LEFT JOIN (SELECT DISTINCT PaymentTermName, Days FROM dbo.PaymentTermsMaster WITH (NOLOCK)) ptm ON ptm.PaymentTermName = pv.paymentterms
                WHERE {F("pvr.companyId", "pv.SysDate", "pvr.VendorID", "pvr.vendorname", "pvr.CompanyName")}

                UNION ALL
                SELECT svr.Companyname, partyname, sv.InvDate, BillNo, BillDate, Amount, svr.companyId, svr.partyID
                FROM dbo.SalesVoucherRef svr WITH (NOLOCK)
                INNER JOIN dbo.SalesVoucher sv WITH (NOLOCK) ON svr.Companyname = sv.CompanyName AND svr.InvNo = sv.InvNo AND svr.yr = sv.InvYear
                    AND svr.companyId = sv.companyId AND svr.partyID = sv.BuyerID
                LEFT JOIN (SELECT DISTINCT PaymentTermName, Days FROM dbo.PaymentTermsMaster WITH (NOLOCK)) ptm ON ptm.PaymentTermName = sv.termsofpayment
                WHERE {F("svr.companyId", "sv.InvDate", "svr.partyID", "svr.partyname", "svr.Companyname")}

                UNION ALL
                SELECT ji.CompanyName, ji.PartyName, j.sysdate, BillNo, ji.BillDate,
                    CASE WHEN ji.[Type] = 'DR' THEN PaidAmount ELSE -PaidAmount END, ji.companyId, ji.PartyID
                FROM dbo.JournalItem ji WITH (NOLOCK)
                INNER JOIN dbo.Journal j WITH (NOLOCK) ON ji.journaltransid = j.transid AND ji.CompanyName = j.CompanyName AND ji.companyId = j.companyId AND ji.PartyID = j.PartyID
                LEFT JOIN (SELECT DISTINCT PaymentTermName, Days FROM dbo.PaymentTermsMaster WITH (NOLOCK)) ptm ON ptm.PaymentTermName = j.paymentterms
                WHERE {F("ji.companyId", "j.sysdate", "ji.PartyID", "ji.PartyName", "ji.CompanyName")}

                UNION ALL
                SELECT pr.CompanyName, p.LedgerTo, p.PaymentDate, BillNo, RefDate, pr.paidamount, pr.companyId, p.LedgerToID
                FROM dbo.PaymentAgstRef pr WITH (NOLOCK)
                INNER JOIN dbo.Payment p WITH (NOLOCK) ON pr.paymenttransid = p.transid AND p.CompanyName = pr.CompanyName AND p.companyId = pr.companyId AND p.LedgerToID = pr.PartyID
                WHERE {F("pr.companyId", "p.PaymentDate", "p.LedgerToID", "p.LedgerTo", "pr.CompanyName")}

                UNION ALL
                SELECT rr.CompanyName, r.LedgerTo, r.PaymentDate, invNo, InvDate, -rr.paidamount, rr.companyId, r.LedgerToID
                FROM dbo.PaymentReceiptAgstRef rr WITH (NOLOCK)
                INNER JOIN dbo.PaymentReceipt r WITH (NOLOCK) ON rr.receipttransid = r.transid AND r.companyname = rr.CompanyName AND r.companyId = rr.companyId AND rr.PartyID = r.LedgerToID
                WHERE {F("rr.companyId", "r.PaymentDate", "r.LedgerToID", "r.LedgerTo", "rr.CompanyName")}

                UNION ALL
                SELECT bp.companyname, bp.LEDGERNAME, bp.SYSDATE, billno, bp.SYSDATE, -PAYABLEAMOUNT, bp.companyId, bp.LEDGERID
                FROM dbo.BillPayble bp WITH (NOLOCK)
                INNER JOIN dbo.LedgerMaster l WITH (NOLOCK) ON bp.companyname = l.CompanyName AND bp.LEDGERNAME = l.LedgerName AND bp.companyId = l.companyId AND l.srno = bp.LEDGERID
                WHERE {F("bp.companyId", "bp.SYSDATE", "bp.LEDGERID", "bp.LEDGERNAME", "bp.companyname")}

                UNION ALL
                SELECT br.companyname, br.LEDGERNAME, br.SYSDATE, billno, br.SYSDATE, RECEIVABLEAMOUNT, br.companyId, br.LEDGERID
                FROM dbo.BillReceivable br WITH (NOLOCK)
                INNER JOIN dbo.LedgerMaster l WITH (NOLOCK) ON br.companyname = l.CompanyName AND br.LEDGERNAME = l.LedgerName AND br.companyId = l.companyId AND br.LEDGERID = l.srno
                WHERE {F("br.companyId", "br.SYSDATE", "br.LEDGERID", "br.LEDGERNAME", "br.companyname")}

                UNION ALL
                SELECT dn.CompanyName, dn.PartyName, dn.sysdate, dn.billno, dn.billDate, dn.TotalDebitAmount, dn.companyId, dn.PartyID
                FROM dbo.DebitNote dn WITH (NOLOCK)
                WHERE {F("dn.companyId", "dn.sysdate", "dn.PartyID", "dn.PartyName", "dn.CompanyName")}

                UNION ALL
                SELECT cn.CompanyName, cn.PartyName, cn.CreditNoteDate, cn.Ref, cn.invDate, -cn.TotalCreditAmount, cn.companyId, cn.PartyID
                FROM dbo.CreditNote cn WITH (NOLOCK)
                WHERE {F("cn.companyId", "cn.CreditNoteDate", "cn.PartyID", "cn.PartyName", "cn.CompanyName")}

                UNION ALL
                SELECT CompanyName, LedgerName, VoucherDate, BillNo, BillDate, Amount, companyId, LedgerID
                FROM (
                    SELECT DISTINCT j.CompanyName, j.PartyName AS LedgerName, j.JournalType, LTRIM(STR(j.JournalNo)) AS VoucherNo, j.sysdate AS VoucherDate,
                        'On Account' AS RefType, '' AS BillNo, CAST('1900-01-01' AS datetime) AS BillDate,
                        CASE WHEN j.Debit > 0 THEN j.Debit ELSE -1 * j.Credit END AS Amount, j.Currency, j.ExchangeRate,
                        CAST('1900-01-01' AS datetime) AS DueDate, j.companyId, j.PartyID AS LedgerID, j.ApprovalStatus
                    FROM dbo.Journal j WITH (NOLOCK)
                    INNER JOIN dbo.LedgerMaster L WITH (NOLOCK) ON L.LedgerName = j.PartyName
                    WHERE j.transid NOT IN (SELECT f.journaltransid FROM dbo.JournalItem f WITH (NOLOCK)) AND L.IsBillWise = 'yes'
                      AND (L.Category LIKE '%Customer%' OR L.Category LIKE '%Service Provider%' OR L.Category LIKE '%Supplier%')
                      AND ISNULL(L.IsInterCompany, 'no') = 'no'
                      AND {F("j.companyId", "j.sysdate", "j.PartyID", "j.PartyName", "j.CompanyName")}
                    UNION
                    SELECT j.CompanyName, j.PartyName, j.JournalType, LTRIM(STR(j.JournalNo)), j.sysdate, 'On Account', '', CAST('1900-01-01' AS datetime),
                        CASE WHEN j.[Type] = 'DR' THEN j.Debit ELSE -1 * j.Credit END, j.Currency, j.ExchangeRate,
                        CAST('1900-01-01' AS datetime), j.companyId, j.PartyID, j.ApprovalStatus
                    FROM dbo.Journal j WITH (NOLOCK)
                    LEFT JOIN dbo.JournalItem ji WITH (NOLOCK) ON ji.journaltransid = j.transid
                    WHERE ji.JournalNo IS NULL
                      AND {F("j.companyId", "j.sysdate", "j.PartyID", "j.PartyName", "j.CompanyName")}
                ) jo
            ),
            Agg AS (
                SELECT
                    companyId AS CompanyId,
                    LedgerID AS LedgerId,
                    ISNULL(LTRIM(RTRIM(BillNo)), '') AS BillNo,
                    MAX(LTRIM(RTRIM(CompanyName))) AS CompanyName,
                    MAX(LTRIM(RTRIM(LedgerName))) AS LedgerName,
                    SUM(CAST(CAST(Amount AS float) AS decimal(18, 4))) AS NetAmount,
                    MIN(BillDate) AS MinViewBillDate,
                    MIN(VoucherDate) AS MinVoucherDate
                FROM Src
                GROUP BY companyId, LedgerID, ISNULL(LTRIM(RTRIM(BillNo)), '')
                HAVING ISNULL(LTRIM(RTRIM(BillNo)), '') = ''
                    OR ROUND(SUM(CAST(CAST(Amount AS float) AS decimal(18, 4))), 2) <> 0
            ),
            AbDates AS (
                SELECT
                    ab.companyId AS CompanyId,
                    ab.LedgerId,
                    LTRIM(RTRIM(ab.BillNo)) AS BillNo,
                    MIN(ab.BillDate) AS BillDate
                FROM dbo.AccountBills ab WITH (NOLOCK)
                WHERE {(allCompanies ? "" : "ab.companyId = @CompanyId AND ")}ISNULL(LTRIM(RTRIM(ab.BillNo)), '') <> ''
                GROUP BY ab.companyId, ab.LedgerId, LTRIM(RTRIM(ab.BillNo))
            )
            SELECT
                a.CompanyId,
                a.CompanyName,
                a.LedgerId,
            {LedgerAttributesSelect},
                a.BillNo,
                a.NetAmount,
                COALESCE(abd.BillDate, a.MinViewBillDate, a.MinVoucherDate) AS BillDate
            FROM Agg a
            LEFT JOIN dbo.LedgerMaster lm WITH (NOLOCK) ON lm.srno = a.LedgerId
            LEFT JOIN AbDates abd
                ON abd.CompanyId = a.CompanyId
               AND abd.LedgerId = a.LedgerId
               AND abd.BillNo = a.BillNo
               AND a.BillNo <> ''
            """;
    }

    /// <summary>
    /// On-account branches of vw_BillWiseTransactionWithOnAccount (the de-duplicated UNION group), aggregated per ledger.
    /// All rows have an empty BillNo, so they only feed the on-account bucket.
    /// </summary>
    private static string BuildOnAccountSql(bool allCompanies)
    {
        string F(string co, string? dt, string lid, string lname, string cname) =>
            Filter(allCompanies, co, dt, lid, lname, cname);

        return $"""
            WITH Src (CompanyName, LedgerName, VoucherType, VoucherNo, VoucherDate, RefType, BillNo, BillDate, Amount, Currency, ExcRate, DueDate, companyId, LedgerID, ApprovalStatus) AS (
                SELECT p.CompanyName, p.LedgerTo, p.BankCashPayment, LTRIM(STR(p.PaymentNo)), p.PaymentDate, 'On Account', '', '1900-01-01',
                    ROUND(p.PaymentAmt - ISNULL(SUM(pr.paidamount), 0), 2), p.Currency, p.exchangerate, p.PaymentDate, p.companyId, p.LedgerToID, p.ApprovalStatus
                FROM dbo.Payment p WITH (NOLOCK)
                LEFT JOIN dbo.PaymentAgstRef pr WITH (NOLOCK) ON p.transid = pr.paymenttransid AND p.CompanyName = pr.CompanyName AND p.companyId = pr.companyId AND p.LedgerToID = pr.PartyID
                WHERE {F("p.companyId", "p.PaymentDate", "p.LedgerToID", "p.LedgerTo", "p.CompanyName")}
                GROUP BY p.CompanyName, p.LedgerTo, p.PaymentNo, p.PaymentDate, p.PaymentAmt, p.transid, p.BankCashPayment, p.Currency, p.exchangerate, p.companyId, p.LedgerToID, p.ApprovalStatus
                HAVING ROUND(p.PaymentAmt - ISNULL(SUM(pr.paidamount), 0), 2) != 0

                UNION
                SELECT p.CompanyName, p.LedgerFrom, p.BankCashPayment, LTRIM(STR(p.PaymentNo)), p.PaymentDate, 'On Account', '', '1900-01-01',
                    -ROUND(SUM(p.PaymentAmt), 2), 'Rs.', 1, p.PaymentDate, p.companyId, p.LedgerFromID, p.ApprovalStatus
                FROM dbo.Payment p WITH (NOLOCK)
                WHERE {F("p.companyId", "p.PaymentDate", "p.LedgerFromID", "p.LedgerFrom", "p.CompanyName")}
                GROUP BY p.CompanyName, p.LedgerFrom, p.PaymentNo, p.PaymentDate, p.BankCashPayment, p.companyId, p.LedgerFromID, p.ApprovalStatus
                HAVING ROUND(SUM(p.PaymentAmt), 2) != 0

                UNION
                SELECT r.CompanyName, r.LedgerTo, r.ReceiptType, LTRIM(STR(r.PaymentNo)), r.PaymentDate, 'On Account', '', '1900-01-01',
                    ROUND(-r.PaymentAmt + ISNULL(SUM(rr.PaidAmount), 0), 2), r.currency, r.exchangerate, r.PaymentDate, r.companyId, r.LedgerToID, r.ApprovalStatus
                FROM dbo.PaymentReceipt r WITH (NOLOCK)
                LEFT JOIN dbo.PaymentReceiptAgstRef rr WITH (NOLOCK) ON r.transid = rr.receipttransid AND r.companyname = rr.CompanyName AND r.companyId = rr.companyId AND r.LedgerToID = rr.PartyID
                WHERE {F("r.companyId", "r.PaymentDate", "r.LedgerToID", "r.LedgerTo", "r.CompanyName")}
                GROUP BY r.CompanyName, r.LedgerTo, r.PaymentNo, r.PaymentDate, r.PaymentAmt, r.transid, r.ReceiptType, r.currency, r.exchangerate, r.companyId, r.LedgerToID, r.ApprovalStatus
                HAVING ROUND(-r.PaymentAmt - ISNULL(SUM(CASE WHEN r.PaymentAmt < 0 THEN rr.paidamount ELSE -rr.PaidAmount END), 0), 2) != 0

                UNION
                SELECT r.CompanyName, r.LedgerFrom, r.ReceiptType, LTRIM(STR(r.PaymentNo)), r.PaymentDate, 'On Account', '', '1900-01-01',
                    ROUND(SUM(r.PaymentAmt), 2), 'Rs.', 1, r.PaymentDate, r.companyId, r.LedgerFromID, r.ApprovalStatus
                FROM dbo.PaymentReceipt r WITH (NOLOCK)
                WHERE {F("r.companyId", "r.PaymentDate", "r.LedgerFromID", "r.LedgerFrom", "r.CompanyName")}
                GROUP BY r.CompanyName, r.LedgerFrom, r.PaymentNo, r.PaymentDate, r.PaymentAmt, r.ReceiptType, r.companyId, r.LedgerFromID, r.ApprovalStatus
                HAVING ROUND(SUM(r.PaymentAmt), 2) != 0

                UNION
                SELECT pv.CompanyName, pv.SupplierName, pv.VoucherType, pv.GeneralPurchaseNo, pv.SysDate, 'On Account', '', '1900-01-01',
                    -ROUND(pv.BillAMount - ISNULL(SUM(pvr.Amount), 0), 2), 'Rs.', 1, pv.SysDate, pv.companyId, pv.SupplierID, pv.ApprovalStatus
                FROM dbo.PurchaseVoucher pv WITH (NOLOCK)
                LEFT JOIN dbo.PurchaseVoucherREF pvr WITH (NOLOCK) ON pv.CompanyName = pvr.companyname AND pv.yr = pvr.yr AND pv.SupplierName = pvr.vendorname AND pv.StoreInwardNo = pvr.StoreInwardNo
                WHERE {F("pv.companyId", "pv.SysDate", "pv.SupplierID", "pv.SupplierName", "pv.CompanyName")}
                GROUP BY pv.CompanyName, pv.SupplierName, pv.GeneralPurchaseNo, pv.SysDate, pv.BillAMount, pv.VoucherType, pv.companyId, pv.SupplierID, pv.ApprovalStatus
                HAVING ROUND(pv.BillAMount - ISNULL(SUM(pvr.Amount), 0), 2) != 0

                UNION
                SELECT pv.CompanyName, pv.PurchaseLedger, pv.VoucherType, pv.GeneralPurchaseNo, pv.SysDate, 'On Account', '', '1900-01-01',
                    ROUND(pv.AccessableValue, 2), 'Rs.', 1, pv.SysDate, pv.companyId, pv.PurchaseLedgerID, pv.ApprovalStatus
                FROM dbo.PurchaseVoucher pv WITH (NOLOCK)
                WHERE {F("pv.companyId", "pv.SysDate", "pv.PurchaseLedgerID", "pv.PurchaseLedger", "pv.CompanyName")}

                UNION
                SELECT pvt.CompanyName, pvt.TaxledgerName, CASE WHEN pvt.Debitnotenumber = '' THEN pv.VoucherType ELSE 'Debit Note' END,
                    CASE WHEN pvt.Debitnotenumber = '' THEN pv.GeneralPurchaseNo ELSE pvt.Debitnotenumber END, pvt.sysDate, 'On Account',
                    '', '1900-01-01', CASE WHEN pvt.Debitnotenumber = '' THEN pvt.Amount ELSE -pvt.Amount END, 'Rs.', 1, pvt.SysDate,
                    pvt.companyId, pvt.TaxledgerId, pvt.ApprovalStatus
                FROM dbo.PurchaseVoucherTax pvt WITH (NOLOCK)
                LEFT JOIN dbo.PurchaseVoucher pv WITH (NOLOCK) ON pvt.StoreInwardNo = pv.StoreInwardNo AND pvt.CompanyName = pv.CompanyName AND pvt.yr = pv.yr
                WHERE {F("pvt.companyId", "pvt.sysDate", "pvt.TaxledgerId", "pvt.TaxledgerName", "pvt.CompanyName")}

                UNION
                SELECT sv.CompanyName, sv.BuyerName, sv.VoucherType, sv.InvNo, sv.InvDate, 'On Account', '', '1900-01-01',
                    ROUND(sv.BillAMount - ISNULL(SUM(svr.Amount), 0), 2), 'Rs.', 1, sv.InvDate, sv.companyId, sv.BuyerID, sv.ApprovalStatus
                FROM dbo.SalesVoucher sv WITH (NOLOCK)
                LEFT JOIN dbo.SalesVoucherRef svr WITH (NOLOCK) ON sv.CompanyName = svr.companyname AND sv.InvYear = svr.yr AND sv.InvNo = svr.InvNo
                WHERE {F("sv.companyId", "sv.InvDate", "sv.BuyerID", "sv.BuyerName", "sv.CompanyName")}
                GROUP BY sv.CompanyName, sv.BuyerName, sv.InvNo, sv.InvDate, sv.BillAMount, sv.VoucherType, sv.companyId, sv.BuyerID, sv.ApprovalStatus
                HAVING ROUND(sv.BillAMount - ISNULL(SUM(svr.Amount), 0), 2) != 0

                UNION
                SELECT sv.CompanyName, sv.salesLedger, sv.VoucherType, sv.InvNo, sv.InvDate, 'On Account', '', '1900-01-01',
                    -ROUND(sv.AccessableValue, 2), 'Rs.', 1, sv.SysDate, sv.companyId, sv.salesLedgerID, sv.ApprovalStatus
                FROM dbo.SalesVoucher sv WITH (NOLOCK)
                WHERE {F("sv.companyId", "sv.InvDate", "sv.salesLedgerID", "sv.salesLedger", "sv.CompanyName")}

                UNION
                SELECT svt.CompanyName, svt.TaxledgerName, CASE WHEN svt.CreditNoteNumber = '' THEN sv.VoucherType ELSE 'Credit Note' END,
                    CASE WHEN svt.CreditNoteNumber = '' THEN sv.InvNo ELSE svt.CreditNoteNumber END, svt.sysDate, 'On Account', '', '1900-01-01',
                    CASE WHEN svt.CreditNoteNumber = '' THEN -svt.Amount ELSE svt.Amount END, 'Rs.', 1,
                    svt.SysDate, svt.companyId, svt.TaxledgerID, svt.ApprovalStatus
                FROM dbo.SalesVoucherTax svt WITH (NOLOCK)
                LEFT JOIN dbo.SalesVoucher sv WITH (NOLOCK) ON svt.InvNo = sv.InvNo AND svt.CompanyName = sv.CompanyName AND svt.yr = sv.InvYear
                WHERE {F("svt.companyId", "svt.sysDate", "svt.TaxledgerID", "svt.TaxledgerName", "svt.CompanyName")}

                UNION
                SELECT l.CompanyName, l.LedgerName, 'Opening', '', '1900-01-01', 'On Account', '', '1900-01-01',
                    ROUND(l.Openingbalance - ISNULL(SUM(o.AMOUNT), 0), 2), 'Rs.', 1, '1900-01-01', l.companyId, l.srno, 1
                FROM dbo.LedgerMaster l WITH (NOLOCK)
                LEFT JOIN (
                    SELECT companyname, LEDGERNAME, -PAYABLEAMOUNT AS AMOUNT, companyId FROM dbo.BillPayble WITH (NOLOCK)
                    UNION ALL
                    SELECT companyname, LEDGERNAME, RECEIVABLEAMOUNT, companyId FROM dbo.BillReceivable WITH (NOLOCK)
                ) AS o ON l.CompanyName = o.companyname AND l.LedgerName = o.LEDGERNAME AND l.companyId = o.companyId
                WHERE {F("l.companyId", null, "l.srno", "l.LedgerName", "l.CompanyName")}
                GROUP BY l.CompanyName, l.LedgerName, l.Openingbalance, l.companyId, l.srno
                HAVING ROUND(l.Openingbalance - ISNULL(SUM(o.AMOUNT), 0), 2) != 0

                UNION
                SELECT dn.CompanyName, dn.PurchaseLedger, 'Debit Note', dn.DebitNoteNumber, dn.sysdate, 'On Account', '',
                    '1900-01-01', -dn.Basic, 'Rs.', 1, dn.billDate, dn.companyId, dn.PurchaseLedgerID, dn.ApprovalStatus
                FROM dbo.DebitNote dn WITH (NOLOCK)
                WHERE {F("dn.companyId", "dn.sysdate", "dn.PurchaseLedgerID", "dn.PurchaseLedger", "dn.CompanyName")}

                UNION
                SELECT cn.CompanyName, cn.SalesLedger, 'Credit Note', cn.CreditNoteNumber, cn.invDate, 'On Account', '',
                    '1900-01-01', cn.Basic, 'Rs.', 1, cn.invDate, cn.companyId, cn.SalesLedgerID, cn.ApprovalStatus
                FROM dbo.CreditNote cn WITH (NOLOCK)
                WHERE {F("cn.companyId", "cn.invDate", "cn.SalesLedgerID", "cn.SalesLedger", "cn.CompanyName")}

                UNION
                SELECT c.CompanyName, c.LedgerTo, 'Contra', LTRIM(STR(c.ContraNo)), c.PaymentDate, 'On Account', '', '1900-01-01', c.PaymentAmt,
                    'Rs.', 1, c.PaymentDate, c.companyId, c.LedgerToID, c.ApprovalStatus
                FROM dbo.contra c WITH (NOLOCK)
                WHERE {F("c.companyId", "c.PaymentDate", "c.LedgerToID", "c.LedgerTo", "c.CompanyName")}

                UNION
                SELECT c.CompanyName, c.LedgerFrom, 'Contra', LTRIM(STR(c.ContraNo)), c.PaymentDate, 'On Account', '', '1900-01-01', -SUM(c.PaymentAmt),
                    'Rs.', 1, c.PaymentDate, c.companyId, c.LedgerFromID, c.ApprovalStatus
                FROM dbo.contra c WITH (NOLOCK)
                WHERE {F("c.companyId", "c.PaymentDate", "c.LedgerFromID", "c.LedgerFrom", "c.CompanyName")}
                GROUP BY c.CompanyName, c.LedgerFrom, c.ContraNo, c.PaymentDate, c.companyId, c.LedgerFromID, c.ApprovalStatus
            ),
            Agg AS (
                SELECT
                    companyId AS CompanyId,
                    LedgerID AS LedgerId,
                    MAX(LTRIM(RTRIM(CompanyName))) AS CompanyName,
                    MAX(LTRIM(RTRIM(LedgerName))) AS LedgerName,
                    SUM(CAST(CAST(Amount AS float) AS decimal(18, 4))) AS NetAmount
                FROM Src
                GROUP BY companyId, LedgerID
            )
            SELECT
                a.CompanyId,
                a.CompanyName,
                a.LedgerId,
            {LedgerAttributesSelect},
                CAST('' AS varchar(10)) AS BillNo,
                a.NetAmount,
                CAST('1900-01-01' AS datetime) AS BillDate
            FROM Agg a
            LEFT JOIN dbo.LedgerMaster lm WITH (NOLOCK) ON lm.srno = a.LedgerId
            """;
    }

    private static string BuildLedgerSummarySql(bool allCompanies)
    {
        var companyFilter = allCompanies ? string.Empty : "v.companyId = @CompanyId AND ";
        return $"""
            SELECT
                v.companyId AS CompanyId,
                v.ledgerid AS LedgerId,
                ROUND(SUM(CAST(v.amount AS decimal(18, 4))), 2) AS LedgerOutstandingSum
            FROM dbo.vw_LedgerSummary v WITH (NOLOCK)
            WHERE {companyFilter}v.[Date] <= @AsOnDate
              AND EXISTS (
                  SELECT 1 FROM dbo.LedgerMaster bwl WITH (NOLOCK)
                  WHERE bwl.srno = v.ledgerid AND {BillWiseLedgerCheck})
            GROUP BY v.companyId, v.ledgerid
            """;
    }

    private static bool IsInterCompanyFlag(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var v = value.Trim().ToLowerInvariant();
        return v is "yes" or "y" or "1" or "true";
    }

    private static bool MatchesCategory(string filter, string category, string under)
    {
        if (string.IsNullOrEmpty(filter) || filter == "all")
            return true;

        var cat = (category ?? string.Empty).Trim().ToLowerInvariant();
        var grp = (under ?? string.Empty).Trim().ToLowerInvariant();

        if (filter == "customer")
            return cat.Contains("customer") || cat.Contains("debtor") || grp.Contains("debtor") || grp.Contains("customer");

        if (filter == "supplier")
            return cat.Contains("supplier") || cat.Contains("creditor") || cat.Contains("vendor") || grp.Contains("creditor") || grp.Contains("supplier");

        return cat.Equals(filter, StringComparison.OrdinalIgnoreCase);
    }

    private sealed record CachedRow(OnAccountOutstandingRow Row, bool IsInterCompany);

    private sealed record CachedReport(
        int CompanyId,
        string CompanyName,
        bool IsAllCompanies,
        DateTime AsOnDate,
        DateTime GeneratedAt,
        List<CachedRow> Rows);

    private sealed class RawBillRow
    {
        public int CompanyId { get; set; }
        public string CompanyName { get; set; } = string.Empty;
        public int LedgerId { get; set; }
        public string LedgerName { get; set; } = string.Empty;
        public string Under { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string IsInterCompany { get; set; } = string.Empty;
        public string BillNo { get; set; } = string.Empty;
        public decimal NetAmount { get; set; }
        public DateTime? BillDate { get; set; }
    }

    private sealed class RawLedgerSumRow
    {
        public int CompanyId { get; set; }
        public int LedgerId { get; set; }
        public decimal LedgerOutstandingSum { get; set; }
    }
}
