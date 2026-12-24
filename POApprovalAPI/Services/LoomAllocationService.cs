using Microsoft.Data.SqlClient;
using POApprovalAPI.Models;

namespace POApprovalAPI.Services;

/// <summary>
/// Port of ERP FrmProd_AllocationMaster (Production → Loom → Allocation Master) on Prod_LoomAlocationMaster.
/// Save: every grid row is allocated on the header date; the loom's latest allocation date gets
/// ToDate = date - 1 and isActive = 'No' (even when it started the same day, so ToDate can precede it).
/// Update: rewrites the row by RecordLogId. Delete: hard delete by RecordLogId and reopens the legacy
/// MISLoomAllocationMaster row, exactly like ERP. Remarks text (including ERP's ")" and "updaeted") is kept.
/// </summary>
public class LoomAllocationService
{
    private const int HistoryRowCap = 1500;
    private const string KpWoven = "K.P. WOVEN PRIVATE LIMITED";
    private static readonly string[] AllocationTypes = ["Folding", "Marking", "2T Marking", "B.F. Marking"];

    private readonly DatabaseService _db;

    public LoomAllocationService(DatabaseService db) => _db = db;

    public async Task<LoomAllocationListResponse> ListAsync(string company, bool activeOnly, CancellationToken ct)
    {
        await using var conn = _db.CreateConnection();
        var (companyId, companyName) = await CompanyAsync(conn, null, company, ct);
        var backDays = await ScalarInt(conn, null, "SELECT TOP 1 back_days FROM Loginentry.dbo.erp_setting", ct);
        var result = new LoomAllocationListResponse
        {
            CompanyId = companyId,
            CompanyName = companyName,
            IsKpWoven = IsKp(companyName),
            MinDate = DateTime.Today.AddDays(backDays).ToString("yyyy-MM-dd"),
            MaxDate = DateTime.Today.ToString("yyyy-MM-dd"),
            AllocationTypes = AllocationTypes.ToList(),
        };

        // ERP bottom grid: ToDate IS NULL for the company, LoomNo desc. "All" adds closed history.
        await using (var cmd = new SqlCommand($"""
            SELECT TOP (@cap)
                   LA.SrNo, LA.LoomNo, LA.isActive, LA.FormulaID, ISNULL(LF.FormulaName, ''), ISNULL(LF.Material, ''), ISNULL(LF.Type, ''),
                   ISNULL(CAST(LF.WarpMesh AS varchar(10)) + 'X' + CAST(LF.WeftMesh AS varchar(10)), ''),
                   ISNULL(LA.asize, LF.Size), LA.ReqGSM, LA.Color, LA.Sector, LA.PartyName, LA.PONO,
                   ISNULL(LA.WarpBobin, ''), ISNULL(WI.ItemName, ''), ISNULL(LA.WeftBobin, ''), ISNULL(WE.ItemName, ''),
                   ISNULL(LA.FGItemCode, ''), ISNULL(FG.ItemName, ''), ISNULL(LA.AllocationType, ''), ISNULL(LA.Remarks, ''),
                   ISNULL(LA.CondWarp, ''), ISNULL(LA.CondWeft, ''), ISNULL(LA.MonoYarn, ''), ISNULL(LA.Vent, 0), ISNULL(LA.CondDNR, 0),
                   LA.AllocationDate, LA.ToDate, LA.RecordLogId
            FROM Prod_LoomAlocationMaster LA WITH (NOLOCK)
            LEFT JOIN Prod_LoomFormulaMaster LF WITH (NOLOCK) ON LF.FormulaId = LA.FormulaID
            OUTER APPLY (SELECT TOP 1 ItemName FROM item WITH (NOLOCK) WHERE ItemCode = LA.WarpBobin AND CompanyName = @c) WI
            OUTER APPLY (SELECT TOP 1 ItemName FROM item WITH (NOLOCK) WHERE ItemCode = LA.WeftBobin AND CompanyName = @c) WE
            OUTER APPLY (SELECT TOP 1 ItemName FROM item WITH (NOLOCK) WHERE ItemCode = LA.FGItemCode AND CompanyName = @c) FG
            WHERE LA.CompanyId = @id {(activeOnly ? "AND LA.ToDate IS NULL" : "")}
            ORDER BY {(activeOnly ? "LA.LoomNo DESC, LA.SrNo DESC" : "LA.AllocationDate DESC, LA.SrNo DESC")}
            """, conn))
        {
            cmd.Parameters.AddWithValue("@cap", HistoryRowCap + 1);
            cmd.Parameters.AddWithValue("@c", companyName);
            cmd.Parameters.AddWithValue("@id", companyId);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var material = Str(reader, 5);
                var type = Str(reader, 6);
                var size = Dec(reader, 8);
                var color = Str(reader, 10);
                var allocationType = Str(reader, 20);
                // Same label Loom Entry builds from the allocation (Material + Size + Type + Color + AllocationType).
                var quality = $"{material} {size:0.##} {type.ToUpperInvariant()} {color}".Trim();
                if (allocationType.Length > 0) quality = $"{quality} {allocationType}".Trim();
                var isOpen = reader.IsDBNull(28);
                result.Allocations.Add(new LoomAllocationRow
                {
                    SrNo = reader.GetInt32(0),
                    LoomNo = reader.GetInt32(1),
                    IsActive = string.Equals(Str(reader, 2).Trim(), "Yes", StringComparison.OrdinalIgnoreCase) && isOpen,
                    IsOpen = isOpen,
                    FormulaId = reader.IsDBNull(3) ? null : reader.GetInt32(3),
                    FormulaName = Str(reader, 4),
                    Material = material,
                    Type = type,
                    Mesh = Str(reader, 7),
                    Quality = quality,
                    Size = size,
                    ReqGsm = Dec(reader, 9),
                    Color = color,
                    Sector = Str(reader, 11),
                    PartyName = Str(reader, 12),
                    PoNo = Str(reader, 13),
                    WarpBobin = Str(reader, 14),
                    WarpName = Str(reader, 15),
                    WeftBobin = Str(reader, 16),
                    WeftName = Str(reader, 17),
                    FgItemCode = Str(reader, 18),
                    FgName = Str(reader, 19),
                    AllocationType = allocationType,
                    Remarks = Str(reader, 21),
                    CondWarp = Str(reader, 22),
                    CondWeft = Str(reader, 23),
                    MonoYarn = Str(reader, 24),
                    Vent = Dec(reader, 25),
                    CondDnr = Convert.ToInt32(reader.GetValue(26)),
                    AllocationDate = reader.GetDateTime(27).ToString("yyyy-MM-dd"),
                    ToDate = isOpen ? null : reader.GetDateTime(28).ToString("yyyy-MM-dd"),
                    RecordLogId = reader.GetInt32(29),
                });
            }
        }
        if (result.Allocations.Count > HistoryRowCap)
        {
            result.Truncated = true;
            result.Allocations.RemoveAt(result.Allocations.Count - 1);
        }

