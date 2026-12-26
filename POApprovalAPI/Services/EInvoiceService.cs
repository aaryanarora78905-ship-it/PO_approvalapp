using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using ClosedXML.Excel;

namespace POApprovalAPI.Services;

/// <summary>
/// Stores the "details from e-invoices" Excel of the GST portal per GSTIN and month, and compares it with GSTR-1.
/// B2B and CDNR match on GSTIN + document number; EXP and CDNUR match on document number only.
/// </summary>
public sealed class EInvoiceService
{
    /// <summary>Largest rupee difference that still counts as a match.</summary>
    public const decimal Tolerance = 2m;

    public const string B2b = "b2b";
    public const string Cdnr = "cdnr";
    public const string Cdnur = "cdnur";
    public const string Exp = "exp";

    private readonly string _root;
    private readonly object _gate = new();

    public EInvoiceService(IConfiguration config, IHostEnvironment env)
    {
        var configured = config["EInvoice:DataDirectory"];
        _root = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(env.ContentRootPath, "Data", "EInvoice")
            : Path.GetFullPath(configured);
    }

    /// <summary>Folder for the stored files. It ignores itself in git because the files hold customer data.</summary>
    public string EnsureFolder()
    {
        Directory.CreateDirectory(_root);
        var ignore = Path.Combine(_root, ".gitignore");
        if (!File.Exists(ignore))
            File.WriteAllText(ignore, "*\n");
        return _root;
    }

    public static bool IsGstin(string? value) => Regex.IsMatch(value ?? "", "^[0-9]{2}[A-Z0-9]{13}$");

    /// <summary>Path without extension: one workbook is stored as .xlsx, several parts as one .zip.</summary>
    private string FilePath(string gstin, DateTime month)
    {
        if (!IsGstin(gstin))
            throw new ArgumentException("Pick one GSTIN first.");
        return Path.Combine(_root, $"{gstin}-{month:yyyy-MM}");
    }

    /// <summary>
    /// Stores one month. GST gives large months (over 500 rows) as zip files with several workbooks.
    /// Everything is read before saving, so an unreadable download never replaces a good one.
    /// </summary>
    public (int Documents, int Parts) Save(string gstin, DateTime month, IReadOnlyList<byte[]> files)
    {
        var path = FilePath(gstin, month);
        EnsureFolder();
        List<byte[]> workbooks;
        List<EInvoiceLine> lines;
        try
        {
            workbooks = OnlyFor(gstin, month, files.SelectMany(Workbooks).ToList());
            lines = ParseParts(workbooks);
        }
        catch
        {
            lock (_gate)
            {
                for (var i = 0; i < files.Count; i++)
                    File.WriteAllBytes($"{path}-{i + 1}.unread", files[i]);
            }
            throw;
        }

        lock (_gate)
        {
            var temp = path + ".tmp";
            if (workbooks.Count == 1)
            {
                File.WriteAllBytes(temp, workbooks[0]);
                File.Move(temp, path + ".xlsx", overwrite: true);
                File.Delete(path + ".zip");
            }
            else
            {
                using (var zip = new ZipArchive(File.Create(temp), ZipArchiveMode.Create))
                {
                    for (var i = 0; i < workbooks.Count; i++)
                    {
                        using var entry = zip.CreateEntry($"part-{i + 1}.xlsx", CompressionLevel.NoCompression).Open();
                        entry.Write(workbooks[i]);
                    }
                }
                File.Move(temp, path + ".zip", overwrite: true);
                File.Delete(path + ".xlsx");
            }
        }
        return (lines.Select(x => (x.Section, x.Gstin, x.Number)).Distinct().Count(), workbooks.Count);
    }

    public (List<EInvoiceLine> Lines, DateTime FetchedAtUtc)? Load(string gstin, DateTime month)
    {
        var path = FilePath(gstin, month);
        lock (_gate)
        {
            var stored = File.Exists(path + ".zip") ? path + ".zip" : path + ".xlsx";
            if (!File.Exists(stored))
                return null;
            return (ParseParts(Workbooks(File.ReadAllBytes(stored))), File.GetLastWriteTimeUtc(stored));
        }
    }

    // ---------------------------------------------------------------- reading

