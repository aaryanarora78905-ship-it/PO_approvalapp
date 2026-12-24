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
/// Add Ledger: new row in dbo.CommonLedgerMaster (RecordLog via dbo.sp_SaveRecordLog), optionally copied
///             into LedgerMaster for the chosen companies in the same transaction.
/// Edit Ledger: updates one CommonLedgerMaster / LedgerMaster row (RecordLog via dbo.sp_SaveRecordLog);
///              a company-ledger rename cascades through dbo.sp_Update_ledgerName in the same transaction.
/// Rights: loginentry LoginRights.LedgerMasterCreat / LedgerMasterDisplay / LedgerMasterUpdate / UpLedgerName
///         (+ erp_security fallback: is_create on LedgerMasterCreat, is_update on LedgerMasterUpdate / UpLedgerName).
/// </summary>
public class CopyLedgerService
{
    private const int MaxListRows = 2000;
    private const int MaxCopyRows = 500;
    private const int LedgerNameMax = 100;
    private const int GroupNameMax = 100;
    private const string BlankGstin = "N.A.";
    private const string BlankRepName = ".";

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

    private sealed record TextField(string Key, string Column, string Label, Func<CreateLedgerRequest, string?> Get, bool Upper = false);

    /// <summary>Optional text columns of the Add Ledger form. Key = camelCase request property (also used for MaxLengths.Fields).</summary>
    private static readonly TextField[] TextFields =
    {
        new("aliasCompanyName", "AliasCompanyName", "Alias Company Name", r => r.AliasCompanyName),
        new("title", "Title", "Title", r => r.Title),
        new("houseNo", "Houseno", "House No.", r => r.HouseNo),
        new("landmark1", "Landmark1", "Landmark 1", r => r.Landmark1),
        new("landmark2", "Landmark2", "Landmark 2", r => r.Landmark2),
        new("address", "Address", "Address", r => r.Address),
        new("city", "City", "City", r => r.City),
        new("state", "State", "State", r => r.State),
        new("country", "Country", "Country", r => r.Country),
        new("pinCode", "PINCode", "PIN Code", r => r.PinCode),
        new("contactName", "ContactName", "Contact Name", r => r.ContactName),
        new("contactNo", "ContactNo", "Contact No.", r => r.ContactNo),
        new("telNo2", "TelNo2", "Tel No. 2", r => r.TelNo2),
        new("faxNo", "FaxNo", "Fax No.", r => r.FaxNo),
        new("email", "email", "Email", r => r.Email),
        new("emailCc", "EMAILCC", "Email CC", r => r.EmailCc),
        new("website", "website", "Website", r => r.Website),
        new("panNo", "PANNo", "PAN No.", r => r.PanNo, true),
        new("tinNo", "TINNo", "TIN No.", r => r.TinNo, true),
        new("cstNo", "CSTNo", "CST No.", r => r.CstNo, true),
        new("eccNo", "ECCNo", "ECC No.", r => r.EccNo, true),
        new("exciseNo", "ExciseNo", "Excise No.", r => r.ExciseNo, true),
        new("iecCode", "IECCode", "IEC Code", r => r.IecCode, true),
        new("msmeNumber", "MSMENumber", "MSME Number", r => r.MsmeNumber, true),
        new("serviceTax", "servicetax", "Service Tax No.", r => r.ServiceTax, true),
        new("vatClass", "vatclass", "MSME Class", r => r.VatClass),
        new("taxType", "TaxType", "Tax Type", r => r.TaxType),
        new("typeOfInvoice", "TypeOfInvoice", "Type of Invoice", r => r.TypeOfInvoice),
        new("bankName", "BankName", "Bank Name", r => r.BankName),
        new("bankAccNo", "BankAccNo", "Bank A/c No.", r => r.BankAccNo),
        new("accType", "Acctype", "Account Type", r => r.AccType),
        new("ifscCode", "IFSCCode", "IFSC Code", r => r.IfscCode, true),
        new("micrCode", "MICRCode", "MICR Code", r => r.MicrCode),
        new("branchName", "BranchName", "Branch Name", r => r.BranchName),
        new("branchCode", "BranchCode", "Branch Code", r => r.BranchCode),
        new("ibanCode", "IBANCode", "IBAN Code", r => r.IbanCode, true),
        new("swiftCode", "swiftcode", "SWIFT Code", r => r.SwiftCode, true),
        new("natureOfPayment", "IsNaturePayment", "Nature of Payment", r => r.NatureOfPayment),
        new("tdsDeductee", "TDSDeductee", "TDS Deductee", r => r.TdsDeductee),
        new("sectionCode", "SectionCode", "Section Code", r => r.SectionCode),
        new("bsrCode", "BSRCode", "BSR Code", r => r.BsrCode),
        new("methodOfCalculation", "MethodofCalculation", "Method of Calculation", r => r.MethodOfCalculation),
        new("paymentTerms", "PaymentTerms", "Payment Terms", r => r.PaymentTerms),
        new("vendorCode", "LVendorCode", "Vendor Code", r => r.VendorCode),
        new("companyCode", "LCompanyCode", "Company Code", r => r.CompanyCode),
        new("ledgerType", "Type", "Type (Dr/Cr)", r => r.LedgerType, true),
        new("blockName", "BlockName", "Block Name", r => r.BlockName),
        new("underSchedule6", "underschedule6", "Under Schedule VI", r => r.UnderSchedule6),
    };

    /// <summary>ERP flags stored as lowercase 'yes'/'no' (varchar, or padded char for IsInventory/IsCostCenter/IsAccClose/IsCashFlowAllow).</summary>
    private static readonly (string Column, Func<CreateLedgerRequest, bool?> Get, Action<CreateLedgerRequest, bool> Set, bool Default)[] YesNoFlags =
    {
        ("VATIncluded", r => r.VatIncluded, (r, v) => r.VatIncluded = v, false),
        ("AccessbleValue", r => r.AssessableValue, (r, v) => r.AssessableValue = v, false),
        ("IsTDS", r => r.IsTds, (r, v) => r.IsTds = v, false),
        ("IsBillWise", r => r.IsBillWise, (r, v) => r.IsBillWise = v, true),
        ("IsInterCompany", r => r.IsInterCompany, (r, v) => r.IsInterCompany = v, false),
        ("ISMRN", r => r.IsMrn, (r, v) => r.IsMrn = v, false),
        ("ISInvoice", r => r.IsInvoice, (r, v) => r.IsInvoice = v, false),
        ("IsInventory", r => r.IsInventory, (r, v) => r.IsInventory = v, false),
        ("IsCostCenter", r => r.IsCostCenter, (r, v) => r.IsCostCenter = v, false),
        ("IsAccClose", r => r.IsAccClose, (r, v) => r.IsAccClose = v, false),
        ("IsCashFlowAllow", r => r.IsCashFlowAllow, (r, v) => r.IsCashFlowAllow = v, false),
        ("isAddDepreciation", r => r.IsAddDepreciation, (r, v) => r.IsAddDepreciation = v, false),
    };