        result.Formulas = await FormulasAsync(conn, companyName, ct);
        // ERP GetBobinForLoom / GetConductiveForLoom / GetMonoYarnForLoom: Loom Godown stock > 0.
        result.Bobbins = await ItemOptions(conn, """
            SELECT ItemCode, ItemName, ROUND(StkInHand, 2) FROM warehouse WITH (NOLOCK)
            WHERE StkInHand > 0 AND CompanyName = @c AND WarehouseName = 'Loom Godown' ORDER BY ItemName
            """, companyName, ct);
        if (result.IsKpWoven)
        {
            result.ConductiveYarns = await ItemOptions(conn, """
                SELECT ItemCode, ItemName, ROUND(StkInHand, 2) FROM warehouse WITH (NOLOCK)
                WHERE StkInHand > 0 AND CompanyName = @c AND WarehouseName = 'Loom Godown' AND ItemName LIKE '%Conductive%Tape%'
                ORDER BY ItemName
                """, companyName, ct);
            result.MonoYarns = await ItemOptions(conn, """
                SELECT ItemCode, ItemName, ROUND(StkInHand, 2) FROM warehouse WITH (NOLOCK)
                WHERE StkInHand > 0 AND CompanyName = @c AND WarehouseName = 'Loom Godown' AND ItemName LIKE '%Monofilament%yarn%'
                ORDER BY ItemName
                """, companyName, ct);
        }
        result.FgItems = await ItemOptions(conn, """
            SELECT DISTINCT ItemCode, ItemName, NULL FROM item WITH (NOLOCK)
            WHERE GroupName LIKE '%Fabric%' AND MISCATEGORY = 'SF' AND ItemName NOT LIKE '%cutpc%'
              AND ItemName LIKE '%ul%' AND Todate IS NULL AND CompanyName = @c
            ORDER BY ItemName
            """, companyName, ct);
        // ERP GetMisColor.
        result.Colors = await Strings(conn, """
            SELECT DISTINCT color FROM (
                SELECT DISTINCT LTRIM(RTRIM(color)) AS color FROM MISLoomColorMaster WITH (NOLOCK)
                UNION ALL
                SELECT DISTINCT LTRIM(RTRIM(Colour)) FROM MISOutsideRollEntry WITH (NOLOCK) WHERE Sysdate >= '2021-04-01'
            ) A
            WHERE ISNULL(A.color, '') <> '' AND ISNUMERIC(A.color) = 0 AND LEN(A.color) > 1
            ORDER BY 1
            """, null, ct);
        result.Sectors = await Strings(conn, "SELECT sectorname FROM sectormaster WITH (NOLOCK) ORDER BY sectorname", null, ct);
        result.Parties = (await OrdersAsync(conn, companyName, ct))
            .Select(o => o.party)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        await using (var cmd = new SqlCommand(
            "SELECT DISTINCT LoomNo FROM newmisloommaster WITH (NOLOCK) WHERE companyname = @c ORDER BY LoomNo", conn))
        {
            cmd.Parameters.AddWithValue("@c", companyName);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                if (!reader.IsDBNull(0)) result.Looms.Add(Convert.ToInt32(reader.GetValue(0)));
        }
        return result;
    }

    /// <summary>ERP DtOrderNo is re-filtered to the PONOs of the chosen party.</summary>
    public async Task<List<string>> OrdersForPartyAsync(string company, string? party, CancellationToken ct)
    {
        await using var conn = _db.CreateConnection();
        var (_, companyName) = await CompanyAsync(conn, null, company, ct);
        var orders = await OrdersAsync(conn, companyName, ct);
        return orders
            .Where(o => party == null || o.party == party)
            .Select(o => o.pono)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>ERP "View Allocated Formula To Loom" (ProductionCommonFunction.GetLoomAllocationMaster).</summary>
    public async Task<List<Dictionary<string, object?>>> AllocatedOnAsync(string company, DateTime date, CancellationToken ct)
    {
        await using var conn = _db.CreateConnection();
        var (companyId, _) = await CompanyAsync(conn, null, company, ct);
        await using var cmd = new SqlCommand("""
            SELECT LA.LoomNo, LF.FormulaName, LF.Material, LF.Type, LF.Size, LF.WarpDNR, LF.WeftDNR, LF.WarpMesh, LF.WeftMesh,
                   LF.RFWidth, LF.RfNo, LF.RFMesh, LA.ReqGSM, LA.Color, LA.Sector, LA.PartyName, LA.PONO,
                   CONVERT(varchar(10), LA.AllocationDate, 23) AS AllocationDate, CONVERT(varchar(10), LA.ToDate, 23) AS ToDate,
                   LF.Shrinkage, LA.WarpBobin, LA.WeftBobin, LA.Remarks, ISNULL(LA.AllocationType, '') AS AllocationType, LA.FGItemCode
            FROM Prod_LoomAlocationMaster LA WITH (NOLOCK)
            INNER JOIN Prod_LoomFormulaMaster LF WITH (NOLOCK) ON LA.FormulaID = LF.FormulaId
            WHERE ((@d BETWEEN LA.AllocationDate AND LA.ToDate) OR (@d >= LA.AllocationDate AND LA.ToDate IS NULL))
              AND LA.CompanyId = @id AND LA.isActive = 'Yes' AND LF.IsActive = 'Yes'
            ORDER BY LA.LoomNo
            """, conn);
        cmd.Parameters.AddWithValue("@d", date.Date);
        cmd.Parameters.AddWithValue("@id", companyId);
        var rows = new List<Dictionary<string, object?>>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var row = new Dictionary<string, object?>();
            for (var i = 0; i < reader.FieldCount; i++)
                row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            rows.Add(row);
        }
        return rows;
    }

    public async Task<object> SaveAsync(LoomAllocationSaveRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Company)) throw new ArgumentException("Choose a company.");
        if (string.IsNullOrWhiteSpace(request.UserName)) throw new ArgumentException("Sign in again — user name is missing.");
        var rows = request.Rows ?? new List<LoomAllocationLine>();
        if (rows.Count == 0) throw new ArgumentException("Please Enter proper data before save");
        var date = request.AllocationDate.Date;
        var duplicate = rows.GroupBy(r => r.LoomNo).FirstOrDefault(g => g.Count() > 1);
        if (duplicate != null) throw new ArgumentException($"Loom no {duplicate.Key} is entered twice.");

        await using var conn = _db.CreateConnection();
        var (companyId, companyName) = await CompanyAsync(conn, null, request.Company, ct);
        await AssertDateAllowed(conn, date, ct);
        var kp = IsKp(companyName);
        foreach (var row in rows) Validate(row, kp);

        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            var conflicts = new List<int>();
            var formulaNames = new Dictionary<int, string>();
            var missingLooms = new List<int>();
            foreach (var row in rows)
            {
                if (await ScalarInt(conn, tx,
                        "SELECT COUNT(*) FROM newmisloommaster WHERE LoomNo = @loom AND companyname = @c",
                        ct, ("@loom", row.LoomNo), ("@c", companyName)) == 0)
                    missingLooms.Add(row.LoomNo);
                formulaNames[row.LoomNo] = await AssertReferencesAsync(conn, tx, companyId, companyName, row, ct);
                var later = await ScalarInt(conn, tx, """
                    SELECT COUNT(*) FROM Prod_LoomAlocationMaster WITH (UPDLOCK, HOLDLOCK)
                    WHERE LoomNo = @loom AND CompanyId = @id AND AllocationDate >= @d
                    """, ct, ("@loom", row.LoomNo), ("@id", companyId), ("@d", date));
                if (later > 0) conflicts.Add(row.LoomNo);
            }
            if (conflicts.Count > 0 && !request.ConfirmReallocate)
                throw new LoomAllocationConfirmException(conflicts);

            var saved = new List<object>();
            var skipped = new List<int>();
            foreach (var row in rows)
            {
                var latest = await ScalarDate(conn, tx, """
                    SELECT MAX(AllocationDate) FROM Prod_LoomAlocationMaster WITH (UPDLOCK, HOLDLOCK)
                    WHERE LoomNo = @loom AND CompanyId = @id
                    """, ct, ("@loom", row.LoomNo), ("@id", companyId));
                // ERP compares the stored date with the picker value (which carries the time of day), so the
                // same day is allowed and only a later existing allocation blocks the save.
                if (latest.HasValue && latest.Value.Date > date)
                    throw new InvalidOperationException($"Loom allocation for previous date is not allowed (loom {row.LoomNo}).");
                // ERP re-checks every grid row's loom for each row, so one loom missing from newmisloommaster
                // skips every row ("Please check Loom no.") and nothing is written.
                if (missingLooms.Count > 0)
                {
                    skipped.Add(row.LoomNo);
                    continue;
                }
                if (latest.HasValue)
                    await Exec(conn, tx, """
                        UPDATE Prod_LoomAlocationMaster SET ToDate = @to, isActive = 'No'
                        WHERE AllocationDate = @latest AND LoomNo = @loom AND CompanyId = @id
                        """, ct, ("@to", date.AddDays(-1)), ("@latest", latest.Value), ("@loom", row.LoomNo), ("@id", companyId));

                var recordLogId = await RecordLog(conn, tx, null, request.UserName,
                    $"Loom no : {row.LoomNo} is allocated for {companyName} with formula {formulaNames[row.LoomNo]})", ct);
                if (recordLogId <= 0) throw new InvalidOperationException("Could not create RecordLog for this allocation.");
                var srNo = await ScalarInt(conn, tx, """
                    INSERT INTO Prod_LoomAlocationMaster
                        (CompanyId, LoomNo, ReqGSM, Color, Sector, PartyName, PONO, AllocationDate, ToDate, RecordLogId,
                         FormulaID, WarpBobin, WeftBobin, Remarks, isActive, ASize, AllocationType, FGItemCode,
                         CondWarp, CondWeft, MonoYarn, Vent, CondDNR)
                    OUTPUT INSERTED.SrNo
                    VALUES
                        (@id, @loom, @gsm, @color, @sector, @party, @po, @date, NULL, @log,
                         @formula, @warp, @weft, @remarks, 'Yes', @size, @type, @fg,
                         @condWarp, @condWeft, @mono, @vent, @condDnr)
                    """, ct, Params(row, ("@id", companyId), ("@date", date), ("@log", recordLogId)));
                saved.Add(new { loomNo = row.LoomNo, srNo, recordLogId, closedPrevious = latest.HasValue });
            }

            await tx.CommitAsync(ct);
            return new
            {
                saved,
                skipped,
                missingLooms,
                message = skipped.Count > 0 ? "Please check Loom no." : "Loom Allocation Entry Saved Succesfully",
            };
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<object> UpdateAsync(int srNo, LoomAllocationUpdateRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Company)) throw new ArgumentException("Choose a company.");
        if (string.IsNullOrWhiteSpace(request.UserName)) throw new ArgumentException("Sign in again — user name is missing.");
        await using var conn = _db.CreateConnection();
        var (companyId, companyName) = await CompanyAsync(conn, null, request.Company, ct);
        var row = request.Row ?? new LoomAllocationLine();
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            var current = await LockOpenRow(conn, tx, companyId, srNo, ct);
            row.LoomNo = current.loomNo;
            Validate(row, IsKp(companyName));
            var formulaName = await AssertReferencesAsync(conn, tx, companyId, companyName, row, ct);

            await RecordLog(conn, tx, current.recordLogId, request.UserName,
                $"Loom no : {current.loomNo} is updaeted for {companyName} with formula {formulaName})", ct);
            await Exec(conn, tx, """
                UPDATE Prod_LoomAlocationMaster SET
                    ReqGSM = @gsm, Color = @color, Sector = @sector, PartyName = @party, PONO = @po, FormulaID = @formula,
                    WarpBobin = @warp, WeftBobin = @weft, Remarks = @remarks, ASize = @size, AllocationType = @type,
                    FGItemCode = @fg, CondWarp = @condWarp, CondWeft = @condWeft, MonoYarn = @mono, Vent = @vent, CondDNR = @condDnr
                WHERE RecordLogId = @log AND CompanyId = @id
                """, ct, Params(row, ("@log", current.recordLogId), ("@id", companyId)));

            await tx.CommitAsync(ct);
            return new { srNo, recordLogId = current.recordLogId };
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<object> DeleteAsync(int srNo, LoomAllocationDeleteRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Company)) throw new ArgumentException("Choose a company.");
        if (string.IsNullOrWhiteSpace(request.UserName)) throw new ArgumentException("Sign in again — user name is missing.");
        await using var conn = _db.CreateConnection();
        var (companyId, companyName) = await CompanyAsync(conn, null, request.Company, ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            var current = await LockOpenRow(conn, tx, companyId, srNo, ct);
            var formulaName = current.formulaId.HasValue
                ? await ScalarString(conn, tx, "SELECT ISNULL(FormulaName, '') FROM Prod_LoomFormulaMaster WHERE FormulaId = @f", ct, ("@f", current.formulaId.Value))
                : "";
            if (formulaName.Length == 0 && current.formulaId.HasValue) formulaName = current.formulaId.Value.ToString();

            await RecordLog(conn, tx, current.recordLogId, request.UserName,
                $"Loom no : {current.loomNo} is deleted for {companyName} with formula {formulaName})", ct);
            // ERP reopens the latest legacy MISLoomAllocationMaster row before this allocation date.
            var legacy = await ScalarInt(conn, tx, """
                SELECT TOP 1 transid FROM MISLoomAllocationMaster
                WHERE Companyname = @c AND LoomNo = @loom AND AllocationDate < @d
                ORDER BY AllocationDate DESC
                """, ct, ("@c", companyName), ("@loom", current.loomNo), ("@d", current.from));
            if (legacy > 0)
                await Exec(conn, tx, "UPDATE MISLoomAllocationMaster SET ToDate = NULL WHERE transid = @t", ct, ("@t", legacy));
            await Exec(conn, tx, "DELETE FROM Prod_LoomAlocationMaster WHERE RecordLogId = @log AND CompanyId = @id", ct,
                ("@log", current.recordLogId), ("@id", companyId));

            await tx.CommitAsync(ct);
            return new { srNo, recordLogId = current.recordLogId };
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    private static bool IsKp(string companyName) => string.Equals(companyName.Trim(), KpWoven, StringComparison.OrdinalIgnoreCase);

    /// <summary>ERP requires every visible grid column except Allocation Type, plus FG / bobbin rules.</summary>
    private static void Validate(LoomAllocationLine r, bool kp)
    {
        string Need(string? value, string label, int max)
        {
            var v = (value ?? "").Trim();
            if (v.Length == 0) throw new ArgumentException($"Please fill information in Loom No : {r.LoomNo} for {label}");
            if (v.Length > max) throw new ArgumentException($"Loom No {r.LoomNo}: {label} must be at most {max} characters.");
            return v;
        }

        if (r.LoomNo <= 0) throw new ArgumentException("Enter a loom number.");
        if (r.ReqGsm <= 0) throw new ArgumentException($"Please fill information in Loom No : {r.LoomNo} for Req. GSM");
        if (r.FormulaId <= 0) throw new ArgumentException($"Please fill information in Loom No : {r.LoomNo} for Formula Name");
        if (r.Size is not > 0) throw new ArgumentException($"Please fill information in Loom No : {r.LoomNo} for Size (CM)");
        r.Color = Need(r.Color, "Colour", 50);
        r.Sector = Need(r.Sector, "Sector", 50);
        // ERP's own combo values carry a leading space (" Self Production"), so party / PO are not trimmed.
        if ((r.PartyName ?? "").Trim().Length == 0) throw new ArgumentException($"Please fill information in Loom No : {r.LoomNo} for Party Name");
        if ((r.PoNo ?? "").Trim().Length == 0) throw new ArgumentException($"Please fill information in Loom No : {r.LoomNo} for MarketingOrderNo");
        if (r.PartyName!.Length > 250) throw new ArgumentException($"Loom No {r.LoomNo}: Party Name must be at most 250 characters.");
        if (r.PoNo!.Length > 150) throw new ArgumentException($"Loom No {r.LoomNo}: MarketingOrderNo must be at most 150 characters.");
        r.Remarks = Need(r.Remarks, "Remarks", 250);
        r.FgItemCode = (r.FgItemCode ?? "").Trim();
        if (r.FgItemCode.Length == 0) throw new ArgumentException("Please Select FG Code");
        if (r.FgItemCode.Length > 10) throw new ArgumentException($"Loom No {r.LoomNo}: FG item code must be at most 10 characters.");
        r.WarpBobin = (r.WarpBobin ?? "").Trim();
        r.WeftBobin = (r.WeftBobin ?? "").Trim();
        if (r.WarpBobin.Length == 0 || r.WeftBobin.Length == 0) throw new ArgumentException("Please Select proper Bobbin");
        if (r.FgItemCode == r.WarpBobin || r.FgItemCode == r.WeftBobin) throw new ArgumentException("Please Select Warp Bobbin");
        if (r.WarpBobin.Length > 150 || r.WeftBobin.Length > 150) throw new ArgumentException($"Loom No {r.LoomNo}: bobbin code is too long.");
        r.AllocationType = (r.AllocationType ?? "").Trim();
        if (r.AllocationType.Length > 0 && !AllocationTypes.Contains(r.AllocationType))
            throw new ArgumentException($"Loom No {r.LoomNo}: unknown allocation type.");

        if (kp)
        {
            if (r.Vent is null) throw new ArgumentException($"Please fill information in Loom No : {r.LoomNo} for Vent");
            if (r.CondDnr is null) throw new ArgumentException($"Please fill information in Loom No : {r.LoomNo} for Conductive DNR");
            r.CondWarp = Need(r.CondWarp, "Conductive Yarn Warp", 10);
            r.CondWeft = Need(r.CondWeft, "Cond Yarn Weft", 10);
            r.MonoYarn = Need(r.MonoYarn, "Mono. Yarn", 10);
        }
        else
        {
            r.CondWarp = "";
            r.CondWeft = "";
            r.MonoYarn = "";
            r.Vent = 0;
            r.CondDnr = 0;
        }
    }

    private static (string name, object? value)[] Params(LoomAllocationLine r, params (string name, object? value)[] extra) =>
        new (string, object?)[]
        {
            ("@loom", r.LoomNo), ("@gsm", (double)r.ReqGsm), ("@color", r.Color), ("@sector", r.Sector),
            ("@party", r.PartyName), ("@po", r.PoNo), ("@formula", r.FormulaId), ("@warp", r.WarpBobin),
            ("@weft", r.WeftBobin), ("@remarks", r.Remarks), ("@size", (double)r.Size!.Value), ("@type", r.AllocationType),
            ("@fg", r.FgItemCode), ("@condWarp", r.CondWarp), ("@condWeft", r.CondWeft), ("@mono", r.MonoYarn),
            ("@vent", (double)(r.Vent ?? 0)), ("@condDnr", r.CondDnr ?? 0),
        }.Concat(extra).ToArray();

    private static async Task AssertDateAllowed(SqlConnection conn, DateTime date, CancellationToken ct)
    {
        // ERP date picker: MinDate = today + erp_setting.back_days, MaxDate = today.
        var backDays = await ScalarInt(conn, null, "SELECT TOP 1 back_days FROM Loginentry.dbo.erp_setting", ct);
        if (date > DateTime.Today) throw new ArgumentException("Allocation date cannot be in the future.");
        if (date < DateTime.Today.AddDays(backDays))
            throw new ArgumentException($"Allocation date cannot be before {DateTime.Today.AddDays(backDays):dd-MM-yyyy}.");
    }

    /// <summary>Returns the formula name (ERP RecordLog text) after checking formula and item codes.</summary>
    private static async Task<string> AssertReferencesAsync(
        SqlConnection conn, SqlTransaction tx, int companyId, string companyName, LoomAllocationLine r, CancellationToken ct)
    {
        var name = await ScalarString(conn, tx, """
            SELECT ISNULL(FormulaName, CAST(FormulaId AS varchar(12))) FROM Prod_LoomFormulaMaster
            WHERE FormulaId = @f AND CompanyId = @id AND IsActive <> 'No'
            """, ct, ("@f", r.FormulaId), ("@id", companyId));
        if (name.Length == 0) throw new ArgumentException($"Loom No {r.LoomNo}: the selected formula is not active for this unit.");

        foreach (var (code, label) in new[] { (r.WarpBobin, "Warp bobbin"), (r.WeftBobin, "Weft bobbin"), (r.FgItemCode, "FG item") })
        {
            var exists = await ScalarInt(conn, tx,
                "SELECT COUNT(*) FROM item WHERE ItemCode = @code AND CompanyName = @c",
                ct, ("@code", code), ("@c", companyName));
            if (exists == 0) throw new ArgumentException($"Loom No {r.LoomNo}: {label} {code} is not an item of {companyName.Trim()}.");
        }
        return name;
    }

    /// <summary>ERP only loads rows from its ToDate IS NULL grid into Update / Delete.</summary>
    private static async Task<(int loomNo, int recordLogId, DateTime from, int? formulaId)> LockOpenRow(
        SqlConnection conn, SqlTransaction tx, int companyId, int srNo, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT LoomNo, RecordLogId, AllocationDate, FormulaID, CASE WHEN ToDate IS NULL THEN 1 ELSE 0 END
            FROM Prod_LoomAlocationMaster WITH (UPDLOCK, HOLDLOCK)
            WHERE SrNo = @sr AND CompanyId = @id
            """, conn, tx);
        cmd.Parameters.AddWithValue("@sr", srNo);
        cmd.Parameters.AddWithValue("@id", companyId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new ArgumentException("Allocation not found for this unit.");
        if (reader.GetInt32(4) == 0) throw new InvalidOperationException("Only open allocations (no To Date) can be updated or deleted.");
        return (reader.GetInt32(0), reader.GetInt32(1), reader.GetDateTime(2), reader.IsDBNull(3) ? null : reader.GetInt32(3));
    }

    private static async Task<(int id, string name)> CompanyAsync(SqlConnection conn, SqlTransaction? tx, string company, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(company)) throw new ArgumentException("Choose a company.");
        await using var cmd = new SqlCommand("SELECT TOP 1 srno, Name FROM FactoryInfo WHERE Name = @c", conn, tx);
        cmd.Parameters.AddWithValue("@c", company.Trim());
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new ArgumentException($"Unknown unit: {company}.");
        return (Convert.ToInt32(reader.GetValue(0)), Str(reader, 1));
    }

    private static async Task<List<LoomFormulaOption>> FormulasAsync(SqlConnection conn, string companyName, CancellationToken ct)
    {
        // ERP fillData: company formulas with isActive != 'No', ordered by name; "Show All Formula" shows the same table.
        var rows = new List<LoomFormulaOption>();
        await using var cmd = new SqlCommand("""
            SELECT FormulaId, ISNULL(FormulaName, ''),
                   ISNULL(Material + ' ' + CAST(Size AS varchar) + ' ' + CAST(Type AS varchar) + ' DNR:' + CAST(WarpDNR AS varchar)
                     + ' X ' + CAST(WeftDNR AS varchar) + ' Mesh:' + CAST(WarpMesh AS varchar) + 'X' + CAST(WeftMesh AS varchar)
                     + ' RF:' + CAST(RFWidth AS varchar), ''),
                   Material, Type, Size, WarpDNR, WeftDNR, WarpMesh, WeftMesh, RFWidth, Shrinkage,
                   CAST(WarpMesh AS varchar(10)) + 'X' + CAST(WeftMesh AS varchar(10))
            FROM Prod_LoomFormulaMaster WITH (NOLOCK)
            WHERE IsActive != 'No' AND CompanyId IN (SELECT srno FROM FactoryInfo WHERE Name = @c)
            ORDER BY FormulaName
            """, conn);
        cmd.Parameters.AddWithValue("@c", companyName);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            rows.Add(new LoomFormulaOption
            {
                FormulaId = reader.GetInt32(0),
                FormulaName = Str(reader, 1),
                Description = Str(reader, 2),
                Material = Str(reader, 3),
                Type = Str(reader, 4),
                Size = Dec(reader, 5),
                WarpDnr = Dec(reader, 6),
                WeftDnr = Dec(reader, 7),
                WarpMesh = Dec(reader, 8),
                WeftMesh = Dec(reader, 9),
                RfWidth = Dec(reader, 10),
                Shrinkage = Dec(reader, 11),
                Mesh = Str(reader, 12),
            });
        return rows;
    }

    /// <summary>ERP ProductionCommonFunction.GetFIBCPartyName — marketing orders plus the per-unit "Self" rows.</summary>
    private static async Task<List<(string party, string pono)>> OrdersAsync(SqlConnection conn, string companyName, CancellationToken ct)
    {
        var sql = """
            SELECT RTRIM(BuyerName) AS PartyName, BuyerOrderNo AS PONO, ItemNo
            FROM dESPATCH..vw_ProductionCompAndMarkInvNo WITH (NOLOCK)
            WHERE ItemNo IS NOT NULL AND (CompanyName = @c OR ProductionCompanyName = @c)
            """;
        if (companyName is "Plastene India Limited (Unit -II)" or "Plastene India Limited " or "Oswal Extrusion Limited"
            or "HCP Plastene Bulkpack Ltd (Unit - IV)")
            sql += " UNION ALL SELECT 'RP Production', 'Self', 'Self'";
        if (companyName is "Plastene India Limited " or "HCP Plastene Bulkpack Ltd (Unit - IV)")
            sql += " UNION ALL SELECT ' Self Production', ' Self', ' Self'";
        sql += " ORDER BY 1, 3";

        var rows = new List<(string, string)>();
        await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 60 };
        cmd.Parameters.AddWithValue("@c", companyName);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var party = Str(reader, 0);
            var pono = Str(reader, 1);
            if (party.Length > 0 && pono.Length > 0) rows.Add((party, pono));
        }
        return rows;
    }

    private static async Task<int> RecordLog(SqlConnection conn, SqlTransaction tx, int? recordLogId, string user, string remarks, CancellationToken ct)
    {
        // ToolsCommonFunction.SaveRecordLog with RecordLogFlag.Regular ('RG').
        await using var cmd = new SqlCommand("dbo.sp_SaveRecordLog", conn, tx) { CommandType = System.Data.CommandType.StoredProcedure };
        cmd.Parameters.AddWithValue("@RecordLogId", recordLogId.HasValue ? recordLogId.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@UserName", user ?? "");
        cmd.Parameters.AddWithValue("@Flag", "RG");
        cmd.Parameters.AddWithValue("@Remarks", remarks);
        var id = await cmd.ExecuteScalarAsync(ct);
        return id == null || id is DBNull ? 0 : Convert.ToInt32(id);
    }

    private static async Task<List<LoomItemOption>> ItemOptions(SqlConnection conn, string sql, string company, CancellationToken ct)
    {
        var rows = new List<LoomItemOption>();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@c", company);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            rows.Add(new LoomItemOption { Code = Str(reader, 0), Name = Str(reader, 1), Stock = reader.IsDBNull(2) ? null : Dec(reader, 2) });
        return rows;
    }

    private static async Task<List<string>> Strings(SqlConnection conn, string sql, string? company, CancellationToken ct)
    {
        var rows = new List<string>();
        await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 60 };
        if (company != null) cmd.Parameters.AddWithValue("@c", company);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var v = Str(reader, 0);
            if (v.Length > 0) rows.Add(v);
        }
        return rows;
    }

    private static async Task Exec(SqlConnection conn, SqlTransaction tx, string sql, CancellationToken ct, params (string name, object? value)[] args)
    {
        await using var cmd = new SqlCommand(sql, conn, tx);
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<int> ScalarInt(SqlConnection conn, SqlTransaction? tx, string sql, CancellationToken ct, params (string name, object? value)[] args)
    {
        await using var cmd = new SqlCommand(sql, conn, tx);
        foreach (var (name, arg) in args) cmd.Parameters.AddWithValue(name, arg ?? DBNull.Value);
        var value = await cmd.ExecuteScalarAsync(ct);
        return value == null || value is DBNull ? 0 : Convert.ToInt32(value);
    }

    private static async Task<string> ScalarString(SqlConnection conn, SqlTransaction? tx, string sql, CancellationToken ct, params (string name, object? value)[] args)
    {
        await using var cmd = new SqlCommand(sql, conn, tx);
        foreach (var (name, arg) in args) cmd.Parameters.AddWithValue(name, arg ?? DBNull.Value);
        var value = await cmd.ExecuteScalarAsync(ct);
        return value == null || value is DBNull ? "" : Convert.ToString(value) ?? "";
    }

    private static async Task<DateTime?> ScalarDate(SqlConnection conn, SqlTransaction tx, string sql, CancellationToken ct, params (string name, object? value)[] args)
    {
        await using var cmd = new SqlCommand(sql, conn, tx);
        foreach (var (name, arg) in args) cmd.Parameters.AddWithValue(name, arg ?? DBNull.Value);
        var value = await cmd.ExecuteScalarAsync(ct);
        return value == null || value is DBNull ? null : Convert.ToDateTime(value);
    }

    private static string Str(SqlDataReader reader, int i) => reader.IsDBNull(i) ? "" : Convert.ToString(reader.GetValue(i)) ?? "";
    private static decimal Dec(SqlDataReader reader, int i) => reader.IsDBNull(i) ? 0m : Convert.ToDecimal(reader.GetValue(i));
}
