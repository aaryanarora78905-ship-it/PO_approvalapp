using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Hosting;
using POApprovalAPI.Models;

namespace POApprovalAPI.Services;

/// <summary>
/// Stock book report (MRNGodown fixes): SP_STOCKANALYSIS_RPT_ALL_BOOK and SP_STOCKANALYSIS_BOOK_DTL.
/// </summary>
public class StockAnalysisService
{
    private const int ReportTimeoutSeconds = 300;
    private const int DetailTimeoutSeconds = 180;
    private static readonly TimeSpan CompanyCacheTtl = TimeSpan.FromMinutes(30);

    private readonly DatabaseService _database;
    private readonly IMemoryCache _cache;
    private readonly IHostEnvironment _env;

    public StockAnalysisService(DatabaseService database, IMemoryCache cache, IHostEnvironment env)
    {
        _database = database;
        _cache = cache;
        _env = env;
    }

    /// <summary>Applies MRNGodown_Fixes stock-book SQL to MaterialProcessing (Development only).</summary>
    public async Task<IReadOnlyList<string>> DeployBookFixesAsync(CancellationToken ct = default)
    {
        if (!_env.IsDevelopment())
            throw new InvalidOperationException("Deploy is only allowed in Development.");

        var baseDir = Path.GetFullPath(Path.Combine(_env.ContentRootPath, "..", "MRNGodown_Fixes"));
        var files = new[]
        {
            Path.Combine(baseDir, "SP_STOCKANALYSIS_RPT_ALL.fixed.sql"),
            Path.Combine(baseDir, "SP_STOCKANALYSIS_BOOK_DTL.sql"),
        };
        var log = new List<string>();
        await using var connection = _database.CreateConnection();
        foreach (var path in files)
        {
            if (!File.Exists(path))
                throw new FileNotFoundException("SQL fix file missing.", path);
            var sql = await File.ReadAllTextAsync(path, ct);
            var batches = Regex.Split(sql, @"^\s*GO\s*$\s*", RegexOptions.Multiline | RegexOptions.IgnoreCase)
                .Select(b => b.Trim())
                .Where(b => b.Length > 0);
            foreach (var batch in batches)
            {
                await using var cmd = connection.CreateCommand();
                cmd.CommandTimeout = ReportTimeoutSeconds;
                cmd.CommandText = batch;
                await cmd.ExecuteNonQueryAsync(ct);
            }
            log.Add($"Applied {Path.GetFileName(path)}");
        }
        return log;
    }

