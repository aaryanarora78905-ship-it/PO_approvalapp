using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using POApprovalAPI.Models;

namespace POApprovalAPI.Services;

/// <summary>
/// Portal version of ERP Account → Master → Ledger → Bulk Copy Ledger (ERP.FrmCopyLedger).
///
/// Source rows: "Master Company" → dbo.CommonLedgerMaster (active, LSTATUS &lt;&gt; 0);
///              any other company → dbo.LedgerMaster for that CompanyName.
/// Target rows: dbo.LedgerMaster (CompanyName + companyId = FactoryInfo.SrNo), one dbo.RecordLog
///              row per created ledger (Flag RG), same as ERP ledger creation.
/// Rights: loginentry LoginRights.LedgerMasterCreat / LedgerMasterDisplay (+ erp_security fallback).
/// </summary>
public class CopyLedgerService
{
    private const int MaxListRows = 2000;
    private const int MaxCopyRows = 500;
    private const int LedgerNameMax = 100;
    private const int GroupNameMax = 100;

    private static readonly string[] CopyColumns =
    {
        "LedgerName", "Under", "Category", "IsTDS", "IsNaturePayment", "Title", "Houseno", "Landmark1",
        "Landmark2", "City", "State", "Country", "Address", "PINCode", "ISMRN", "ISInvoice", "TaxType",
        "BSRCode", "TDSDeductee", "Type", "PercentageofCalculation", "MethodofCalculation", "vatclass",
        "AccessbleValue", "ExciseNo", "PANNo", "ECCNo", "GSTNo", "TINNo", "IECCode", "CSTNo",
        "AliasCompanyName", "TypeOfInvoice", "VATIncluded", "BankAccNo", "MICRCode", "Acctype", "IFSCCode",
        "BranchCode", "BranchName", "PaymentTerms", "ContactNo", "IsBillWise", "servicetax", "BlockName",
        "isAddDepreciation", "SectionCode", "underschedule6", "IsInventory", "IsCostCenter", "RepresentiveName",
        "LVendorCode", "LCompanyCode", "MainCategory", "NewGSTNo", "IsInterCompany", "IsAccClose",
        "IsCashFlowAllow", "fromdate", "Todate", "MSMENumber", "IsPNLAc", "tdsrate", "BankName", "IBANCode",
        "swiftcode", "email", "website", "ContactName", "TelNo2", "FaxNo", "EMAILCC", "IsHold", "IsGovComp",
        "IsTcsApp",
    };

    private readonly DatabaseService _db;

    public CopyLedgerService(DatabaseService db)
    {
        _db = db;
    }

    public async Task<CopyLedgerSetupDto> GetSetupAsync(string? username, CancellationToken ct = default)
    {
        var user = (username ?? "").Trim();
        var (canDisplay, canCreate) = await ResolveRightsAsync(user, ct);

        await using var con = _db.CreateConnection();
        var companies = (await con.QueryAsync<CopyLedgerCompanyDto>(new CommandDefinition("""
            SELECT LTRIM(RTRIM(fi.Name)) AS Name, fi.SrNo AS CompanyId, CAST(0 AS bit) AS IsMaster
            FROM dbo.FactoryInfo fi WITH (NOLOCK)
            WHERE ISNULL(LTRIM(RTRIM(fi.Name)), '') <> ''
            ORDER BY fi.Name
            """, cancellationToken: ct))).ToList();

        companies.Insert(0, new CopyLedgerCompanyDto
        {
            Name = CopyLedgerConstants.MasterCompany,
            CompanyId = 0,
            IsMaster = true,
        });

        return new CopyLedgerSetupDto
        {
            Username = user,
            Companies = companies,
            CanDisplay = canDisplay,
            CanCreate = canCreate,
            SourceNotes = "LoginRights.LedgerMasterDisplay / LedgerMasterCreat + erp_security",
        };
    }