    /// <summary>ERP flags stored as int 1/0.</summary>
    private static readonly (string Column, Func<CreateLedgerRequest, bool?> Get, Action<CreateLedgerRequest, bool> Set)[] IntFlags =
    {
        ("IsHold", r => r.IsHold, (r, v) => r.IsHold = v),
        ("IsGovComp", r => r.IsGovComp, (r, v) => r.IsGovComp = v),
        ("IsTcsApp", r => r.IsTcsApp, (r, v) => r.IsTcsApp = v),
        ("IsPNLAc", r => r.IsPnlAc, (r, v) => r.IsPnlAc = v),
    };

    /// <summary>Setter per <see cref="TextFields"/> key (key = camelCase of the request property).</summary>
    private static readonly Dictionary<string, System.Reflection.PropertyInfo> TextFieldProps = TextFields.ToDictionary(
        f => f.Key,
        f => typeof(CreateLedgerRequest).GetProperty(char.ToUpperInvariant(f.Key[0]) + f.Key[1..])
             ?? throw new InvalidOperationException($"CreateLedgerRequest has no property for '{f.Key}'."));

    private sealed record LedgerRights(bool CanDisplay, bool CanCreate, bool CanUpdate, bool CanRename)
    {
        public bool CanView => CanDisplay || CanCreate || CanUpdate;
    }

    /// <summary>Distinct CommonLedgerMaster values offered as Add Ledger suggestions (key → column).</summary>
    private static readonly (string Key, string Column)[] LookupColumns =
    {
        ("Titles", "Title"), ("Cities", "City"), ("States", "State"), ("Countries", "Country"),
        ("TaxTypes", "TaxType"), ("InvoiceTypes", "TypeOfInvoice"), ("AccountTypes", "Acctype"),
        ("BankNames", "BankName"), ("PaymentTerms", "PaymentTerms"), ("TdsDeductees", "TDSDeductee"),
        ("TdsSections", "SectionCode"), ("NatureOfPayments", "IsNaturePayment"),
        ("MethodsOfCalculation", "MethodofCalculation"), ("LedgerTypes", "Type"), ("MsmeClasses", "vatclass"),
        ("BlockNames", "BlockName"), ("Schedule6Heads", "underschedule6"),
    };

    private const int MaxLookupValues = 400;

    private readonly DatabaseService _db;

    public CopyLedgerService(DatabaseService db)
    {
        _db = db;
    }