    public async Task<IReadOnlyList<string>> GetCompaniesAsync(CancellationToken ct = default)
    {
        return await _cache.GetOrCreateAsync("stock-analysis-companies", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CompanyCacheTtl;
            await using var connection = _database.CreateConnection();
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = @"
SELECT Name FROM FactoryInfo WITH (NOLOCK)
WHERE ISNULL(Name, '') <> ''
ORDER BY Name";
            var names = new List<string>();
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                names.Add(reader.GetString(0).Trim());
            return (IReadOnlyList<string>)names;
        }) ?? Array.Empty<string>();
    }

    public async Task<StockAnalysisReportResponse> QueryReportAsync(StockAnalysisQueryRequest request, CancellationToken ct = default)
    {
        var companies = (request.CompanyNames ?? new List<string>())
            .Select(c => (c ?? "").Trim())
            .Where(c => c.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (companies.Count == 0)
            throw new ArgumentException("Select at least one company.");
        if (request.DateTo.Date < request.DateFrom.Date)
            throw new ArgumentException("Date to is before date from.");
        var rpt = request.ReportType;
        if (rpt is < 0 or > 2)
            throw new ArgumentException("Report type must be 0, 1, or 2.");

        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "dbo.SP_STOCKANALYSIS_RPT_ALL_BOOK";
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandTimeout = ReportTimeoutSeconds;

        var tvp = BuildStringArrayTvp(companies);
        var pCo = cmd.Parameters.Add("@companyname", SqlDbType.Structured);
        pCo.Value = tvp;
        pCo.TypeName = "dbo.StringArray";
        cmd.Parameters.Add("@DATEFROM", SqlDbType.Date).Value = request.DateFrom.Date;
        cmd.Parameters.Add("@DATEto", SqlDbType.Date).Value = request.DateTo.Date;
        cmd.Parameters.Add("@RptType", SqlDbType.Int).Value = rpt;
        cmd.Parameters.Add("@intOp", SqlDbType.Int).Value = 0;
        cmd.Parameters.Add("@SkipReady", SqlDbType.Bit).Value = true;

        var response = new StockAnalysisReportResponse();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return response;

        var colCount = reader.FieldCount;
        for (var i = 0; i < colCount; i++)
            response.Columns.Add(reader.GetName(i));

        do
        {
            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < colCount; i++)
            {
                var name = response.Columns[i];
                if (reader.IsDBNull(i))
                    row[name] = "";
                else if (reader.GetValue(i) is DateTime dt)
                    row[name] = dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                else
                    row[name] = Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture) ?? "";
            }
            response.Rows.Add(row);
        } while (await reader.ReadAsync(ct));

        if (!LoomWip.Enabled)
        {
            response.Rows.RemoveAll(row =>
                LoomWip.IsLoomWipRow(RowText(row, "ItemName"), RowText(row, "ItemCode"))
                || LoomWip.IsLoomWipRow(RowText(row, "itemname"), RowText(row, "itemcode")));
        }

        response.RowCount = response.Rows.Count;
        return response;
    }

    /// <summary>
    /// Raw WareHouse.StkInHand vs roll-card kg. Does not apply the 7 Dec Despatch display override.
    /// </summary>
    public async Task<object> CompareGodownToRollCardsAsync(string companyName, string itemCode, CancellationToken ct = default)
    {
        var company = (companyName ?? "").Trim();
        var item = (itemCode ?? "").Trim();
        if (company.Length == 0 || item.Length == 0)
            throw new ArgumentException("Company and item code are required.");

        var detail = await QueryDetailAsync(
            new StockAnalysisDetailRequest { CompanyName = company, ItemCode = item, AsOf = DateTime.Today },
            ct);

        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandTimeout = DetailTimeoutSeconds;
        cmd.CommandText = @"
SELECT RTRIM(WareHouseName) AS Place, CAST(SUM(ISNULL(StkInHand, 0)) AS decimal(18,3)) AS Kg
FROM WareHouse WITH (NOLOCK)
WHERE CompanyName = @co AND ItemCode = @it
  AND UPPER(RTRIM(WareHouseName)) NOT IN ('STORE', 'STORE DEPARTMENT')
GROUP BY RTRIM(WareHouseName)
HAVING ABS(SUM(ISNULL(StkInHand, 0))) > 0.001";
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@it", SqlDbType.VarChar, 50).Value = item;

        var book = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
                book[reader.GetString(0).Trim()] = reader.GetDecimal(1);
        }

        var cards = detail.Rolls
            .GroupBy(r => r.Place, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Kg), StringComparer.OrdinalIgnoreCase);

        var places = book.Keys.Union(cards.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(p => p).ToList();
        var rows = places.Select(p =>
        {
            book.TryGetValue(p, out var b);
            cards.TryGetValue(p, out var c);
            return new
            {
                place = p,
                warehouseKg = b,
                rollCardKg = c,
                differenceKg = Math.Round(b - c, 3),
                match = Math.Abs(b - c) <= 0.05m,
            };
        }).ToList();

        return new
        {
            company,
            itemCode = item,
            asOf = DateTime.Today.ToString("yyyy-MM-dd"),
            note = "warehouseKg is WareHouse.StkInHand now. rollCardKg is the transfer-screen list (Despatch until invoice). The 7 Dec display override is not applied here.",
            despatchMatches = rows.FirstOrDefault(r => r.place.Equals("Despatch Godown", StringComparison.OrdinalIgnoreCase))?.match ?? false,
            rows,
        };
    }

    /// <summary>Warehouse book (fn_StockBookLines) vs roll cards on two dates. Ignores the Despatch display override.</summary>
    public async Task<object> CompareGapAcrossDatesAsync(
        string companyName, string itemCode, DateTime earlier, DateTime later, CancellationToken ct = default)
    {
        var company = (companyName ?? "").Trim();
        var item = (itemCode ?? "").Trim();
        if (company.Length == 0 || item.Length == 0)
            throw new ArgumentException("Company and item code are required.");

        async Task<object> One(DateTime asOf)
        {
            var detail = await QueryDetailAsync(
                new StockAnalysisDetailRequest { CompanyName = company, ItemCode = item, AsOf = asOf.Date }, ct);
            var book = await ReadStockBookLinesAsync(company, item, asOf.Date, ct);
            var cards = detail.Rolls
                .GroupBy(r => r.Place, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Kg), StringComparer.OrdinalIgnoreCase);
            decimal Book(string place) => book.TryGetValue(place, out var v) ? v : 0;
            decimal Card(string place) => cards.TryGetValue(place, out var v) ? v : 0;
            var places = new[] { "Despatch Godown", "Roll Material Godown", "Loom Godown", "Wastage Godown" };
            return new
            {
                asOf = asOf.ToString("yyyy-MM-dd"),
                places = places.Select(p => new
                {
                    place = p,
                    warehouseKg = Book(p),
                    rollCardKg = Card(p),
                    differenceKg = Math.Round(Book(p) - Card(p), 3),
                }),
            };
        }

        var a = await One(earlier);
        var b = await One(later);
        return new { company, itemCode = item, earlier = a, later = b };
    }

    private async Task<Dictionary<string, decimal>> ReadStockBookLinesAsync(
        string company, string item, DateTime asOf, CancellationToken ct)
    {
        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandTimeout = DetailTimeoutSeconds;
        cmd.CommandText = "SELECT Place, Kg FROM dbo.fn_StockBookLines(@co, @it, @asOf)";
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@it", SqlDbType.VarChar, 50).Value = item;
        cmd.Parameters.Add("@asOf", SqlDbType.Date).Value = asOf.Date;
        var book = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            book[reader.GetString(0).Trim()] = reader.GetDecimal(1);
        return book;
    }

    public async Task<object> ExplainDespatchGapAsync(string companyName, string itemCode, CancellationToken ct = default)
    {
        var company = (companyName ?? "").Trim();
        var item = (itemCode ?? "").Trim();
        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandTimeout = DetailTimeoutSeconds;
        cmd.CommandText = @"
DECLARE @wh decimal(18,3) = (
    SELECT CAST(SUM(ISNULL(StkInHand, 0)) AS decimal(18,3))
    FROM WareHouse WITH (NOLOCK)
    WHERE CompanyName = @co AND ItemCode = @it AND RTRIM(WareHouseName) = 'Despatch Godown'
);

;WITH latest AS (
    SELECT a.vItemCode, CAST(a.fPendingQty AS decimal(18,3)) AS Kg, CAST(a.dSysdate AS date) AS MoveDate
    FROM Prod_RMD_InOut a WITH (NOLOCK)
    INNER JOIN (
        SELECT vItemCode, MAX(iSrNo) AS iSrNo
        FROM Prod_RMD_InOut WITH (NOLOCK)
        WHERE vStatus = 'Approved' AND vCompanyName = @co AND FGITEMCODE = @it
        GROUP BY vItemCode
    ) m ON m.iSrNo = a.iSrNo
    WHERE a.vToGodown = 'Despatch Godown'
      AND a.fPendingQty > 0.001
      AND a.dSysdate >= '2026-12-01'
      AND a.vType IN ('Loom', 'NeedleLoom')
      AND NOT EXISTS (
            SELECT 1
            FROM MISRollforDespatch r WITH (NOLOCK)
            INNER JOIN Despatch.dbo.MappPackingList mp WITH (NOLOCK)
                ON mp.CompanyName = r.Companyname COLLATE DATABASE_DEFAULT
               AND mp.PackingListNo = r.PACKINGLISTNO COLLATE DATABASE_DEFAULT
            WHERE r.Companyname = a.vCompanyName AND r.RollNO = a.vItemCode
      )
)
SELECT
    CASE WHEN MoveDate < '2026-12-07' THEN 'Transferred before 7 Dec (card only, warehouse plus not in the new rule yet)'
         ELSE 'Transferred on or after 7 Dec (new rule should have plused Despatch warehouse)' END AS Bucket,
    COUNT(*) AS Rolls,
    CAST(SUM(Kg) AS decimal(18,3)) AS Kg
FROM latest
GROUP BY CASE WHEN MoveDate < '2026-12-07' THEN 'Transferred before 7 Dec (card only, warehouse plus not in the new rule yet)'
              ELSE 'Transferred on or after 7 Dec (new rule should have plused Despatch warehouse)' END;

SELECT @wh AS DespatchWarehouseKg;
";
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@it", SqlDbType.VarChar, 50).Value = item;
        var buckets = new List<object>();
        decimal wh = 0;
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            buckets.Add(new { bucket = reader.GetString(0), rolls = reader.GetInt32(1), kg = reader.GetDecimal(2) });
        if (await reader.NextResultAsync(ct) && await reader.ReadAsync(ct) && !reader.IsDBNull(0))
            wh = reader.GetDecimal(0);
        return new { company, itemCode = item, despatchWarehouseKg = wh, buckets };
    }

    public async Task<StockAnalysisDetailResponse> QueryDetailAsync(StockAnalysisDetailRequest request, CancellationToken ct = default)
    {
        var company = (request.CompanyName ?? "").Trim();
        var item = (request.ItemCode ?? "").Trim();
        if (company.Length == 0)
            throw new ArgumentException("Company is required.");
        if (item.Length == 0)
            throw new ArgumentException("Item code is required.");

        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "dbo.SP_STOCKANALYSIS_BOOK_DTL";
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandTimeout = DetailTimeoutSeconds;
        cmd.Parameters.Add("@CompanyName", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@ItemCode", SqlDbType.VarChar, 50).Value = item;
        cmd.Parameters.Add("@AsOf", SqlDbType.Date).Value = request.AsOf.Date;

        var result = new StockAnalysisDetailResponse();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            if (reader.IsDBNull(0) || reader.IsDBNull(1))
                continue;
            var place = reader.GetString(0).Trim();
            var kg = reader.GetDecimal(1);
            var note = reader.FieldCount > 2 && !reader.IsDBNull(2) ? reader.GetString(2).Trim() : null;
            if (place.Equals("Total", StringComparison.OrdinalIgnoreCase))
            {
                result.TotalKg = kg;
                continue;
            }
            result.Godowns.Add(new StockAnalysisGodownLine { Place = place, Kg = kg, Note = string.IsNullOrEmpty(note) ? null : note });
        }

        if (await reader.NextResultAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                result.Rolls.Add(new StockAnalysisRollLine
                {
                    Place = reader.IsDBNull(0) ? "" : reader.GetString(0).Trim(),
                    RollNo = reader.IsDBNull(1) ? "" : reader.GetString(1).Trim(),
                    Kg = reader.IsDBNull(2) ? 0 : reader.GetDecimal(2),
                });
            }
        }

        await ApplyJwSectionsAsync(result, company, item, request.AsOf.Date, ct);
        return result;
    }

    public async Task<StockAnalysisCellResponse> QueryCellAsync(StockAnalysisCellRequest request, CancellationToken ct = default)
    {
        var company = (request.CompanyName ?? "").Trim();
        var column = (request.Column ?? "").Trim();
        var item = (request.ItemCode ?? "").Trim();
        if (company.Length == 0)
            throw new ArgumentException("Company is required.");
        if (column.Length == 0)
            throw new ArgumentException("Column is required.");
        if (request.DateTo.Date < request.DateFrom.Date)
            throw new ArgumentException("Date to is before date from.");

        var day = ParseRowDate(request.RowDate);
        var from = day ?? request.DateFrom.Date;
        var to = day ?? request.DateTo.Date;
        var response = new StockAnalysisCellResponse { Title = column };

        if (IsOpeningColumn(column) || IsClosingColumn(column))
        {
            var asOf = IsOpeningColumn(column) ? from.AddDays(-1) : to;
            response.AsOf = asOf.ToString("yyyy-MM-dd");
            if (item.Length == 0)
            {
                var report = await QueryReportAsync(new StockAnalysisQueryRequest
                {
                    CompanyNames = new List<string> { company },
                    DateFrom = from,
                    DateTo = to,
                    ReportType = 1,
                }, ct);
                foreach (var row in report.Rows)
                {
                    var code = RowText(row, "ItemCode");
                    if (code.Length == 0 || RowText(row, "CompanyName").Contains("Total", StringComparison.OrdinalIgnoreCase))
                        continue;
                    var kg = RowKg(row, column);
                    if (Math.Abs(kg) < 0.0005m)
                        continue;
                    response.Lines.Add(new StockAnalysisCellLine
                    {
                        ItemCode = code,
                        Date = asOf.ToString("yyyy-MM-dd"),
                        Label = RowText(row, "ItemName"),
                        Kg = kg,
                    });
                }
                response.LineKg = response.Lines.Sum(l => l.Kg);
                response.CellKg = response.LineKg;
                return response;
            }

            var position = await QueryDetailAsync(new StockAnalysisDetailRequest
            {
                CompanyName = company,
                ItemCode = item,
                AsOf = asOf,
            }, ct);
            response.Position = FilterPosition(position, column);
            response.CellKg = PositionKg(position, column);
            response.LineKg = response.CellKg;
            return response;
        }

        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "dbo.SP_STOCKANALYSIS_RPT_ALL_BOOK";
        cmd.CommandType = CommandType.StoredProcedure;
        cmd.CommandTimeout = ReportTimeoutSeconds;
        var tvp = BuildStringArrayTvp(new[] { company });
        var pCo = cmd.Parameters.Add("@companyname", SqlDbType.Structured);
        pCo.Value = tvp;
        pCo.TypeName = "dbo.StringArray";
        cmd.Parameters.Add("@DATEFROM", SqlDbType.Date).Value = from;
        cmd.Parameters.Add("@DATEto", SqlDbType.Date).Value = to;
        cmd.Parameters.Add("@RptType", SqlDbType.Int).Value = 1;
        cmd.Parameters.Add("@intOp", SqlDbType.Int).Value = 0;
        cmd.Parameters.Add("@SkipReady", SqlDbType.Bit).Value = true;
        cmd.Parameters.Add("@CellItem", SqlDbType.VarChar, 50).Value = item.Length == 0 ? DBNull.Value : item;
        cmd.Parameters.Add("@CellColumn", SqlDbType.VarChar, 40).Value = column;
        response.AsOf = from == to ? from.ToString("yyyy-MM-dd") : from.ToString("yyyy-MM-dd") + " to " + to.ToString("yyyy-MM-dd");
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var kg = reader.IsDBNull(3) ? 0 : Convert.ToDecimal(reader.GetValue(3));
            response.Lines.Add(new StockAnalysisCellLine
            {
                ItemCode = reader.IsDBNull(0) ? "" : reader.GetString(0).Trim(),
                Date = reader.IsDBNull(1) ? "" : Convert.ToDateTime(reader.GetValue(1)).ToString("yyyy-MM-dd"),
                Label = reader.IsDBNull(2) ? "" : reader.GetString(2).Trim(),
                Godown = reader.FieldCount > 4 && !reader.IsDBNull(4) ? Convert.ToString(reader.GetValue(4))?.Trim() ?? "" : "",
                Kg = kg,
            });
        }
        response.LineKg = response.Lines.Sum(l => l.Kg);
        response.CellKg = response.LineKg;
        return response;
    }

    private async Task ApplyJwSectionsAsync(StockAnalysisDetailResponse result, string company, string item, DateTime asOf, CancellationToken ct)
    {
        var report = await QueryReportAsync(new StockAnalysisQueryRequest
        {
            CompanyNames = new List<string> { company },
            DateFrom = asOf,
            DateTo = asOf,
            ReportType = 1,
        }, ct);
        var row = report.Rows.FirstOrDefault(r => RowText(r, "ItemCode").Equals(item, StringComparison.OrdinalIgnoreCase));
        var jwOthers = row == null ? 0 : RowKg(row, "Cl.Factory JW (Others)");
        var atJw = row == null ? 0 : RowKg(row, "Cl.At JW (Own)");
        if (jwOthers < 0) jwOthers = 0;
        if (atJw < 0) atJw = 0;

        decimal returnQty = 0;
        decimal jobInSelfQty = 0;
        await using (var connection = _database.CreateConnection())
        {
            returnQty = await ScalarKg(connection, """
                SELECT CAST(ISNULL(SUM(f.Qty), 0) AS decimal(18,3))
                FROM Despatch.dbo.vw_SubChallanListMulti f WITH (NOLOCK)
                WHERE f.ProcessorName = @co AND f.ItemCode = @ic
                  AND CAST(f.Date AS date) <= @asof
                  AND (ISNULL(f.iscancel, 'no') = 'no' OR ISNULL(f.iscancel, '') = '')
                """, ct, company, item, asOf);
            jobInSelfQty = await ScalarKg(connection, """
                SELECT CAST(ISNULL(SUM(CASE WHEN s.unit <> 'KGS' THEN ISNULL(s.netwt, 0) ELSE ISNULL(s.AcceptedQty, 0) END), 0) AS decimal(18,3))
                FROM storeinwards s WITH (NOLOCK)
                INNER JOIN storeinwardspayment p WITH (NOLOCK)
                    ON p.CompanyName = s.companyname AND p.SrNo = s.SrNo
                WHERE s.companyname = @co AND s.ItemCode = @ic
                  AND p.Categoryseries = 'JBIN-SE'
                  AND ISNULL(p.Cancel, '') <> 'Cancelled'
                  AND CAST(s.SysDate AS date) <= @asof
                """, ct, company, item, asOf);
        }

        var returnJw = Math.Min(Math.Max(returnQty, 0), jwOthers);
        var jobInOthers = jwOthers - returnJw;
        var cardKg = result.Rolls.Sum(r => r.Kg);
        var owned = result.TotalKg - jwOthers;
        var uncardedOwned = owned - cardKg;
        var jobInSelf = uncardedOwned > 0.05m && jobInSelfQty > 0.05m
            ? Math.Min(uncardedOwned, jobInSelfQty)
            : 0;

        TakeFromGodowns(result.Godowns, returnJw + jobInOthers + jobInSelf);

        result.Sections.Clear();
        foreach (var godown in result.Godowns.Where(g => Math.Abs(g.Kg) > 0.001m || result.Rolls.Any(r => r.Place.Equals(g.Place, StringComparison.OrdinalIgnoreCase))))
        {
            godown.Note = null;
            result.Sections.Add(new StockAnalysisSection { Place = godown.Place, Kg = godown.Kg, Kind = "godown" });
        }
        if (returnJw > 0.05m)
            result.Sections.Add(new StockAnalysisSection { Place = "Return JW", Kg = returnJw, Kind = "jw" });
        if (jobInOthers > 0.05m)
            result.Sections.Add(new StockAnalysisSection { Place = "Job In Others", Kg = jobInOthers, Kind = "jw" });
        if (jobInSelf > 0.05m)
            result.Sections.Add(new StockAnalysisSection { Place = "Job In Self", Kg = jobInSelf, Kind = "jw" });
        result.AtJwKg = atJw;
        if (atJw > 0.05m)
            result.Sections.Add(new StockAnalysisSection { Place = "At JW (Own)", Kg = atJw, Kind = "atjw" });
    }

    private static void TakeFromGodowns(List<StockAnalysisGodownLine> godowns, decimal amount)
    {
        var left = amount;
        foreach (var godown in godowns.OrderByDescending(g => g.Kg))
        {
            if (left <= 0.0005m)
                break;
            if (godown.Kg <= 0)
                continue;
            var take = Math.Min(godown.Kg, left);
            godown.Kg -= take;
            left -= take;
        }
    }

    private static StockAnalysisDetailResponse FilterPosition(StockAnalysisDetailResponse position, string column)
    {
        var filtered = new StockAnalysisDetailResponse
        {
            Rolls = position.Rolls,
            TotalKg = position.TotalKg,
            AtJwKg = position.AtJwKg,
        };
        var owned = column.Contains("Owned", StringComparison.OrdinalIgnoreCase);
        var jw = column.Contains("JW (Others)", StringComparison.OrdinalIgnoreCase);
        var atJw = column.Contains("At JW", StringComparison.OrdinalIgnoreCase);
        foreach (var section in position.Sections)
        {
            if (atJw && section.Kind == "atjw")
                filtered.Sections.Add(section);
            else if (jw && section.Kind == "jw" && section.Place != "Job In Self")
                filtered.Sections.Add(section);
            else if (owned && (section.Kind == "godown" || section.Place == "Job In Self"))
                filtered.Sections.Add(section);
        }
        if (owned)
            filtered.Godowns = position.Godowns;
        if (owned)
            filtered.Rolls = position.Rolls;
        else
            filtered.Rolls = new List<StockAnalysisRollLine>();
        return filtered;
    }

    private static decimal PositionKg(StockAnalysisDetailResponse position, string column)
    {
        if (column.Contains("At JW", StringComparison.OrdinalIgnoreCase))
            return position.AtJwKg;
        if (column.Contains("JW (Others)", StringComparison.OrdinalIgnoreCase))
            return position.Sections.Where(s => s.Kind == "jw" && s.Place != "Job In Self").Sum(s => s.Kg);
        return position.Sections.Where(s => s.Kind == "godown" || s.Place == "Job In Self").Sum(s => s.Kg);
    }

    private static DateTime? ParseRowDate(string? value)
    {
        var text = (value ?? "").Trim();
        if (text.Length == 0)
            return null;
        if (DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var iso))
            return iso.Date;
        if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            return parsed.Date;
        if (DateTime.TryParse(text, CultureInfo.GetCultureInfo("en-GB"), DateTimeStyles.None, out var local))
            return local.Date;
        throw new ArgumentException("Row date is not a date.");
    }

    private static bool IsOpeningColumn(string column) =>
        column.StartsWith("Op.", StringComparison.OrdinalIgnoreCase);

    private static bool IsClosingColumn(string column) =>
        column.StartsWith("Cl.", StringComparison.OrdinalIgnoreCase);

    private static string RowText(Dictionary<string, string> row, string key) =>
        row.TryGetValue(key, out var value) ? value.Trim() : "";

    private static decimal RowKg(Dictionary<string, string> row, string key)
    {
        if (!row.TryGetValue(key, out var value))
            return 0;
        return decimal.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out var kg) ? kg : 0;
    }

    private static async Task<decimal> ScalarKg(SqlConnection connection, string sql, CancellationToken ct, string company, string item, DateTime asOf)
    {
        await using var cmd = new SqlCommand(sql, connection);
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = item;
        cmd.Parameters.Add("@asof", SqlDbType.Date).Value = asOf.Date;
        var found = await cmd.ExecuteScalarAsync(ct);
        return found == null || found == DBNull.Value ? 0 : Convert.ToDecimal(found);
    }

    private static DataTable BuildStringArrayTvp(IEnumerable<string> values)
    {
        var tvp = new DataTable();
        tvp.Columns.Add("StringValue", typeof(string));
        foreach (var v in values)
            tvp.Rows.Add(v);
        return tvp;
    }

    /// <summary>
    /// Compare SP_STOCKANALYSIS_RPT_ALL_BOOK + detail rolls with SP_KP_ROLL_MAIL (K.P. companies only).
    /// </summary>
    public async Task<StockRollBookCompareResponse> CompareRollMailAsync(
        StockRollBookCompareRequest request,
        CancellationToken ct = default)
    {
        var company = (request.CompanyName ?? "").Trim();
        var item = (request.ItemCode ?? "").Trim();
        if (company.Length == 0 || item.Length == 0)
            throw new ArgumentException("Company and item code are required.");
        if (request.DateTo.Date < request.DateFrom.Date)
            throw new ArgumentException("Date to is before date from.");

        var bookPeriod = await QueryReportAsync(
            new StockAnalysisQueryRequest
            {
                CompanyNames = new List<string> { company },
                DateFrom = request.DateFrom.Date,
                DateTo = request.DateTo.Date,
                ReportType = 1,
            },
            ct);

        var detail = await QueryDetailAsync(
            new StockAnalysisDetailRequest { CompanyName = company, ItemCode = item, AsOf = request.DateTo.Date },
            ct);

        static Dictionary<string, string> PickItemRow(StockAnalysisReportResponse report, string itemCode)
        {
            var row = report.Rows.FirstOrDefault(r =>
                r.TryGetValue("ItemCode", out var c) && c.Equals(itemCode, StringComparison.OrdinalIgnoreCase));
            return row ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        var periodRow = PickItemRow(bookPeriod, item);
        decimal.TryParse(
            periodRow.GetValueOrDefault("Cl.Factory Owned", "0"),
            System.Globalization.NumberStyles.Any,
            System.Globalization.CultureInfo.InvariantCulture,
            out var closingKg);

        var summary = new List<string>();
        var rollMailYesterday = DateTime.Today.AddDays(-1);
        Dictionary<string, string> bookYday = new(StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<StockRollBookCompareRow> rollByKind = Array.Empty<StockRollBookCompareRow>();
        IReadOnlyList<StockRollBookCompareRow> rollYdayByKind = Array.Empty<StockRollBookCompareRow>();

        var isKp = company.StartsWith("K.P.", StringComparison.OrdinalIgnoreCase);
        if (!isKp)
        {
            summary.Add("Roll mail (SP_KP_ROLL_MAIL) only covers K.P. Woven companies; roll mail section skipped.");
        }
        else
        {
            await using var connection = _database.CreateConnection();
            await using (var prep = connection.CreateCommand())
            {
                prep.CommandText = "dbo.SP_KP_ROLL_MAIL";
                prep.CommandType = CommandType.StoredProcedure;
                prep.CommandTimeout = ReportTimeoutSeconds;
                prep.Parameters.Add("@Send", SqlDbType.Bit).Value = false;
                prep.Parameters.Add("@OnlyTo", SqlDbType.NVarChar, 300).Value = DBNull.Value;
                await prep.ExecuteNonQueryAsync(ct);
            }

            rollByKind = await ReadRollMailTotalsAsync(connection, company, item, null, ct);
            rollYdayByKind = await ReadRollMailTotalsAsync(connection, company, item, rollMailYesterday, ct);

            var bookYdayReport = await QueryReportAsync(
                new StockAnalysisQueryRequest
                {
                    CompanyNames = new List<string> { company },
                    DateFrom = rollMailYesterday,
                    DateTo = rollMailYesterday,
                    ReportType = 1,
                },
                ct);
            bookYday = PickItemRow(bookYdayReport, item);
        }

        var rollStockKg = rollByKind.Where(r => r.Kind.Equals("Stock", StringComparison.OrdinalIgnoreCase))
            .Sum(r => r.Kg);
        var detailRollKg = detail.Rolls.Sum(r => r.Kg);
        if (isKp)
        {
            summary.Add($"Roll mail Stock kg (ItemCode filter): {rollStockKg:N3}; portal roll cards sum: {detailRollKg:N3}.");
            if (Math.Abs(rollStockKg - detailRollKg) > 1m)
                summary.Add(
                    "Roll stock totals differ — check all K.P. units in mail vs single company in portal, or timing vs GETDATE() stock snapshot.");
            else
                summary.Add("Roll stock totals align within 1 kg (same rules: transfer screen + Despatch until invoice).");

            var bookProd = ParseKg(bookYday.GetValueOrDefault("Total Production Own+JW", "0"));
            var bookCons = ParseKg(bookYday.GetValueOrDefault("Total Consumption Own+JW", "0"));
            var rollProd = rollYdayByKind.Where(r => r.Kind == "Production").Sum(r => r.Kg);
            var rollCons = rollYdayByKind.Where(r => r.Kind == "Consumption").Sum(r => r.Kg);
            summary.Add(
                $"Yesterday ({rollMailYesterday:yyyy-MM-dd}): BOOK Prod {bookProd:N3} / Cons {bookCons:N3} kg vs roll mail Prod {rollProd:N3} / Cons {rollCons:N3} kg.");
            if (rollProd + rollCons > 0.5m && bookProd + bookCons < 0.5m)
                summary.Add(
                    "Roll mail shows production/consumption but BOOK warehouse columns are zero: movement is on prod_rmd/roll tables, not WarehouseStoreinwards/outwards for this item code.");
        }

        var op = ParseKg(periodRow.GetValueOrDefault("Op.Factory Owned", "0"));
        var cl = ParseKg(periodRow.GetValueOrDefault("Cl.Factory Owned", "0"));
        if (Math.Abs(op - cl) < 0.001m)
        {
            var jw = ParseKg(periodRow.GetValueOrDefault("Recd from JW (Own)", "0"))
                     + ParseKg(periodRow.GetValueOrDefault("Recd For JW (Others)", "0"));
            if (jw > 0.5m)
                summary.Add(
                    $"Period Op=Cl factory owned but job-work columns show {jw:N3} kg — JW is not in Op/Cl factory owned in BOOK.");
            else
                summary.Add(
                    "Period Op=Cl: no net factory godown ledger movement (WarehouseStore*) for this item in the date range.");
        }

        summary.Add(
            $"Cl. Factory Owned ({cl:N3} kg) is WareHouse book total; it is not required to equal roll card kg ({detailRollKg:N3}).");

        var mismatchNotes = detail.Godowns
            .Where(g => !string.IsNullOrWhiteSpace(g.Note))
            .Select(g => $"{g.Place}: book {g.Kg:N3} kg — {g.Note}")
            .ToList();

        return new StockRollBookCompareResponse
        {
            CompanyName = company,
            ItemCode = item,
            RollMailYesterday = rollMailYesterday,
            BookPeriod = periodRow,
            BookOnRollMailYesterday = bookYday,
            BookClosingKg = closingKg,
            DetailRollCardsKg = detailRollKg,
            DetailRollCount = detail.Rolls.Count,
            RollMailByKind = rollByKind,
            RollMailYesterdayByKind = rollYdayByKind,
            GodownMismatchNotes = mismatchNotes,
            Summary = summary,
        };
    }

    private static decimal ParseKg(string s)
    {
        return decimal.TryParse(s, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var v)
            ? v
            : 0;
    }

    private static async Task<IReadOnlyList<StockRollBookCompareRow>> ReadRollMailTotalsAsync(
        SqlConnection connection,
        string company,
        string item,
        DateTime? onDate,
        CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandTimeout = ReportTimeoutSeconds;
        var dateFilter = onDate.HasValue
            ? " AND OnDate = @od AND Kind <> 'Stock'"
            : " AND (Kind = 'Stock' OR OnDate IS NOT NULL)";
        cmd.CommandText = $@"
SELECT Kind, COUNT(*) AS Rolls, CAST(SUM(ISNULL(Kg, 0)) AS decimal(18,3)) AS Kg
FROM dbo.KP_RollMailLine WITH (NOLOCK)
WHERE CompanyName = @co AND ItemCode = @it
{dateFilter}
GROUP BY Kind
ORDER BY Kind";
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@it", SqlDbType.VarChar, 50).Value = item;
        if (onDate.HasValue)
            cmd.Parameters.Add("@od", SqlDbType.Date).Value = onDate.Value.Date;

        var list = new List<StockRollBookCompareRow>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(new StockRollBookCompareRow
            {
                Kind = reader.GetString(0).Trim(),
                Rolls = reader.GetInt32(1),
                Kg = reader.GetDecimal(2),
            });
        }
        return list;
    }

    public async Task<StockMovementAuditResponse> AuditMovementSourcesAsync(
        StockMovementAuditRequest request,
        CancellationToken ct = default)
    {
        var company = (request.CompanyName ?? "").Trim();
        var wip = (request.FabricWipItemCode ?? "").Trim();
        if (company.Length == 0 || wip.Length == 0)
            throw new ArgumentException("Company and fabric WIP item code are required.");
        var df = request.DateFrom.Date;
        var dt = request.DateTo.Date;
        if (dt < df)
            throw new ArgumentException("Date to is before date from.");

        await using var connection = _database.CreateConnection();

        var controlRm = (request.ControlRmItemCode ?? "").Trim();
        if (controlRm.Length == 0)
            controlRm = await FindRmItemWithStoreActivityAsync(connection, company, df, dt, ct) ?? "RAW06013";

        var wipMetrics = await ReadItemAuditMetricsAsync(connection, company, wip, df, dt, ct);
        var rmMetrics = await ReadItemAuditMetricsAsync(connection, company, controlRm, df, dt, ct);
        var popStats = await ReadWipPopulationStatsAsync(connection, company, df, dt, ct);

        var findings = new List<string>();
        decimal GetMetric(IReadOnlyList<StockMovementAuditMetric> m, string label) =>
            m.FirstOrDefault(x => x.Label == label)?.Value ?? 0;

        var wipStoreIn = GetMetric(wipMetrics, "WarehouseStore in (kg)");
        var wipStoreOut = GetMetric(wipMetrics, "WarehouseStore out (kg)");
        var wipRollXfer = GetMetric(wipMetrics, "Roll transfer view (kg)");
        var wipLamCons = GetMetric(wipMetrics, "Lamination consume (kg)");
        var wipLamProd = GetMetric(wipMetrics, "Lamination produce (kg)");
        var wipWhTotal = GetMetric(wipMetrics, "WareHouse StkInHand sum (kg)");
        var wipBookClassProd = GetMetric(wipMetrics, "BOOK-classified production (kg)");
        var wipBookClassCons = GetMetric(wipMetrics, "BOOK-classified consumption (kg)");

        var rmStoreIn = GetMetric(rmMetrics, "WarehouseStore in (kg)");
        var rmStoreOut = GetMetric(rmMetrics, "WarehouseStore out (kg)");
        var rmBookClassProd = GetMetric(rmMetrics, "BOOK-classified production (kg)");
        var rmRollXfer = GetMetric(rmMetrics, "Roll transfer view (kg)");

        findings.Add(
            $"Fabric WIP {wip}: WarehouseStore in {wipStoreIn:N0} kg / out {wipStoreOut:N0} kg in period; roll transfers {wipRollXfer:N0} kg; lamination consume {wipLamCons:N0} / produce {wipLamProd:N0} kg.");
        findings.Add(
            $"Control RM {controlRm}: WarehouseStore in {rmStoreIn:N0} kg / out {rmStoreOut:N0} kg; BOOK-classified production {rmBookClassProd:N0} kg; roll transfers {rmRollXfer:N0} kg.");

        var wipWithStore = GetMetric(popStats, "WIP items with WarehouseStore row");
        var wipWithRolls = GetMetric(popStats, "WIP items with roll transfers");
        var wipWithBoth = GetMetric(popStats, "WIP items with both");
        findings.Add(
            $"K.P. WIP fabric codes (WIP%): {wipWithRolls:0} have roll transfers in period, {wipWithStore:0} have WarehouseStore rows, {wipWithBoth:0} have both.");

        string rule;
        var steps = new List<string>();

        if (wipRollXfer + wipLamCons + wipLamProd > 1000m && wipBookClassProd + wipBookClassCons < 1m)
        {
            rule =
                "Keep BOOK closing on WareHouse (item godown book). For Deptt = SF and roll-tracked WIP item codes, feed period Production / Consumption / Purchase / Sales from the same roll-mail sources (prod_rmd transfer view, lamination, outside-roll MRN, invoiced despatch)—not only WarehouseStoreinwards/outwards. Non-roll RM/FG/consumables stay 100% WarehouseStore* as today.";
            steps.Add("Extend SP_STOCKANALYSIS_RPT_ALL_BOOK #Mv (or parallel insert) with roll-mail-equivalent kg for items where Item.Deptt = 'SF' AND ItemCode LIKE 'WIP%' (and optionally SF% fabric), classified like SP_KP_ROLL_MAIL.");
            steps.Add("Keep Op/Cl factory owned anchored to WareHouse; JW columns unchanged; do not double-count if a row already exists on WarehouseStore*.");
            steps.Add("Detail expand: keep roll cards; godown lines stay WareHouse—optionally show ‘roll-derived movement’ in UI for WIP rows.");
            steps.Add("Posting (phase 2): optionally mirror roll transfer to WarehouseStore* so legacy screens and BOOK stay aligned without SP duplication.");
        }
        else if (wipStoreIn + wipStoreOut < 1m && rmStoreIn + rmStoreOut > 1m)
        {
            rule =
                "Posting rule: every roll-mail event that changes WIP kg must write WarehouseStoreinwards/outwards on the same item code and godown names BOOK already classifies (mirror ProductionCommonFunction on roll transfer / loom output / lamination consume). BOOK procedure stays as-is.";
            steps.Add("Roll warehouse transfer (Frm/API): after SP_Prod_RMD_transaction, insert WarehouseStore out+in for FGItemCode.");
            steps.Add("Lamination / outside roll / invoiced sale: same mirror pattern.");
            steps.Add("Validate with compare-roll-mail until BOOK Prod/Cons matches roll mail per day.");
        }
        else
        {
            rule =
                "Hybrid: WarehouseStore remains authoritative for RM/FG/consumables; SF WIP uses roll-derived period columns in BOOK while closing remains WareHouse until godown vs roll reconciliation (especially Despatch) is fixed.";
            steps.Add("Audit Despatch and other godowns where roll cards ≠ WareHouse book.");
        }

        if (wipWhTotal > GetMetric(wipMetrics, "Roll stock (vw_Prod_BeforeRMD kg)") + 10000m)
            findings.Add(
                $"Item WareHouse total ({wipWhTotal:N0} kg) is much larger than live loom roll pending ({GetMetric(wipMetrics, "Roll stock (vw_Prod_BeforeRMD kg)"):N0} kg)—closing is a godown ledger, not roll-card sum.");

        return new StockMovementAuditResponse
        {
            CompanyName = company,
            DateFrom = df,
            DateTo = dt,
            FabricWipMetrics = wipMetrics,
            ControlRmMetrics = rmMetrics,
            WipPopulationStats = popStats,
            RecommendedRule = rule,
            Findings = findings,
            ImplementationSteps = steps,
        };
    }

    private async Task<string?> FindRmItemWithStoreActivityAsync(
        SqlConnection connection, string company, DateTime df, DateTime dt, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandTimeout = DetailTimeoutSeconds;
        cmd.CommandText = @"
SELECT TOP 1 i.ItemCode
FROM WarehouseStoreinwards wi WITH (NOLOCK)
INNER JOIN Item i WITH (NOLOCK) ON i.CompanyName = wi.companyname AND i.ItemCode = wi.Itemcode
WHERE wi.companyname = @co AND wi.sysdate >= @df AND wi.sysdate < DATEADD(day, 1, @dt)
  AND i.Deptt = 'RM' AND i.ItemCode NOT LIKE 'WIP%'
GROUP BY i.Itemcode
ORDER BY SUM(ABS(ISNULL(wi.qty, 0))) DESC";
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@df", SqlDbType.Date).Value = df;
        cmd.Parameters.Add("@dt", SqlDbType.Date).Value = dt;
        var o = await cmd.ExecuteScalarAsync(ct);
        return o == null || o == DBNull.Value ? null : o.ToString()!.Trim();
    }

    private async Task<IReadOnlyList<StockMovementAuditMetric>> ReadItemAuditMetricsAsync(
        SqlConnection connection,
        string company,
        string item,
        DateTime df,
        DateTime dt,
        CancellationToken ct)
    {
        var list = new List<StockMovementAuditMetric>();
        await using var cmd = connection.CreateCommand();
        cmd.CommandTimeout = ReportTimeoutSeconds;
        cmd.CommandText = @"
DECLARE @co varchar(150) = @pCo, @it varchar(50) = @pIt;
DECLARE @df date = @pDf, @dt date = @pDt;
DECLARE @dtEnd datetime = DATEADD(day, 1, @dt);

SELECT
  (SELECT CAST(SUM(ABS(ISNULL(qty, 0))) AS decimal(18,3)) FROM WarehouseStoreinwards WITH (NOLOCK)
   WHERE companyname = @co AND Itemcode = @it AND sysdate >= @df AND sysdate < @dtEnd) AS StoreInKg,
  (SELECT CAST(SUM(ABS(ISNULL(qty, 0))) AS decimal(18,3)) FROM WarehouseStoreoutwards WITH (NOLOCK)
   WHERE companyname = @co AND itemcode = @it AND sysdate >= @df AND sysdate < @dtEnd) AS StoreOutKg,
  (SELECT COUNT(*) FROM WarehouseStoreinwards WITH (NOLOCK)
   WHERE companyname = @co AND Itemcode = @it AND sysdate >= @df AND sysdate < @dtEnd) AS StoreInRows,
  (SELECT COUNT(*) FROM WarehouseStoreoutwards WITH (NOLOCK)
   WHERE companyname = @co AND itemcode = @it AND sysdate >= @df AND sysdate < @dtEnd) AS StoreOutRows,
  (SELECT CAST(SUM(ABS(ISNULL(v.NetWt, 0))) AS decimal(18,3))
   FROM Vw_prod_LoomTransaferDatewise v WITH (NOLOCK)
   LEFT JOIN Prod_RMD_InOut io WITH (NOLOCK) ON io.iSrNo = v.ISRNO
   WHERE v.Companyname = @co AND ISNULL(io.FGITEMCODE, '') = @it
     AND v.TransferDate >= @df AND v.TransferDate < @dtEnd) AS RollXferKg,
  (SELECT CAST(SUM(ISNULL(l.UNetWt, 0)) AS decimal(18,3)) FROM MISLaminationEntry l WITH (NOLOCK)
   WHERE l.Companyname = @co AND l.FGItemCode = @it AND l.HodApprove = 'Approved'
     AND l.Sysdate >= @df AND l.Sysdate < @dtEnd) AS LamConsKg,
  (SELECT CAST(SUM(ISNULL(l.NetWt, 0)) AS decimal(18,3)) FROM MISLaminationEntry l WITH (NOLOCK)
   WHERE l.Companyname = @co AND l.FGLAMCode = @it AND l.HodApprove = 'Approved'
     AND l.Sysdate >= @df AND l.Sysdate < @dtEnd) AS LamProdKg,
  (SELECT CAST(SUM(ISNULL(w.StkInHand, 0)) AS decimal(18,3)) FROM WareHouse w WITH (NOLOCK)
   WHERE w.CompanyName = @co AND w.ItemCode = @it
     AND UPPER(RTRIM(w.WareHouseName)) NOT IN ('STORE', 'STORE DEPARTMENT')) AS WhSumKg,
  (SELECT CAST(SUM(ABS(ISNULL(i.qty, 0))) AS decimal(18,3))
   FROM WarehouseStoreinwards i WITH (NOLOCK)
   WHERE i.companyname = @co AND i.Itemcode = @it AND i.sysdate >= @df AND i.sysdate < @dtEnd
     AND ISNULL(i.fromwarehouse, '') LIKE '%Plant%'
     AND CASE WHEN NULLIF(RTRIM(ISNULL(i.towarehouse, '')), '') IS NULL THEN ISNULL(i.fromwarehouse, '') ELSE i.towarehouse END LIKE '%Godown%') AS BookProdKg,
  (SELECT CAST(SUM(ABS(ISNULL(o.qty, 0))) AS decimal(18,3))
   FROM WarehouseStoreoutwards o WITH (NOLOCK)
   WHERE o.companyname = @co AND o.itemcode = @it AND o.sysdate >= @df AND o.sysdate < @dtEnd
     AND ISNULL(o.fromwarehouse, '') LIKE '%Loom%'
     AND (NULLIF(RTRIM(ISNULL(o.towarehouse, '')), '') IS NULL OR ISNULL(o.towarehouse, '') NOT LIKE '%Godown%')) AS BookConsKg,
  (SELECT CAST(SUM(ISNULL(fPendingQty, 0)) AS decimal(18,3)) FROM vw_Prod_BeforeRMD WITH (NOLOCK)
   WHERE Companyname = @co AND FGItemCode = @it AND status = 'Loom' AND ROUND(fPendingQty, 2) > 0
     AND ISNULL(vStatus, 'Approved') = 'Approved') AS RollPendingKg";
        cmd.Parameters.Add("@pCo", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@pIt", SqlDbType.VarChar, 50).Value = item;
        cmd.Parameters.Add("@pDf", SqlDbType.Date).Value = df;
        cmd.Parameters.Add("@pDt", SqlDbType.Date).Value = dt;

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return list;

        void Add(string label, int ord, string unit = "kg", string? note = null)
        {
            var v = reader.IsDBNull(ord) ? 0m : Convert.ToDecimal(reader.GetValue(ord));
            list.Add(new StockMovementAuditMetric { Label = label, Value = v, Unit = unit, Note = note });
        }

        Add("WarehouseStore in (kg)", 0);
        Add("WarehouseStore out (kg)", 1);
        Add("WarehouseStore in rows", 2, "rows");
        Add("WarehouseStore out rows", 3, "rows");
        Add("Roll transfer view (kg)", 4);
        Add("Lamination consume (kg)", 5);
        Add("Lamination produce (kg)", 6);
        Add("WareHouse StkInHand sum (kg)", 7);
        Add("BOOK-classified production (kg)", 8);
        Add("BOOK-classified consumption (kg)", 9);
        Add("Roll stock (vw_Prod_BeforeRMD kg)", 10, "kg", "Loom pending for item, not despatch needle lam rules");
        return list;
    }

    private async Task<IReadOnlyList<StockMovementAuditMetric>> ReadWipPopulationStatsAsync(
        SqlConnection connection, string company, DateTime df, DateTime dt, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandTimeout = ReportTimeoutSeconds;
        cmd.CommandText = @"
DECLARE @co varchar(150) = @pCo;
DECLARE @df date = @pDf, @dt date = @pDt;
DECLARE @dtEnd datetime = DATEADD(day, 1, @dt);

;WITH wip AS (
  SELECT DISTINCT ItemCode FROM Item WITH (NOLOCK)
  WHERE CompanyName = @co AND Deptt IN ('SF', 'FG') AND ItemCode LIKE 'WIP%'
),
rollAct AS (
  SELECT DISTINCT ISNULL(io.FGITEMCODE, '') AS ItemCode
  FROM Vw_prod_LoomTransaferDatewise v WITH (NOLOCK)
  LEFT JOIN Prod_RMD_InOut io WITH (NOLOCK) ON io.iSrNo = v.ISRNO
  WHERE v.Companyname = @co AND v.TransferDate >= @df AND v.TransferDate < @dtEnd
    AND ISNULL(io.FGITEMCODE, '') LIKE 'WIP%'
),
storeAct AS (
  SELECT DISTINCT Itemcode AS ItemCode FROM WarehouseStoreinwards WITH (NOLOCK)
  WHERE companyname = @co AND sysdate >= @df AND sysdate < @dtEnd AND Itemcode LIKE 'WIP%'
  UNION
  SELECT DISTINCT itemcode FROM WarehouseStoreoutwards WITH (NOLOCK)
  WHERE companyname = @co AND sysdate >= @df AND sysdate < @dtEnd AND itemcode LIKE 'WIP%'
)
SELECT
  (SELECT COUNT(*) FROM wip) AS WipItems,
  (SELECT COUNT(*) FROM rollAct) AS RollActive,
  (SELECT COUNT(*) FROM storeAct) AS StoreActive,
  (SELECT COUNT(*) FROM wip w WHERE EXISTS (SELECT 1 FROM rollAct r WHERE r.ItemCode = w.ItemCode)) AS WipWithRoll,
  (SELECT COUNT(*) FROM wip w WHERE EXISTS (SELECT 1 FROM storeAct s WHERE s.ItemCode = w.ItemCode)) AS WipWithStore,
  (SELECT COUNT(*) FROM wip w WHERE EXISTS (SELECT 1 FROM rollAct r WHERE r.ItemCode = w.ItemCode)
     AND EXISTS (SELECT 1 FROM storeAct s WHERE s.ItemCode = w.ItemCode)) AS WipWithBoth";
        cmd.Parameters.Add("@pCo", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@pDf", SqlDbType.Date).Value = df;
        cmd.Parameters.Add("@pDt", SqlDbType.Date).Value = dt;

        var list = new List<StockMovementAuditMetric>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            list.Add(new StockMovementAuditMetric { Label = "WIP item codes (master)", Value = reader.GetInt32(0), Unit = "items" });
            list.Add(new StockMovementAuditMetric { Label = "WIP items with roll transfers", Value = reader.GetInt32(1), Unit = "items" });
            list.Add(new StockMovementAuditMetric { Label = "WIP items with WarehouseStore row", Value = reader.GetInt32(2), Unit = "items" });
            list.Add(new StockMovementAuditMetric { Label = "WIP with roll activity (in master)", Value = reader.GetInt32(3), Unit = "items" });
            list.Add(new StockMovementAuditMetric { Label = "WIP with store activity (in master)", Value = reader.GetInt32(4), Unit = "items" });
            list.Add(new StockMovementAuditMetric { Label = "WIP items with both", Value = reader.GetInt32(5), Unit = "items" });
        }
        return list;
    }
}