    public async Task<CopyLedgerListDto> GetLedgersAsync(
        string? fromCompany,
        string? toCompany,
        bool commonIncExp,
        string? search,
        string? username,
        CancellationToken ct = default)
    {
        var (canDisplay, canCreate) = await ResolveRightsAsync((username ?? "").Trim(), ct);
        if (!canDisplay && !canCreate)
            throw new UnauthorizedAccessException("No ERP right for Ledger Master (LedgerMasterDisplay / LedgerMasterCreat).");

        var from = string.IsNullOrWhiteSpace(fromCompany) ? CopyLedgerConstants.MasterCompany : fromCompany.Trim();
        var to = (toCompany ?? "").Trim();
        var term = (search ?? "").Trim();
        var isMaster = IsMaster(from);

        await using var con = _db.CreateConnection();
        if (!isMaster && !await CompanyExistsAsync(con, null, from, ct))
            throw new ArgumentException($"Unknown company '{from}'.");

        var sourceTable = isMaster ? "dbo.CommonLedgerMaster" : "dbo.LedgerMaster";
        var where = isMaster
            ? "ISNULL(s.LSTATUS, 1) <> 0"
            : "s.CompanyName = @From";
        where += " AND ISNULL(LTRIM(RTRIM(s.LedgerName)), '') <> ''";
        if (commonIncExp)
            where += " AND s.MainCategory IN ('Income', 'Expenses')";
        if (term.Length > 0)
            where += " AND s.LedgerName LIKE @Term";

        var args = new { From = from, Term = $"%{EscapeLike(term)}%", Max = MaxListRows };

        var total = await con.ExecuteScalarAsync<int>(new CommandDefinition(
            $"SELECT COUNT(*) FROM {sourceTable} s WITH (NOLOCK) WHERE {where}", args, cancellationToken: ct));

        var rows = (await con.QueryAsync<CopyLedgerRowDto>(new CommandDefinition($"""
            SELECT TOP (@Max)
                s.srno AS SrNo,
                ISNULL(s.CompanyName, '') AS CompanyName,
                LTRIM(RTRIM(s.LedgerName)) AS LedgerName,
                ISNULL(s.Under, '') AS GroupName,
                COALESCE(NULLIF(LTRIM(RTRIM(s.NewGSTNo)), ''), NULLIF(LTRIM(RTRIM(s.GSTNo)), ''), 'N.A.') AS Gstin,
                ISNULL(s.Category, '') AS Category,
                ISNULL(s.MainCategory, '') AS MainCategory,
                ISNULL(s.RepresentiveName, '') AS RepName
            FROM {sourceTable} s WITH (NOLOCK)
            WHERE {where}
            ORDER BY s.srno DESC
            """, args, cancellationToken: ct))).ToList();

        var result = new CopyLedgerListDto
        {
            FromCompany = from,
            ToCompany = to,
            TotalCount = total,
            Truncated = total > rows.Count,
            Ledgers = rows,
        };

        if (to.Length > 0 && !IsMaster(to))
        {
            result.TargetLedgers = (await con.QueryAsync<CopyLedgerTargetRowDto>(new CommandDefinition("""
                SELECT ISNULL(t.CompanyName, '') AS CompanyName,
                       LTRIM(RTRIM(t.LedgerName)) AS LedgerName,
                       ISNULL(t.Under, '') AS GroupName
                FROM dbo.LedgerMaster t WITH (NOLOCK)
                WHERE t.CompanyName = @To AND ISNULL(LTRIM(RTRIM(t.LedgerName)), '') <> ''
                ORDER BY t.LedgerName
                """, new { To = to }, cancellationToken: ct))).ToList();

            var existing = new HashSet<string>(
                result.TargetLedgers.Select(t => t.LedgerName),
                StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows)
                row.ExistsInTarget = existing.Contains(row.LedgerName);
        }

        return result;
    }