    public async Task<CopyLedgerSetupDto> GetSetupAsync(string? username, CancellationToken ct = default)
    {
        var user = (username ?? "").Trim();
        var rights = await ResolveRightsAsync(user, ct);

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
            CanDisplay = rights.CanDisplay,
            CanCreate = rights.CanCreate,
            CanUpdate = rights.CanUpdate,
            CanRename = rights.CanRename,
            SourceNotes = "LoginRights.LedgerMasterDisplay / LedgerMasterCreat / LedgerMasterUpdate / UpLedgerName + erp_security",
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
        var rights = await ResolveRightsAsync((username ?? "").Trim(), ct);
        if (!rights.CanView)
            throw new UnauthorizedAccessException("No ERP right for Ledger Master (LedgerMasterDisplay / LedgerMasterCreat / LedgerMasterUpdate).");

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

        if (!(await ResolveRightsAsync(user, ct)).CanCreate)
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

        var insertSql = BuildCopyInsertSql(sourceTable);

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

    public async Task<CopyLedgerAddLookupsDto> GetAddLookupsAsync(string? username, CancellationToken ct = default)
    {
        var rights = await ResolveRightsAsync((username ?? "").Trim(), ct);
        if (!rights.CanCreate && !rights.CanUpdate)
            throw new UnauthorizedAccessException("No ERP right to create or update ledgers (LedgerMasterCreat / LedgerMasterUpdate).");

        await using var con = _db.CreateConnection();
        var columns = await LoadLedgerColumnsAsync(con, null, ct);

        var groups = (await con.QueryAsync<CopyLedgerGroupOptionDto>(new CommandDefinition("""
            WITH src AS (
                SELECT LTRIM(RTRIM(Under)) AS G, ISNULL(LTRIM(RTRIM(Category)), '') AS C,
                       ISNULL(LTRIM(RTRIM(MainCategory)), '') AS M
                FROM dbo.CommonLedgerMaster WITH (NOLOCK)
                WHERE ISNULL(LSTATUS, 1) <> 0 AND ISNULL(LTRIM(RTRIM(Under)), '') <> ''
                UNION ALL
                SELECT LTRIM(RTRIM(Under)), ISNULL(LTRIM(RTRIM(Category)), ''), ISNULL(LTRIM(RTRIM(MainCategory)), '')
                FROM dbo.LedgerMaster WITH (NOLOCK)
                WHERE ISNULL(LTRIM(RTRIM(Under)), '') <> ''
            ),
            counted AS (
                SELECT G, C, M, COUNT(*) AS N,
                       ROW_NUMBER() OVER (PARTITION BY G ORDER BY CASE WHEN C <> '' AND M <> '' THEN 0 ELSE 1 END, COUNT(*) DESC) AS Rn,
                       SUM(COUNT(*)) OVER (PARTITION BY G) AS Total
                FROM src
                GROUP BY G, C, M
            )
            SELECT G AS GroupName, C AS Category, M AS MainCategory, CAST(Total AS int) AS LedgerCount
            FROM counted
            WHERE Rn = 1
            ORDER BY G
            """, cancellationToken: ct))).ToList();

        async Task<List<string>> DistinctAsync(string column, string excluded = "") =>
            (await con.QueryAsync<string>(new CommandDefinition($"""
                SELECT V FROM (
                    SELECT LTRIM(RTRIM({column})) AS V FROM dbo.CommonLedgerMaster WITH (NOLOCK)
                    UNION
                    SELECT LTRIM(RTRIM({column})) FROM dbo.LedgerMaster WITH (NOLOCK)
                ) x
                WHERE ISNULL(V, '') NOT IN ('', @Excluded)
                ORDER BY V
                """, new { Excluded = excluded }, cancellationToken: ct))).ToList();

        var applyValues = string.Join(",\n", LookupColumns.Select(l => $"('{l.Key}', l.{QuoteName(l.Column)})"));
        var lookupRows = await con.QueryAsync<(string K, string V)>(new CommandDefinition($"""
            WITH vals AS (
                SELECT v.K, LTRIM(RTRIM(REPLACE(REPLACE(REPLACE(REPLACE(CONVERT(varchar(500), v.V), CHAR(13), ' '), CHAR(10), ' '), CHAR(9), ' '), CHAR(160), ' '))) AS V
                FROM dbo.CommonLedgerMaster l WITH (NOLOCK)
                CROSS APPLY (VALUES {applyValues}) v(K, V)
                WHERE ISNULL(l.LSTATUS, 1) <> 0
            ),
            ranked AS (
                SELECT K, V, ROW_NUMBER() OVER (PARTITION BY K ORDER BY COUNT(*) DESC, V) AS Rn
                FROM vals
                WHERE ISNULL(V, '') NOT IN ('', 'N.A.', '.')
                GROUP BY K, V
            )
            SELECT K, V FROM ranked WHERE Rn <= @Max ORDER BY K, V
            """, new { Max = MaxLookupValues }, cancellationToken: ct));
        var lookup = lookupRows
            .GroupBy(r => r.K)
            .ToDictionary(g => g.Key, g => g.Select(r => r.V).ToList(), StringComparer.OrdinalIgnoreCase);
        List<string> L(string key) => lookup.TryGetValue(key, out var list) ? list : new List<string>();

        return new CopyLedgerAddLookupsDto
        {
            Groups = groups,
            Categories = await DistinctAsync("Category"),
            MainCategories = await DistinctAsync("MainCategory"),
            RepNames = await DistinctAsync("RepresentiveName", BlankRepName),
            Titles = L("Titles"),
            Cities = L("Cities"),
            States = L("States"),
            Countries = L("Countries"),
            TaxTypes = L("TaxTypes"),
            InvoiceTypes = L("InvoiceTypes"),
            AccountTypes = L("AccountTypes"),
            BankNames = L("BankNames"),
            PaymentTerms = L("PaymentTerms"),
            TdsDeductees = L("TdsDeductees"),
            TdsSections = L("TdsSections"),
            NatureOfPayments = L("NatureOfPayments"),
            MethodsOfCalculation = L("MethodsOfCalculation"),
            LedgerTypes = L("LedgerTypes"),
            MsmeClasses = L("MsmeClasses"),
            BlockNames = L("BlockNames"),
            Schedule6Heads = L("Schedule6Heads"),
            MaxLengths = BuildLimits(columns),
        };
    }

    public async Task<CreateLedgerResultDto> CreateAsync(CreateLedgerRequest request, CancellationToken ct = default)
    {
        var user = (request.Username ?? "").Trim();
        if (user.Length == 0)
            throw new UnauthorizedAccessException("Login required.");

        if (!(await ResolveRightsAsync(user, ct)).CanCreate)
            throw new UnauthorizedAccessException("No ERP right to create ledgers (LedgerMasterCreat).");

        var (ledgerName, groupName, category, mainCategory, gstin, repName) = NormalizeBasics(request);

        await using var con = _db.CreateConnection();

        var columns = await LoadLedgerColumnsAsync(con, null, ct);
        var limits = BuildLimits(columns);
        CheckBasicLengths(limits, ledgerName, groupName, category, mainCategory, gstin, repName);

        var optionalValues = BuildOptionalValues(request, limits);

        var targets = await ResolveCreateTargetsAsync(con, request, ct);
        var commonCols = columns
            .Where(c => string.Equals(c.TableName, "CommonLedgerMaster", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (commonCols.Count == 0)
            throw new InvalidOperationException("dbo.CommonLedgerMaster was not found.");

        var masterCompanyName = await con.ExecuteScalarAsync<string?>(new CommandDefinition("""
            SELECT TOP 1 LTRIM(RTRIM(CompanyName)) FROM dbo.CommonLedgerMaster WITH (NOLOCK)
            WHERE ISNULL(LTRIM(RTRIM(CompanyName)), '') <> ''
            ORDER BY srno DESC
            """, cancellationToken: ct));
        if (string.IsNullOrWhiteSpace(masterCompanyName))
            masterCompanyName = CopyLedgerConstants.MasterCompany;

        // No range locks here: the whole table is shared with desktop ERP users, and the unique index
        // IX_CommonLedgerMaster (CompanyName, LedgerName) rejects a concurrent duplicate on insert anyway.
        var duplicate = await con.ExecuteScalarAsync<int?>(new CommandDefinition("""
            SELECT TOP 1 1 FROM dbo.CommonLedgerMaster
            WHERE CompanyName = @Company AND (LedgerName = @Name OR LTRIM(LedgerName) = @Name)
            """, new { Company = masterCompanyName, Name = ledgerName }, cancellationToken: ct));
        if (duplicate is not null)
            throw new LedgerConflictException($"Ledger name already exists: '{ledgerName}' is already in Master Company.");

        var result = new CreateLedgerResultDto { LedgerName = ledgerName };
        await using var tx = (SqlTransaction)await con.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            var recordLogId = await SaveRecordLogAsync(con, tx, user, $"Ledger Master: {ledgerName}", ct);

            var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["CompanyName"] = masterCompanyName,
                ["LedgerName"] = ledgerName,
                ["Under"] = groupName,
                ["Category"] = category,
                ["MainCategory"] = mainCategory,
                ["NewGSTNo"] = gstin,
                ["GSTNo"] = gstin,
                ["RepresentiveName"] = repName,
                ["companyId"] = 0,
                ["Openingbalance"] = 0d,
                ["PendingBalance"] = 0d,
                ["LSTATUS"] = 1,
                ["RecordLogId"] = recordLogId,
            };
            foreach (var (column, value) in optionalValues)
                values[column] = value;

            var srNoCol = commonCols.FirstOrDefault(c => string.Equals(c.ColumnName, "srno", StringComparison.OrdinalIgnoreCase));
            var srNoIsIdentity = srNoCol?.IsIdentity == 1;
            if (srNoCol != null && !srNoIsIdentity)
            {
                values["srno"] = await con.ExecuteScalarAsync<int>(new CommandDefinition("""
                    SELECT ISNULL(MAX(srno), 0) + 1 FROM dbo.CommonLedgerMaster WITH (UPDLOCK, HOLDLOCK)
                    """, transaction: tx, cancellationToken: ct));
            }

            var insertCols = new List<string>();
            var insertVals = new List<string>();
            var args = new DynamicParameters();
            foreach (var col in commonCols.Where(c => c.IsIdentity == 0 && c.IsComputed == 0))
            {
                if (values.TryGetValue(col.ColumnName, out var value) && value is not null)
                {
                    var p = $"p{insertCols.Count}";
                    insertCols.Add(QuoteName(col.ColumnName));
                    insertVals.Add("@" + p);
                    args.Add(p, value);
                }
                // ERP Plastene Menu reads numeric columns with Convert.ToInt32 and crashes on DBNull.
                else if ((IsNumeric(col.DataType) || (col.IsNullable == 0 && col.HasDefault == 0))
                         && RequiredDefault(col.DataType) is { } fallback)
                {
                    insertCols.Add(QuoteName(col.ColumnName));
                    insertVals.Add(fallback);
                }
            }

            var insertSql = $"INSERT INTO dbo.CommonLedgerMaster ({string.Join(", ", insertCols)}) VALUES ({string.Join(", ", insertVals)});";
            if (srNoIsIdentity)
            {
                result.SrNo = await con.ExecuteScalarAsync<int>(new CommandDefinition(
                    insertSql + " SELECT CAST(SCOPE_IDENTITY() AS int);", args, tx, cancellationToken: ct));
            }
            else
            {
                await con.ExecuteAsync(new CommandDefinition(insertSql, args, tx, cancellationToken: ct));
                result.SrNo = values.TryGetValue("srno", out var s) && s is int id ? id : 0;
            }

            if (result.SrNo <= 0)
                throw new InvalidOperationException("Ledger was created but its Sr No could not be read; transaction rolled back.");

            var copySql = BuildCopyInsertSql("dbo.CommonLedgerMaster");
            foreach (var target in targets)
            {
                var exists = await con.ExecuteScalarAsync<int>(new CommandDefinition("""
                    SELECT COUNT(*) FROM dbo.LedgerMaster
                    WHERE CompanyName = @To AND (LedgerName = @Name OR LTRIM(LedgerName) = @Name)
                    """, new { To = target.Name, Name = ledgerName }, tx, cancellationToken: ct));

                var companyResult = new CopyLedgerCompanyResultDto { CompanyName = target.Name };
                if (exists > 0)
                {
                    companyResult.SkippedCount = 1;
                }
                else
                {
                    var copyLogId = await SaveRecordLogAsync(con, tx, user, $"Ledger Master: {ledgerName} {target.Name}", ct);
                    await con.ExecuteAsync(new CommandDefinition(copySql, new
                    {
                        To = target.Name,
                        ToId = target.SrNo,
                        RecordLogId = copyLogId,
                        SrNo = result.SrNo,
                    }, tx, cancellationToken: ct));
                    companyResult.CopiedCount = 1;
                }

                result.CopiedCount += companyResult.CopiedCount;
                result.SkippedCount += companyResult.SkippedCount;
                result.Companies.Add(companyResult);
            }

            await tx.CommitAsync(ct);
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            await RollbackQuietlyAsync(tx);
            throw new LedgerConflictException($"Ledger name already exists: '{ledgerName}' was just created by another user.", ex);
        }
        catch
        {
            await RollbackQuietlyAsync(tx);
            throw;
        }

        result.Message = $"Created ledger '{ledgerName}' in Master Company";
        if (targets.Count > 0)
        {
            var where = targets.Count == 1 ? targets[0].Name : $"{targets.Count} companies";
            result.Message += result.CopiedCount > 0
                ? $" and copied it to {(result.CopiedCount == targets.Count ? where : $"{result.CopiedCount} of {targets.Count} companies")}"
                : "";
            if (result.SkippedCount > 0)
                result.Message += $"; skipped {result.SkippedCount} where it already existed";
        }
        result.Message += ".";
        return result;
    }

    private static async Task RollbackQuietlyAsync(SqlTransaction tx)
    {
        try
        {
            await tx.RollbackAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is InvalidOperationException or SqlException)
        {
            // SQL Server already rolled back (e.g. after a timeout or a dropped connection).
        }
    }

    /// <summary>All Edit Ledger fields of one CommonLedgerMaster (companyId 0) or LedgerMaster row.</summary>
    public async Task<CopyLedgerDetailDto> GetDetailAsync(string? username, int? companyId, int srno, CancellationToken ct = default)
    {
        var rights = await ResolveRightsAsync((username ?? "").Trim(), ct);
        if (!rights.CanDisplay && !rights.CanUpdate)
            throw new UnauthorizedAccessException("No ERP right to view ledgers (LedgerMasterDisplay / LedgerMasterUpdate).");
        if (srno <= 0)
            throw new ArgumentException("Ledger Sr No is required.");

        await using var con = _db.CreateConnection();
        var target = await ResolveEditTargetAsync(con, companyId, ct);
        var columns = (await LoadLedgerColumnsAsync(con, null, ct))
            .Where(c => string.Equals(c.TableName, target.TableName, StringComparison.OrdinalIgnoreCase))
            .Select(c => c.ColumnName)
            .ToList();
        if (columns.Count == 0)
            throw new InvalidOperationException($"dbo.{target.TableName} was not found.");

        var selectList = string.Join(", ", columns.Select(QuoteName));
        var raw = await con.QueryFirstOrDefaultAsync(new CommandDefinition($"""
            SELECT TOP 1 {selectList}
            FROM dbo.{target.TableName} WITH (NOLOCK)
            WHERE srno = @Srno {(target.IsMaster ? "" : "AND CompanyName = @Company")}
            """, new { Srno = srno, Company = target.CompanyName }, cancellationToken: ct));
        if (raw is not IDictionary<string, object> found)
            throw new KeyNotFoundException($"Ledger #{srno} was not found in {target.DisplayName}.");
        var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in found)
            row[key] = value;

        string Str(string column) =>
            row.TryGetValue(column, out var v) && v is not null and not DBNull
                ? (Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? "").Trim()
                : "";
        string Clean(string value) => value is "N.A." or "N.A" or "NA" ? "" : value;

        var gstin = Clean(Str("NewGSTNo"));
        if (gstin.Length == 0) gstin = Clean(Str("GSTNo"));
        var repName = Str("RepresentiveName");

        var dto = new CopyLedgerDetailDto
        {
            Srno = srno,
            CompanyId = target.CompanyId,
            CompanyName = target.DisplayName,
            IsMasterCompany = target.IsMaster,
            LedgerName = Str("LedgerName"),
            GroupName = Str("Under"),
            Category = Str("Category"),
            MainCategory = Str("MainCategory"),
            Gstin = gstin,
            RepName = repName == BlankRepName ? "" : repName,
            TdsRate = ToDouble(row.GetValueOrDefault("tdsrate")),
            PercentageOfCalculation = ToDouble(row.GetValueOrDefault("PercentageofCalculation")),
            FromDate = ToDate(row.GetValueOrDefault("fromdate")),
            ToDate = ToDate(row.GetValueOrDefault("Todate")),
        };

        foreach (var f in TextFields)
        {
            var v = f.Column == "Address"
                ? string.Join("\n", Str(f.Column).Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0))
                : Str(f.Column);
            TextFieldProps[f.Key].SetValue(dto, v);
        }
        foreach (var (column, _, set, _) in YesNoFlags)
            set(dto, ToFlag(row.GetValueOrDefault(column)));
        foreach (var (column, _, set) in IntFlags)
            set(dto, ToFlag(row.GetValueOrDefault(column)));