    /// <summary>The workbooks inside a download: the file itself when it is an Excel, else every Excel in the zip.</summary>
    public static List<byte[]> Workbooks(byte[] file)
    {
        if (file.Length < 4 || file[0] != (byte)'P' || file[1] != (byte)'K')
            throw new InvalidOperationException("GST sent a file that is neither Excel nor zip.");
        using var archive = new ZipArchive(new MemoryStream(file, writable: false), ZipArchiveMode.Read);
        // An .xlsx is itself a zip and always has this entry.
        if (archive.GetEntry("[Content_Types].xml") is not null)
            return [file];

        var found = new List<byte[]>();
        foreach (var entry in archive.Entries)
        {
            var inner = entry.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
            if (!inner && !entry.Name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
                continue;
            using var source = entry.Open();
            using var copy = new MemoryStream();
            source.CopyTo(copy);
            if (inner) found.AddRange(Workbooks(copy.ToArray()));
            else found.Add(copy.ToArray());
        }
        if (found.Count == 0)
            throw new InvalidOperationException("The GST zip has no Excel file in it. It contains: "
                + string.Join(", ", archive.Entries.Select(x => x.Name).Take(10)));
        return found;
    }

    private sealed record ReadMe(string Gstin, string Period, DateTime? UpdatedTill);

    /// <summary>GSTIN, tax period (MMyyyy) and data time that GST writes on the "Read me" sheet.</summary>
    private static ReadMe ReadMeOf(byte[] workbook)
    {
        using var stream = new MemoryStream(workbook, writable: false);
        using var wb = new XLWorkbook(stream);
        string gstin = "", period = "";
        DateTime? updated = null;
        var ws = wb.Worksheets.FirstOrDefault(x => Token(x.Name) == "README");
        for (var r = 1; ws is not null && r <= 15; r++)
        {
            var value = ws.Cell(r, 3).GetFormattedString().Trim();
            switch (Token(ws.Cell(r, 1).GetString()))
            {
                case "GSTIN": gstin = value.ToUpperInvariant(); break;
                case "TAXPERIOD": period = value.PadLeft(6, '0'); break;
                case "DATEUPDATEDTILL":
                    if (DateTime.TryParseExact(value, "dd-MMM-yyyy HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
                        updated = at;
                    break;
            }
        }
        return new ReadMe(gstin, period, updated);
    }

    /// <summary>Drops files of another month from the download history, and refuses files of another GSTIN.</summary>
    private static List<byte[]> OnlyFor(string gstin, DateTime month, List<byte[]> workbooks)
    {
        var kept = new List<byte[]>();
        var other = new List<string>();
        foreach (var workbook in workbooks)
        {
            var info = ReadMeOf(workbook);
            if (info.Gstin.Length > 0 && !string.Equals(info.Gstin, gstin, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"GST gave a file for GSTIN {info.Gstin} instead of {gstin}.");
            if (info.Period.Length > 0 && info.Period != month.ToString("MMyyyy", CultureInfo.InvariantCulture))
                other.Add(info.Period);
            else
                kept.Add(workbook);
        }
        if (kept.Count == 0)
            throw new InvalidOperationException($"GST gave files only for other months ({string.Join(", ", other.Distinct())}).");
        return kept;
    }

    /// <summary>
    /// Joins the parts. A line repeated in another part is counted once, and when the history holds an older file
    /// as well, the newer file wins for every document it contains.
    /// </summary>
    public static List<EInvoiceLine> ParseParts(IReadOnlyList<byte[]> workbooks)
    {
        var all = new List<EInvoiceLine>();
        var seen = new HashSet<EInvoiceLine>();
        var newest = new Dictionary<(string, string, string), DateTime>();
        var known = 0;
        var sheets = new List<string>();
        var ordered = workbooks.Count == 1
            ? [(Workbook: workbooks[0], At: DateTime.MaxValue)]
            : workbooks.Select(x => (Workbook: x, At: ReadMeOf(x).UpdatedTill ?? DateTime.MaxValue)).OrderByDescending(x => x.At).ToList();
        foreach (var (workbook, at) in ordered)
        {
            using var stream = new MemoryStream(workbook, writable: false);
            var lines = ParseWorkbook(stream, sheets, ref known)
                .Where(x => !newest.TryGetValue((x.Section, x.Gstin, x.Number), out var from) || from - at < TimeSpan.FromHours(1))
                .ToList();
            all.AddRange(lines.Where(x => !seen.Contains(x)));
            seen.UnionWith(lines);
            foreach (var x in lines)
                newest.TryAdd((x.Section, x.Gstin, x.Number), at);
        }
        if (known == 0)
            throw new InvalidOperationException(
                "No B2B, CDNR, CDNUR or EXP sheet was found in the e-invoice file. Sheets: " + string.Join(", ", sheets));
        return all;
    }

    /// <summary>Columns are found by heading, not position, so a reordered or two-row heading still reads.</summary>
    private static List<EInvoiceLine> ParseWorkbook(Stream stream, List<string> sheets, ref int known)
    {
        using var wb = new XLWorkbook(stream);
        sheets.AddRange(wb.Worksheets.Select(x => x.Name));
        var lines = new List<EInvoiceLine>();
        foreach (var ws in wb.Worksheets)
        {
            var section = SectionOf(ws.Name);
            if (section is null)
                continue;
            var isNote = section is Cdnr or Cdnur;
            var columns = FindColumns(ws, isNote, out var firstDataRow);
            if (columns is null)
            {
                if ((ws.LastRowUsed()?.RowNumber() ?? 0) == 0)
                    continue;
                throw new InvalidOperationException(
                    $"The '{ws.Name}' sheet in the e-invoice file has headings this app does not recognise.");
            }
            known++;

            var last = ws.LastRowUsed()?.RowNumber() ?? 0;
            for (var r = firstDataRow; r <= last; r++)
            {
                var row = ws.Row(r);
                var number = Text(row, columns, "number");
                if (number.Length == 0 || number.StartsWith("Total", StringComparison.OrdinalIgnoreCase))
                    continue;
                lines.Add(new EInvoiceLine(
                    section,
                    Text(row, columns, "gstin").ToUpperInvariant(),
                    Text(row, columns, "name"),
                    number,
                    Text(row, columns, "date"),
                    Text(row, columns, "type"),
                    Text(row, columns, "noteType"),
                    Number(row, columns, "rate"),
                    Number(row, columns, "taxable"),
                    Number(row, columns, "igst") + Number(row, columns, "cgst") + Number(row, columns, "sgst"),
                    Text(row, columns, "status")));
            }
        }

        return lines;
    }

    private static string? SectionOf(string sheetName)
    {
        var name = Token(sheetName);
        // Amendment sheets (b2ba, cdnra, expa) are a different return table.
        if (name.StartsWith("B2BA", StringComparison.Ordinal) || name is "CDNRA" or "CDNURA" or "EXPA")
            return null;
        if (name.StartsWith("B2B", StringComparison.Ordinal)) return B2b;
        if (name.StartsWith("CDNUR", StringComparison.Ordinal)) return Cdnur;
        if (name.StartsWith("CDNR", StringComparison.Ordinal)) return Cdnr;
        if (name.StartsWith("EXP", StringComparison.Ordinal)) return Exp;
        return null;
    }

    private static Dictionary<string, int>? FindColumns(IXLWorksheet ws, bool isNote, out int firstDataRow)
    {
        firstDataRow = 0;
        var lastRow = Math.Min(ws.LastRowUsed()?.RowNumber() ?? 0, 20);
        var lastColumn = ws.LastColumnUsed()?.ColumnNumber() ?? 0;
        for (var r = 1; r <= lastRow; r++)
        {
            var hasTaxable = false;
            for (var c = 1; c <= lastColumn && !hasTaxable; c++)
                hasTaxable = FieldOf(Token(ws.Cell(r, c).GetString()), isNote) == "taxable";
            if (!hasTaxable)
                continue;

            var map = new Dictionary<string, int>(StringComparer.Ordinal);
            var headerEnd = r;
            foreach (var hr in new[] { r, r - 1, r + 1 })
            {
                if (hr < 1) continue;
                for (var c = 1; c <= lastColumn; c++)
                {
                    var field = FieldOf(Token(ws.Cell(hr, c).GetString()), isNote);
                    if (field is null || !map.TryAdd(field, c)) continue;
                    headerEnd = Math.Max(headerEnd, hr);
                }
            }
            if (!map.ContainsKey("number"))
                continue;
            firstDataRow = headerEnd + 1;
            return map;
        }
        return null;
    }

    private static string? FieldOf(string t, bool isNote)
    {
        if (t.Length == 0) return null;
        if (t.StartsWith("TAXABLEVALUE", StringComparison.Ordinal)) return "taxable";
        if (t is "RATE" or "TAXRATE" || t.StartsWith("RATE", StringComparison.Ordinal) && t.Length <= 12) return "rate";
        if (t.StartsWith("INTEGRATEDTAX", StringComparison.Ordinal) || t.StartsWith("IGST", StringComparison.Ordinal)) return "igst";
        if (t.StartsWith("CENTRALTAX", StringComparison.Ordinal) || t.StartsWith("CGST", StringComparison.Ordinal)) return "cgst";
        if (t.StartsWith("STATEUTTAX", StringComparison.Ordinal) || t.StartsWith("STATETAX", StringComparison.Ordinal)
            || t.StartsWith("SGST", StringComparison.Ordinal)) return "sgst";
        if (t.StartsWith("GSTINUIN", StringComparison.Ordinal) || t.StartsWith("GSTINOF", StringComparison.Ordinal) || t == "GSTIN") return "gstin";
        if (t.StartsWith("RECEIVERNAME", StringComparison.Ordinal) || t.StartsWith("RECIPIENTNAME", StringComparison.Ordinal)
            || t.StartsWith("TRADELEGALNAME", StringComparison.Ordinal)) return "name";
        if (t.StartsWith("EINVOICESTATUS", StringComparison.Ordinal) || t == "IRNSTATUS") return "status";
        if (t is "EXPORTTYPE" or "INVOICETYPE" or "URTYPE" or "NOTESUPPLYTYPE" or "SUPPLYTYPE") return "type";
        if (isNote)
        {
            if (t is "NOTENUMBER" or "NOTENO" || t.StartsWith("CREDITDEBITNOTEN", StringComparison.Ordinal)
                || t.StartsWith("DEBITCREDITNOTEN", StringComparison.Ordinal)) return "number";
            if (t == "NOTEDATE") return "date";
            if (t is "NOTETYPE" or "DOCUMENTTYPE") return "noteType";
        }
        else
        {
            if (t is "INVOICENUMBER" or "INVOICENO") return "number";
            if (t == "INVOICEDATE") return "date";
        }
        return null;
    }

    private static string Token(string? value)
    {
        var sb = new StringBuilder();
        foreach (var ch in value ?? "")
            if (char.IsLetterOrDigit(ch)) sb.Append(char.ToUpperInvariant(ch));
        return sb.ToString();
    }

    private static string Text(IXLRow row, Dictionary<string, int> columns, string field) =>
        columns.TryGetValue(field, out var c) ? row.Cell(c).GetFormattedString().Trim() : "";

    private static decimal Number(IXLRow row, Dictionary<string, int> columns, string field)
    {
        if (!columns.TryGetValue(field, out var c)) return 0m;
        var cell = row.Cell(c);
        if (cell.TryGetValue<double>(out var number)) return Math.Round((decimal)number, 4);
        var text = cell.GetString().Replace(",", "").Replace("₹", "").Replace("%", "").Trim();
        return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0m;
    }

    // ---------------------------------------------------------------- matching

    private static string DocNo(string? value) => Regex.Replace(value ?? "", @"\s+", "").ToUpperInvariant();

    /// <summary>"with", "without" or "" when the supply is not an export / SEZ supply.</summary>
    internal static string PayType(string? value)
    {
        var t = Token(value);
        if (t.Contains("WITHOUTPAY", StringComparison.Ordinal) || t.EndsWith("WOPAY", StringComparison.Ordinal)
            || t.EndsWith("WOP", StringComparison.Ordinal)) return "without";
        if (t.Contains("WITHPAY", StringComparison.Ordinal) || t.EndsWith("WPAY", StringComparison.Ordinal)
            || t.EndsWith("WP", StringComparison.Ordinal)) return "with";
        return "";
    }

    /// <summary>One entry per row key; the same keys are built in the UI (einvoiceKey in gst-api.ts).</summary>
    public static string RowKey(string section, string company, string number, string erpNumber, string noteType = "") =>
        string.Join('|', section, company, number, erpNumber, noteType);

    private sealed record ErpLine(string Section, string Key, string Company, string Gstin, string Party, string Number, string ErpNumber,
        string PayType, string NoteType, decimal Rate, decimal Taxable, decimal Tax);

    public static EInvoiceCompareDto Compare(string gstin, DateTime month, Gstr1ReportDto report,
        IReadOnlyList<EInvoiceLine>? file, DateTime? fetchedAtUtc)
    {
        if (file is null)
            return new EInvoiceCompareDto(gstin, month, false, null, Tolerance, [], new Dictionary<string, EInvoiceRowDto>(), []);

        var erp = report.B2b.Select(x => new ErpLine(B2b, RowKey(B2b, x.Company, x.InvoiceNo, x.ErpInvoiceNo), x.Company, x.Gstin,
                x.ReceiverName, x.InvoiceNo, x.ErpInvoiceNo, PayType(x.InvoiceType), "", x.Rate, x.Taxable, x.Igst + x.Cgst + x.Sgst))
            .Concat(report.Exp.Select(x => new ErpLine(Exp, RowKey(Exp, x.Company, x.InvoiceNo, x.ErpInvoiceNo), x.Company, "",
                x.ReceiverName, x.InvoiceNo, x.ErpInvoiceNo, PayType(x.ExportType), "", x.Rate, x.Taxable, x.Igst)))
            .Concat(report.Cdnr.Select(x => new ErpLine(Cdnr, RowKey(Cdnr, x.Company, x.NoteNo, x.ErpNoteNo, x.NoteType), x.Company, x.Gstin,
                x.ReceiverName, x.NoteNo, x.ErpNoteNo, PayType(x.SupplyType), x.NoteType, x.Rate, x.Taxable, x.Igst + x.Cgst + x.Sgst)))
            .Concat(report.Cdnur.Select(x => new ErpLine(Cdnur, RowKey(Cdnur, x.Company, x.NoteNo, x.ErpNoteNo, x.NoteType), x.Company, "",
                x.ReceiverName, x.NoteNo, x.ErpNoteNo, PayType(x.SupplyType), x.NoteType, x.Rate, x.Taxable, x.Igst + x.Cgst + x.Sgst)))
            .GroupBy(x => x.Key)
            .Select(g => g.ToList())
            .ToList();

        static bool UsesGstin(string section) => section is B2b or Cdnr;
        static string FileKey(string section, string party, string number) =>
            $"{section}|{(UsesGstin(section) ? party.Trim().ToUpperInvariant() : "")}|{DocNo(number)}";

        var documents = file.GroupBy(x => FileKey(x.Section, x.Gstin, x.Number)).ToDictionary(g => g.Key, g => g.ToList());
        // Same section and number under any GSTIN, to explain a wrong GSTIN instead of only "not found".
        var byNumber = file.GroupBy(x => $"{x.Section}|{DocNo(x.Number)}").ToDictionary(g => g.Key, g => g.First());
        var used = new HashSet<string>();
        var rows = new Dictionary<string, EInvoiceRowDto>();
        var sectionOf = new Dictionary<string, string>();

        foreach (var doc in erp)
        {
            var first = doc[0];
            sectionOf[first.Key] = first.Section;
            var fileKey = FileKey(first.Section, first.Gstin, first.Number);
            if (!documents.TryGetValue(fileKey, out var match))
            {
                fileKey = FileKey(first.Section, first.Gstin, first.ErpNumber);
                documents.TryGetValue(fileKey, out match);
            }

            if (match is null)
            {
                var reason = "Not in e-invoice";
                if (UsesGstin(first.Section) && byNumber.TryGetValue($"{first.Section}|{DocNo(first.Number)}", out var other))
                    reason = $"GSTIN differs: ERP {first.Gstin}, e-invoice {other.Gstin}";
                rows[first.Key] = new EInvoiceRowDto("missing", null, null, reason);
                continue;
            }

            used.Add(fileKey);
            rows[first.Key] = CompareDocument(doc, match);
        }

        var extra = documents.Where(x => !used.Contains(x.Key))
            .Select(x => x.Value)
            .Select(x => new EInvoiceExtraDto(x[0].Section, x[0].Gstin, x[0].Name, x[0].Number, x[0].Date,
                x.Sum(l => l.Taxable), x.Sum(l => l.Tax), x[0].Status))
            .OrderBy(x => x.Section).ThenBy(x => x.Number).ToList();

        var sections = new[] { B2b, Cdnr, Cdnur, Exp }.Select(s =>
        {
            var own = rows.Where(x => sectionOf[x.Key] == s).Select(x => x.Value.Status).ToList();
            return new EInvoiceSectionDto(s, own.Count(x => x == "match"), own.Count(x => x == "diff"),
                own.Count(x => x == "missing"), extra.Count(x => x.Section == s));
        }).ToList();

        return new EInvoiceCompareDto(gstin, month, true, fetchedAtUtc, Tolerance, sections, rows, extra);
    }

    private static EInvoiceRowDto CompareDocument(IReadOnlyList<ErpLine> erp, IReadOnlyList<EInvoiceLine> file)
    {
        static string Rs(decimal v) => "₹" + Math.Abs(v).ToString("N2", CultureInfo.GetCultureInfo("en-IN"));
        static string Pct(IEnumerable<decimal> rates) => string.Join(" + ", rates.Select(x => x.ToString("0.###", CultureInfo.InvariantCulture) + "%"));

        var reasons = new List<string>();
        if (file.Any(x => x.Status.Contains("cancel", StringComparison.OrdinalIgnoreCase)))
            reasons.Add("E-invoice is cancelled");

        var taxableDiff = Math.Round(erp.Sum(x => x.Taxable) - file.Sum(x => x.Taxable), 2);
        var taxDiff = Math.Round(erp.Sum(x => x.Tax) - file.Sum(x => x.Tax), 2);
        if (Math.Abs(taxableDiff) > Tolerance)
            reasons.Add($"Taxable {(taxableDiff > 0 ? "more" : "less")} in ERP by {Rs(taxableDiff)}");
        if (Math.Abs(taxDiff) > Tolerance)
            reasons.Add($"GST {(taxDiff > 0 ? "more" : "less")} in ERP by {Rs(taxDiff)}");

        var erpRates = erp.GroupBy(x => x.Rate).ToDictionary(g => g.Key, g => g.Sum(x => x.Taxable));
        var fileRates = file.GroupBy(x => x.Rate).ToDictionary(g => g.Key, g => g.Sum(x => x.Taxable));
        if (!erpRates.Keys.Order().SequenceEqual(fileRates.Keys.Order()))
            reasons.Add($"Rate: ERP {Pct(erpRates.Keys.Order())}, e-invoice {Pct(fileRates.Keys.Order())}");
        else if (Math.Abs(taxableDiff) <= Tolerance && erpRates.Any(x => Math.Abs(x.Value - fileRates[x.Key]) > Tolerance))
            reasons.Add("Taxable is split differently between rates");

        var erpPay = erp.Select(x => x.PayType).FirstOrDefault(x => x.Length > 0) ?? "";
        var filePay = file.Select(x => PayType(x.Type)).FirstOrDefault(x => x.Length > 0) ?? "";
        if (erpPay.Length > 0 && filePay.Length > 0 && erpPay != filePay)
            reasons.Add($"ERP is {erpPay} payment, e-invoice is {filePay} payment");

        var erpNote = erp[0].NoteType.Trim().ToUpperInvariant();
        var fileNote = file[0].NoteType.Trim().ToUpperInvariant();
        if (erpNote.Length > 0 && fileNote.Length > 0 && erpNote[0] != fileNote[0])
            reasons.Add("Credit / debit note type differs");

        return new EInvoiceRowDto(reasons.Count == 0 ? "match" : "diff", taxableDiff, taxDiff,
            reasons.Count == 0 ? "Matched" : string.Join("; ", reasons));
    }
}

public sealed record EInvoiceLine(string Section, string Gstin, string Name, string Number, string Date, string Type, string NoteType,
    decimal Rate, decimal Taxable, decimal Tax, string Status);

/// <summary>Status is match | diff | missing (in ERP, not in the e-invoice file).</summary>
public sealed record EInvoiceRowDto(string Status, decimal? TaxableDiff, decimal? TaxDiff, string Reason);

public sealed record EInvoiceSectionDto(string Section, int Matched, int Different, int Missing, int NotInErp);

public sealed record EInvoiceExtraDto(string Section, string Gstin, string Name, string Number, string Date, decimal Taxable,
    decimal Tax, string Status);

public sealed record EInvoiceCompareDto(string Gstin, DateTime Month, bool HasFile, DateTime? FetchedAtUtc, decimal Tolerance,
    IReadOnlyList<EInvoiceSectionDto> Sections, IReadOnlyDictionary<string, EInvoiceRowDto> Rows, IReadOnlyList<EInvoiceExtraDto> NotInErp);