    public async Task<CopyLedgerResultDto> CopyAsync(CopyLedgerRequest request, CancellationToken ct = default)
    {
        var user = (request.Username ?? "").Trim();
        if (user.Length == 0)
            throw new UnauthorizedAccessException("Login required.");

        var (_, canCreate) = await ResolveRightsAsync(user, ct);
        if (!canCreate)
            throw new UnauthorizedAccessException("No ERP right to create ledgers (LedgerMasterCreat).");

        var from = string.IsNullOrWhiteSpace(request.FromCompany)
            ? CopyLedgerConstants.MasterCompany
            : request.FromCompany.Trim();
        var srNos = (request.SrNos ?? new List<int>()).Where(n => n > 0).Distinct().ToList();
        if (srNos.Count == 0)
            throw new ArgumentException("Select at least one ledger to copy.");
        if (srNos.Count > MaxCopyRows)
            throw new ArgumentException($"Select at most {MaxCopyRows} ledgers per copy.");

        var isMaster = IsMaster(from);
        var sourceTable = isMaster ? "dbo.CommonLedgerMaster" : "dbo.LedgerMaster";

        await using var con = _db.CreateConnection();
        await con.OpenAsync(ct);

        var allCompanies = (await con.QueryAsync<(string Name, int SrNo)>(new CommandDefinition("""
            SELECT LTRIM(RTRIM(fi.Name)) AS Name, fi.SrNo
            FROM dbo.FactoryInfo fi WITH (NOLOCK)
            WHERE ISNULL(LTRIM(RTRIM(fi.Name)), '') <> ''
            """, cancellationToken: ct))).ToList();

        if (!isMaster && !allCompanies.Any(c => string.Equals(c.Name, from, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException($"Unknown company '{from}'.");

        List<(string Name, int SrNo)> targets;
        if (request.CopyToAll)
        {
            targets = allCompanies
                .Where(c => !string.Equals(c.Name, from, StringComparison.OrdinalIgnoreCase))
                .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        else
        {
            var to = (request.ToCompany ?? "").Trim();
            if (to.Length == 0)
                throw new ArgumentException("Select the company to copy to.");
            if (IsMaster(to))
                throw new ArgumentException("Ledgers cannot be copied into Master Company.");
            if (string.Equals(to, from, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Copy From and Copy To must be different companies.");
            var match = allCompanies.FirstOrDefault(c => string.Equals(c.Name, to, StringComparison.OrdinalIgnoreCase));
            if (match.Name == null)
                throw new ArgumentException($"Unknown company '{to}'.");
            targets = new List<(string, int)> { match };
        }

        if (targets.Count == 0)
            throw new ArgumentException("No target companies found.");

        var sourceWhere = isMaster ? "ISNULL(s.LSTATUS, 1) <> 0" : "s.CompanyName = @From";
        var sources = (await con.QueryAsync<(int SrNo, string LedgerName, string Under)>(new CommandDefinition($"""
            SELECT s.srno AS SrNo, LTRIM(RTRIM(s.LedgerName)) AS LedgerName, ISNULL(s.Under, '') AS Under
            FROM {sourceTable} s WITH (NOLOCK)
            WHERE s.srno IN @SrNos AND {sourceWhere}
            """, new { SrNos = srNos, From = from }, cancellationToken: ct))).ToList();

        if (sources.Count == 0)
            throw new ArgumentException("Selected ledgers were not found in the source company.");

        var oversized = sources.Where(s => s.LedgerName.Length > LedgerNameMax || s.Under.Length > GroupNameMax).ToList();
        var copyable = sources.Except(oversized).ToList();

        var colList = string.Join(", ", CopyColumns);
        var selectList = string.Join(", ", CopyColumns.Select(c => c == "LedgerName" ? "LTRIM(RTRIM(s.LedgerName))" : $"s.{c}"));
        var insertSql = $"""
            INSERT INTO dbo.LedgerMaster (CompanyName, companyId, Openingbalance, PendingBalance, RecordLogId, {colList})
            SELECT @To, @ToId, 0, 0, @RecordLogId, {selectList}
            FROM {sourceTable} s
            WHERE s.srno = @SrNo
            """;

        var result = new CopyLedgerResultDto();
        await using var tx = (SqlTransaction)await con.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            foreach (var target in targets)
            {
                var existing = new HashSet<string>(
                    await con.QueryAsync<string>(new CommandDefinition("""
                        SELECT LTRIM(RTRIM(LedgerName))
                        FROM dbo.LedgerMaster WITH (UPDLOCK, HOLDLOCK)
                        WHERE CompanyName = @To
                        """, new { To = target.Name }, tx, cancellationToken: ct)),
                    StringComparer.OrdinalIgnoreCase);

                var companyResult = new CopyLedgerCompanyResultDto
                {
                    CompanyName = target.Name,
                    SkippedCount = oversized.Count,
                };

                foreach (var src in copyable)
                {
                    if (!existing.Add(src.LedgerName))
                    {
                        companyResult.SkippedCount++;
                        continue;
                    }

                    var recordLogId = await con.ExecuteScalarAsync<int>(new CommandDefinition("""
                        INSERT INTO dbo.RecordLog (CreatedOn, CreatedBy, ModifiedOn, ModifiedBy, Flag)
                        VALUES (GETDATE(), @User, GETDATE(), @User, 'RG');
                        SELECT CAST(SCOPE_IDENTITY() AS int);
                        """, new { User = user }, tx, cancellationToken: ct));

                    await con.ExecuteAsync(new CommandDefinition(insertSql, new
                    {
                        To = target.Name,
                        ToId = target.SrNo,
                        RecordLogId = recordLogId,
                        SrNo = src.SrNo,
                    }, tx, cancellationToken: ct));

                    companyResult.CopiedCount++;
                }

                result.CopiedCount += companyResult.CopiedCount;
                result.SkippedCount += companyResult.SkippedCount;
                result.Companies.Add(companyResult);
            }

            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw;
        }

        var where = targets.Count == 1 ? targets[0].Name : $"{targets.Count} companies";
        result.Message = result.CopiedCount == 0
            ? $"Nothing copied — all selected ledgers already exist in {where}."
            : $"Copied {result.CopiedCount} ledger(s) to {where}"
              + (result.SkippedCount > 0 ? $"; skipped {result.SkippedCount} already present." : ".");
        if (oversized.Count > 0)
            result.Message += $" {oversized.Count} ledger(s) skipped: name or group longer than 100 characters.";

        return result;
    }

    private async Task<(bool CanDisplay, bool CanCreate)> ResolveRightsAsync(string username, CancellationToken ct)
    {
        if (username.Length == 0) return (false, false);

        var display = false;
        var create = false;
        try
        {
            await using var con = _db.CreateLoginEntryConnection();
            var row = await con.QueryFirstOrDefaultAsync<(string? Creat, string? Display)>(new CommandDefinition("""
                SELECT TOP 1 LedgerMasterCreat, LedgerMasterDisplay
                FROM dbo.LoginRights WITH (NOLOCK)
                WHERE LOWER(LTRIM(RTRIM(Name))) = LOWER(@u)
                """, new { u = username }, cancellationToken: ct));
            create = IsYes(row.Creat);
            display = IsYes(row.Display);
        }
        catch
        {
            // LoginRights may be briefly unavailable; erp_security fallback still applies.
        }

        try
        {
            await using var con = _db.CreateLoginEntryConnection();
            var rows = await con.QueryAsync<(string Name, bool Display, bool Create)>(new CommandDefinition("""
                SELECT ean.access_name,
                       CONVERT(bit, MAX(CONVERT(int, esa.is_display))),
                       CONVERT(bit, MAX(CONVERT(int, esa.is_create)))
                FROM dbo.erp_security_access esa WITH (NOLOCK)
                INNER JOIN dbo.erp_access_name_list ean WITH (NOLOCK) ON esa.access_id = ean.access_id
                INNER JOIN dbo.erp_security_allocation esal WITH (NOLOCK) ON esa.security_id = esal.security_id
                INNER JOIN dbo.[users] u WITH (NOLOCK) ON esal.[user_id] = u.[user_id]
                WHERE LOWER(LTRIM(RTRIM(u.[user_name]))) = LOWER(@u)
                  AND ean.access_name IN ('LedgerMasterCreat', 'LedgerMasterDisplay')
                GROUP BY ean.access_name
                """, new { u = username }, cancellationToken: ct));
            foreach (var r in rows)
            {
                if (string.Equals(r.Name, "LedgerMasterCreat", StringComparison.OrdinalIgnoreCase) && (r.Display || r.Create))
                    create = true;
                if (string.Equals(r.Name, "LedgerMasterDisplay", StringComparison.OrdinalIgnoreCase) && r.Display)
                    display = true;
            }
        }
        catch
        {
            // Tables may not exist on older DBs; LoginRights remains primary.
        }

        return (display || create, create);
    }

    private static async Task<bool> CompanyExistsAsync(SqlConnection con, SqlTransaction? tx, string name, CancellationToken ct) =>
        await con.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT COUNT(*) FROM dbo.FactoryInfo WITH (NOLOCK) WHERE LTRIM(RTRIM(Name)) = @Name
            """, new { Name = name }, tx, cancellationToken: ct)) > 0;

    private static bool IsMaster(string company) =>
        string.Equals(company.Trim(), CopyLedgerConstants.MasterCompany, StringComparison.OrdinalIgnoreCase);

    private static bool IsYes(string? value) =>
        string.Equals(value?.Trim(), "yes", StringComparison.OrdinalIgnoreCase);

    private static string EscapeLike(string value) =>
        value.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");
}