        return dto;
    }

    /// <summary>
    /// ERP Ledger Master → Modify. Needs LedgerMasterUpdate; a changed Ledger Name also needs UpLedgerName.
    /// For company ledgers a rename runs dbo.sp_Update_ledgerName in the same transaction so vouchers,
    /// bills and other linked rows follow the new name.
    /// </summary>
    public async Task<UpdateLedgerResultDto> UpdateAsync(UpdateLedgerRequest request, CancellationToken ct = default)
    {
        var user = (request.Username ?? "").Trim();
        if (user.Length == 0)
            throw new UnauthorizedAccessException("Login required.");

        var rights = await ResolveRightsAsync(user, ct);
        if (!rights.CanUpdate)
            throw new UnauthorizedAccessException("No ERP right to update ledgers (LedgerMasterUpdate).");
        if (request.Srno <= 0)
            throw new ArgumentException("Ledger Sr No is required.");

        var (ledgerName, groupName, category, mainCategory, gstin, repName) = NormalizeBasics(request);

        await using var con = _db.CreateConnection();
        var target = await ResolveEditTargetAsync(con, request.CompanyId, ct);

        var allColumns = await LoadLedgerColumnsAsync(con, null, ct);
        var limits = BuildLimits(allColumns);
        CheckBasicLengths(limits, ledgerName, groupName, category, mainCategory, gstin, repName);

        var optionalValues = BuildOptionalValues(request, limits);
        if (request.IsAccClose == true)
            optionalValues["Todate"] = request.ToDate?.Date ?? DateTime.Today;
        else
            optionalValues["Todate"] = null;

        var updatable = allColumns
            .Where(c => string.Equals(c.TableName, target.TableName, StringComparison.OrdinalIgnoreCase)
                        && c.IsIdentity == 0 && c.IsComputed == 0)
            .Select(c => c.ColumnName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (updatable.Count == 0)
            throw new InvalidOperationException($"dbo.{target.TableName} was not found.");

        var companyFilter = target.IsMaster ? "" : "AND CompanyName = @Company";
        var result = new UpdateLedgerResultDto
        {
            Srno = request.Srno,
            CompanyId = target.CompanyId,
            CompanyName = target.DisplayName,
            LedgerName = ledgerName,
        };

        await using var tx = (SqlTransaction)await con.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var existing = await con.QueryFirstOrDefaultAsync<(string? LedgerName, int? RecordLogId, string? CompanyName)>(new CommandDefinition($"""
                SELECT LedgerName, RecordLogId, CompanyName
                FROM dbo.{target.TableName} WITH (UPDLOCK, HOLDLOCK)
                WHERE srno = @Srno {companyFilter}
                """, new { request.Srno, Company = target.CompanyName }, tx, cancellationToken: ct));
            if (existing.LedgerName == null)
                throw new KeyNotFoundException($"Ledger #{request.Srno} was not found in {target.DisplayName}.");

            var oldName = existing.LedgerName.Trim();
            result.OldLedgerName = oldName;
            result.Renamed = !string.Equals(oldName, ledgerName, StringComparison.Ordinal);

            if (result.Renamed)
            {
                if (!rights.CanRename)
                    throw new UnauthorizedAccessException("You do not have permission to rename ledgers (UpLedgerName).");

                var duplicate = await con.ExecuteScalarAsync<int>(new CommandDefinition($"""
                    SELECT COUNT(*) FROM dbo.{target.TableName} WITH (UPDLOCK, HOLDLOCK)
                    WHERE LTRIM(RTRIM(LedgerName)) = @Name AND srno <> @Srno {companyFilter}
                    """, new { Name = ledgerName, request.Srno, Company = target.CompanyName }, tx, cancellationToken: ct));
                if (duplicate > 0)
                    throw new ArgumentException($"Ledger '{ledgerName}' already exists in {target.DisplayName}.");
            }

            var remarks = $"Modify : Ledger Master: {ledgerName}"
                          + (target.IsMaster ? "" : $" {target.CompanyName}")
                          + (result.Renamed ? $" (renamed from {oldName})" : "");
            var hasLog = existing.RecordLogId is > 0;
            var recordLogId = await SaveRecordLogAsync(con, tx, user, remarks, ct, hasLog ? existing.RecordLogId : null);

            var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["LedgerName"] = ledgerName,
                ["Under"] = groupName,
                ["Category"] = category,
                ["MainCategory"] = mainCategory,
                ["NewGSTNo"] = gstin,
                ["GSTNo"] = gstin,
                ["RepresentiveName"] = repName,
            };
            if (!hasLog)
                values["RecordLogId"] = recordLogId;
            foreach (var (column, value) in optionalValues)
                values[column] = value;

            var args = new DynamicParameters(new { request.Srno, Company = target.CompanyName });
            var sets = new List<string>();
            foreach (var (column, value) in values)
            {
                if (!updatable.Contains(column)) continue;
                var p = $"p{sets.Count}";
                sets.Add($"{QuoteName(column)} = @{p}");
                args.Add(p, value);
            }

            var fillIfNull = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
            {
                ["companyId"] = target.CompanyId,
                ["Openingbalance"] = 0d,
                ["PendingBalance"] = 0d,
                ["LSTATUS"] = 1,
            };
            foreach (var col in allColumns.Where(c =>
                         string.Equals(c.TableName, target.TableName, StringComparison.OrdinalIgnoreCase)
                         && c.IsIdentity == 0 && c.IsComputed == 0 && IsNumeric(c.DataType)
                         && !string.Equals(c.ColumnName, "srno", StringComparison.OrdinalIgnoreCase)))
            {
                if (values.TryGetValue(col.ColumnName, out var v) && v is not null) continue;
                var p = $"p{sets.Count}";
                sets.Add($"{QuoteName(col.ColumnName)} = ISNULL({QuoteName(col.ColumnName)}, @{p})");
                args.Add(p, fillIfNull.TryGetValue(col.ColumnName, out var d) ? d : 0);
            }

            var affected = await con.ExecuteAsync(new CommandDefinition($"""
                UPDATE dbo.{target.TableName} SET {string.Join(", ", sets)}
                WHERE srno = @Srno {companyFilter}
                """, args, tx, cancellationToken: ct));
            if (affected != 1)
                throw new InvalidOperationException($"Expected to update 1 ledger row but updated {affected}; nothing was saved.");

            if (result.Renamed && !target.IsMaster)
                await CascadeLedgerRenameAsync(con, tx, existing.LedgerName, ledgerName,
                    existing.CompanyName ?? target.CompanyName, user, ct);

            await tx.CommitAsync(ct);
        }
        catch
        {
            try
            {
                await tx.RollbackAsync(CancellationToken.None);
            }
            catch (InvalidOperationException)
            {
                // sp_Update_ledgerName rolls back the whole transaction itself when it fails.
            }
            throw;
        }

        result.Message = result.Renamed
            ? $"Renamed '{result.OldLedgerName}' to '{ledgerName}' and saved changes in {target.DisplayName}."
            : $"Saved changes to '{ledgerName}' in {target.DisplayName}.";
        return result;
    }

    /// <summary>
    /// dbo.sp_Update_ledgerName (@OLDNAME varchar(2000), @NEWNAME varchar(2000), @CompanyName varchar(500),
    /// @UserName varchar(50), @return int OUTPUT, @returnmsg text OUTPUT); @return = 1 on success.
    /// </summary>
    private static async Task CascadeLedgerRenameAsync(
        SqlConnection con, SqlTransaction tx, string oldName, string newName, string companyName, string user, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("dbo.sp_Update_ledgerName", con, tx)
        {
            CommandType = CommandType.StoredProcedure,
            CommandTimeout = 300,
        };
        cmd.Parameters.Add("@OLDNAME", SqlDbType.VarChar, 2000).Value = oldName;
        cmd.Parameters.Add("@NEWNAME", SqlDbType.VarChar, 2000).Value = newName;
        cmd.Parameters.Add("@CompanyName", SqlDbType.VarChar, 500).Value = companyName;
        cmd.Parameters.Add("@UserName", SqlDbType.VarChar, 50).Value = user.Length > 50 ? user[..50] : user;
        var code = cmd.Parameters.Add("@return", SqlDbType.Int);
        code.Direction = ParameterDirection.Output;
        var message = cmd.Parameters.Add("@returnmsg", SqlDbType.VarChar, -1);
        message.Direction = ParameterDirection.Output;

        await cmd.ExecuteNonQueryAsync(ct);

        if (code.Value is not int rc || rc != 1)
            throw new InvalidOperationException(
                $"ERP rename of linked transactions failed: {(message.Value is string m && m.Length > 0 ? m : "unknown error")}");
    }

    private sealed record EditTarget(string TableName, bool IsMaster, int CompanyId, string CompanyName, string DisplayName);

    private static async Task<EditTarget> ResolveEditTargetAsync(SqlConnection con, int? companyId, CancellationToken ct)
    {
        if (companyId is null or <= 0)
            return new EditTarget("CommonLedgerMaster", true, 0, "", CopyLedgerConstants.MasterCompany);

        var name = await con.ExecuteScalarAsync<string?>(new CommandDefinition("""
            SELECT TOP 1 LTRIM(RTRIM(Name)) FROM dbo.FactoryInfo WITH (NOLOCK) WHERE SrNo = @Id
            """, new { Id = companyId.Value }, cancellationToken: ct));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException($"Unknown company id {companyId}.");
        return new EditTarget("LedgerMaster", false, companyId.Value, name, name);
    }

    private static (string LedgerName, string GroupName, string Category, string MainCategory, string Gstin, string RepName)
        NormalizeBasics(CreateLedgerRequest request)
    {
        var ledgerName = CollapseSpaces(request.LedgerName);
        var groupName = CollapseSpaces(request.GroupName);
        var category = CollapseSpaces(request.Category);
        var mainCategory = CollapseSpaces(request.MainCategory);
        var repName = CollapseSpaces(request.RepName);
        if (repName.Length == 0) repName = BlankRepName;
        var gstin = NormalizeGstin(request.Gstin);

        if (ledgerName.Length == 0) throw new ArgumentException("Ledger Name is required.");
        if (groupName.Length == 0) throw new ArgumentException("Group Name is required.");
        if (category.Length == 0) throw new ArgumentException("Category is required.");
        if (mainCategory.Length == 0) throw new ArgumentException("Main Category is required.");
        return (ledgerName, groupName, category, mainCategory, gstin, repName);
    }

    private static void CheckBasicLengths(
        CopyLedgerFieldLimitsDto limits, string ledgerName, string groupName, string category, string mainCategory,
        string gstin, string repName)
    {
        CheckLength("Ledger Name", ledgerName, limits.LedgerName);
        CheckLength("Group Name", groupName, limits.GroupName);
        CheckLength("Category", category, limits.Category);
        CheckLength("Main Category", mainCategory, limits.MainCategory);
        CheckLength("GSTIN", gstin, limits.Gstin);
        CheckLength("Rep. Name", repName, limits.RepName);
    }

    /// <summary>ERP flags: 'yes'/'no' (possibly char-padded), 1/0, or bit.</summary>
    private static bool ToFlag(object? value) => value switch
    {
        null or DBNull => false,
        bool b => b,
        string s => s.Trim().ToLowerInvariant() is "yes" or "y" or "1" or "true",
        _ => Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture) != 0,
    };

    private static double? ToDouble(object? value) => value switch
    {
        null or DBNull => null,
        string s => double.TryParse(s.Trim(), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null,
        _ => Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture),
    };

    private static DateTime? ToDate(object? value) => value switch
    {
        DateTime d => d.Date,
        DateTimeOffset o => o.Date,
        string s when DateTime.TryParse(s, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var d) => d.Date,
        _ => null,
    };

    /// <summary>
    /// Optional CommonLedgerMaster columns in ERP form: blank text → '' (as ERP saves it), yes/no flags →
    /// 'yes'/'no', int flags → 1/0, rates → 0 when blank, fromdate → current financial-year start when blank.
    /// </summary>
    private static Dictionary<string, object?> BuildOptionalValues(CreateLedgerRequest request, CopyLedgerFieldLimitsDto limits)
    {
        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

        foreach (var f in TextFields)
        {
            var raw = f.Get(request) ?? "";
            var v = f.Column == "Address"
                ? string.Join("\n", raw.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0))
                : CollapseSpaces(raw);
            if (f.Upper) v = v.ToUpperInvariant();
            if (limits.Fields.TryGetValue(f.Key, out var max))
                CheckLength(f.Label, v, max);
            values[f.Column] = v;
        }

        var type = (string)values["Type"]!;
        if (type.Length > 0 && type is not ("CR" or "DR"))
            throw new ArgumentException("Type must be Dr or Cr (or left blank).");

        foreach (var key in new[] { "email", "EMAILCC" })
        {
            var emails = ((string)values[key]!).Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (emails.Any(e => !System.Text.RegularExpressions.Regex.IsMatch(e, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")))
                throw new ArgumentException($"{(key == "email" ? "Email" : "Email CC")} has an invalid address (separate several with commas).");
        }

        foreach (var (column, get, _, fallback) in YesNoFlags)
            values[column] = (get(request) ?? fallback) ? "yes" : "no";
        foreach (var (column, get, _) in IntFlags)
            values[column] = get(request) == true ? 1 : 0;

        values["tdsrate"] = CheckPercent("TDS Rate", request.TdsRate);
        values["PercentageofCalculation"] = CheckPercent("Percentage of Calculation", request.PercentageOfCalculation);

        var today = DateTime.Today;
        var from = request.FromDate?.Date ?? new DateTime(today.Month >= 4 ? today.Year : today.Year - 1, 4, 1);
        var to = request.ToDate?.Date;
        if (to.HasValue && to.Value < from)
            throw new ArgumentException("To Date cannot be before From Date.");
        values["fromdate"] = from;
        values["Todate"] = to;

        return values;
    }

    private static double CheckPercent(string label, double? value)
    {
        var v = value ?? 0d;
        if (double.IsNaN(v) || v < 0 || v > 100)
            throw new ArgumentException($"{label} must be between 0 and 100.");
        return v;
    }

    private static async Task<List<(string Name, int SrNo)>> ResolveCreateTargetsAsync(
        SqlConnection con, CreateLedgerRequest request, CancellationToken ct)
    {
        var requested = (request.CopyToCompanies ?? new List<string>())
            .Select(c => (c ?? "").Trim())
            .Where(c => c.Length > 0 && !IsMaster(c))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (!request.CopyToAll && requested.Count == 0)
            return new List<(string, int)>();

        var allCompanies = (await con.QueryAsync<(string Name, int SrNo)>(new CommandDefinition("""
            SELECT LTRIM(RTRIM(fi.Name)) AS Name, fi.SrNo
            FROM dbo.FactoryInfo fi WITH (NOLOCK)
            WHERE ISNULL(LTRIM(RTRIM(fi.Name)), '') <> ''
            """, cancellationToken: ct))).ToList();

        if (request.CopyToAll)
            return allCompanies.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();

        var targets = new List<(string Name, int SrNo)>();
        foreach (var name in requested)
        {
            var match = allCompanies.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
            if (match.Name == null)
                throw new ArgumentException($"Unknown company '{name}'.");
            targets.Add(match);
        }
        return targets;
    }

    private static string BuildCopyInsertSql(string sourceTable)
    {
        var colList = string.Join(", ", CopyColumns);
        var selectList = string.Join(", ", CopyColumns.Select(c => c switch
        {
            "LedgerName" => "LTRIM(RTRIM(s.LedgerName))",
            "IsHold" or "IsGovComp" or "IsTcsApp" or "IsPNLAc" or "tdsrate" or "PercentageofCalculation" => $"ISNULL(s.{c}, 0)",
            _ => $"s.{c}",
        }));
        return $"""
            INSERT INTO dbo.LedgerMaster (CompanyName, companyId, Openingbalance, PendingBalance, RecordLogId, {colList})
            SELECT @To, @ToId, 0, 0, @RecordLogId, {selectList}
            FROM {sourceTable} s
            WHERE s.srno = @SrNo
            """;
    }

    /// <summary>
    /// dbo.sp_SaveRecordLog: null RecordLogId inserts a new RecordLog row; an existing id updates
    /// ModifiedOn/ModifiedBy. Both add a RecordLogHistory line with <paramref name="remarks"/>.
    /// </summary>
    private static async Task<int> SaveRecordLogAsync(
        SqlConnection con, SqlTransaction tx, string user, string remarks, CancellationToken ct, int? existingId = null)
    {
        var id = await con.ExecuteScalarAsync<object?>(new CommandDefinition(
            "dbo.sp_SaveRecordLog",
            new { RecordLogId = existingId, UserName = user, Flag = "RG", Remarks = remarks },
            tx,
            commandType: CommandType.StoredProcedure,
            cancellationToken: ct));
        var recordLogId = id == null || id is DBNull ? 0 : Convert.ToInt32(id);
        if (recordLogId <= 0)
            throw new InvalidOperationException("Could not create the RecordLog entry; nothing was saved.");
        return recordLogId;
    }

    private sealed class LedgerColumn
    {
        public string TableName { get; set; } = "";
        public string ColumnName { get; set; } = "";
        public string DataType { get; set; } = "";
        public int? MaxLength { get; set; }
        public int IsNullable { get; set; }
        public int HasDefault { get; set; }
        public int IsIdentity { get; set; }
        public int IsComputed { get; set; }
    }

    private static async Task<List<LedgerColumn>> LoadLedgerColumnsAsync(SqlConnection con, SqlTransaction? tx, CancellationToken ct) =>
        (await con.QueryAsync<LedgerColumn>(new CommandDefinition("""
            SELECT c.TABLE_NAME AS TableName, c.COLUMN_NAME AS ColumnName, c.DATA_TYPE AS DataType,
                   c.CHARACTER_MAXIMUM_LENGTH AS MaxLength,
                   CASE c.IS_NULLABLE WHEN 'YES' THEN 1 ELSE 0 END AS IsNullable,
                   CASE WHEN c.COLUMN_DEFAULT IS NULL THEN 0 ELSE 1 END AS HasDefault,
                   ISNULL(COLUMNPROPERTY(OBJECT_ID('dbo.' + c.TABLE_NAME), c.COLUMN_NAME, 'IsIdentity'), 0) AS IsIdentity,
                   ISNULL(COLUMNPROPERTY(OBJECT_ID('dbo.' + c.TABLE_NAME), c.COLUMN_NAME, 'IsComputed'), 0) AS IsComputed
            FROM INFORMATION_SCHEMA.COLUMNS c
            WHERE c.TABLE_SCHEMA = 'dbo' AND c.TABLE_NAME IN ('CommonLedgerMaster', 'LedgerMaster')
            ORDER BY c.TABLE_NAME, c.ORDINAL_POSITION
            """, transaction: tx, cancellationToken: ct))).ToList();

    /// <summary>Smallest varchar length across CommonLedgerMaster and LedgerMaster, so a new ledger also fits when copied.</summary>
    private static CopyLedgerFieldLimitsDto BuildLimits(IReadOnlyCollection<LedgerColumn> columns)
    {
        int Limit(string column, int fallback)
        {
            var lengths = columns
                .Where(c => string.Equals(c.ColumnName, column, StringComparison.OrdinalIgnoreCase) && c.MaxLength > 0)
                .Select(c => c.MaxLength!.Value)
                .ToList();
            return lengths.Count > 0 ? lengths.Min() : fallback;
        }

        return new CopyLedgerFieldLimitsDto
        {
            LedgerName = Math.Min(Limit("LedgerName", LedgerNameMax), LedgerNameMax),
            GroupName = Math.Min(Limit("Under", GroupNameMax), GroupNameMax),
            Category = Limit("Category", 50),
            MainCategory = Limit("MainCategory", 20),
            Gstin = Math.Min(Limit("NewGSTNo", 20), Limit("GSTNo", 20)),
            RepName = Limit("RepresentiveName", 100),
            Fields = TextFields.ToDictionary(f => f.Key, f => Limit(f.Column, 50)),
        };
    }

    private static bool IsNumeric(string dataType) => dataType.ToLowerInvariant() is
        "int" or "bigint" or "smallint" or "tinyint" or "bit" or "float" or "real"
        or "decimal" or "numeric" or "money" or "smallmoney";

    private static string? RequiredDefault(string dataType) => dataType.ToLowerInvariant() switch
    {
        "char" or "varchar" or "nchar" or "nvarchar" or "text" or "ntext" => "''",
        "int" or "bigint" or "smallint" or "tinyint" or "bit" or "float" or "real"
            or "decimal" or "numeric" or "money" or "smallmoney" => "0",
        "date" or "datetime" or "datetime2" or "smalldatetime" => "GETDATE()",
        "uniqueidentifier" => "NEWID()",
        _ => null,
    };

    private static string NormalizeGstin(string? value)
    {
        var g = (value ?? "").Trim().ToUpperInvariant().Replace(" ", "");
        if (g.Length == 0 || g is "NA" or "N.A." or "N.A")
            return BlankGstin;
        if (!System.Text.RegularExpressions.Regex.IsMatch(g, "^[0-9]{2}[A-Z0-9]{13}$"))
            throw new ArgumentException("GSTIN must be 15 characters (e.g. 27ABCDE1234F1Z5) or left blank.");
        return g;
    }

    private static void CheckLength(string label, string value, int max)
    {
        if (max > 0 && value.Length > max)
            throw new ArgumentException($"{label} can be at most {max} characters.");
    }

    private static string CollapseSpaces(string? value) =>
        System.Text.RegularExpressions.Regex.Replace((value ?? "").Trim(), @"\s+", " ");

    private static string QuoteName(string name) => "[" + name.Replace("]", "]]") + "]";

    /// <summary>
    /// LoginRights is primary; erp_security adds rights: is_display on LedgerMasterDisplay, is_create on
    /// LedgerMasterCreat, is_update on LedgerMasterUpdate (406) and UpLedgerName (410).
    /// </summary>
    private async Task<LedgerRights> ResolveRightsAsync(string username, CancellationToken ct)
    {
        if (username.Length == 0) return new LedgerRights(false, false, false, false);

        var display = false;
        var create = false;
        var update = false;
        var rename = false;
        try
        {
            await using var con = _db.CreateLoginEntryConnection();
            var row = await con.QueryFirstOrDefaultAsync<(string? Creat, string? Display, string? Update, string? Rename)>(new CommandDefinition("""
                SELECT TOP 1 LedgerMasterCreat, LedgerMasterDisplay, LedgerMasterUpdate, UpLedgerName
                FROM dbo.LoginRights WITH (NOLOCK)
                WHERE LOWER(LTRIM(RTRIM(Name))) = LOWER(@u)
                """, new { u = username }, cancellationToken: ct));
            create = IsYes(row.Creat);
            display = IsYes(row.Display);
            update = IsYes(row.Update);
            rename = IsYes(row.Rename);
        }
        catch
        {
            // LoginRights may be briefly unavailable; erp_security fallback still applies.
        }

        try
        {
            await using var con = _db.CreateLoginEntryConnection();
            var rows = await con.QueryAsync<(string Name, bool Display, bool Create, bool Update)>(new CommandDefinition("""
                SELECT ean.access_name,
                       CONVERT(bit, MAX(CONVERT(int, esa.is_display))),
                       CONVERT(bit, MAX(CONVERT(int, esa.is_create))),
                       CONVERT(bit, MAX(CONVERT(int, esa.is_update)))
                FROM dbo.erp_security_access esa WITH (NOLOCK)
                INNER JOIN dbo.erp_access_name_list ean WITH (NOLOCK) ON esa.access_id = ean.access_id
                INNER JOIN dbo.erp_security_allocation esal WITH (NOLOCK) ON esa.security_id = esal.security_id
                INNER JOIN dbo.[users] u WITH (NOLOCK) ON esal.[user_id] = u.[user_id]
                WHERE LOWER(LTRIM(RTRIM(u.[user_name]))) = LOWER(@u)
                  AND ean.access_name IN ('LedgerMasterCreat', 'LedgerMasterDisplay', 'LedgerMasterUpdate', 'UpLedgerName')
                GROUP BY ean.access_name
                """, new { u = username }, cancellationToken: ct));
            foreach (var r in rows)
            {
                switch (r.Name.Trim().ToLowerInvariant())
                {
                    case "ledgermastercreat": create |= r.Create; break;
                    case "ledgermasterdisplay": display |= r.Display; break;
                    case "ledgermasterupdate": update |= r.Update; break;
                    case "upledgername": rename |= r.Update; break;
                }
            }
        }
        catch
        {
            // Tables may not exist on older DBs; LoginRights remains primary.
        }

        return new LedgerRights(display || create, create, update, rename);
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

/// <summary>The ledger name is already taken (HTTP 409).</summary>
public sealed class LedgerConflictException : Exception
{
    public LedgerConflictException(string message, Exception? inner = null) : base(message, inner) { }
}
