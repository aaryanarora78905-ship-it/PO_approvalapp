using Microsoft.Data.SqlClient;
using POApprovalAPI.Models;

namespace POApprovalAPI.Services;

public class PlantProductionService
{
    private readonly DatabaseService _db;

    public PlantProductionService(DatabaseService db) => _db = db;

    public async Task<object> GetLoomSetupAsync(string company, DateTime onDate, CancellationToken ct)
    {
        await using var conn = _db.CreateConnection();
        if (LoomWip.Enabled)
        {
            await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
            await LoomWip.ConvertLooseTapeAsync(conn, tx, company, onDate.Date, ct);
            await tx.CommitAsync(ct);
        }
        var companyId = await ScalarInt(conn, null, "SELECT TOP 1 srno FROM FactoryInfo WHERE Name = @c", ct, ("@c", company));
        var allocations = new List<object>();
        // Formula fields live on prod_LoomformulaMaster; allocation has asize/color/bobbins/FG.
        await using (var cmd = new SqlCommand("""
            SELECT LA.LoomNo, LF.Material, LF.Type, ISNULL(LA.asize, LF.Size), LF.WarpDNR, LF.WeftDNR, LF.WarpMesh, LF.WeftMesh,
                   LF.RFWidth, LF.RfNo, LA.ReqGSM, LA.Sector, LA.PartyName, LA.PONO, LF.Shrinkage,
                   LA.WarpBobin, LA.WeftBobin, LA.FGItemCode,
                   WI.ItemName, WE.ItemName, FG.ItemName,
                   ISNULL(LA.Color, ''), ISNULL(LA.AllocationType, '')
            FROM Prod_LoomAlocationMaster LA
            INNER JOIN prod_LoomformulaMaster LF ON LA.formulaID = LF.formulaID
            LEFT JOIN item WI ON WI.ItemCode = LA.WarpBobin AND WI.CompanyName = @c
            LEFT JOIN item WE ON WE.ItemCode = LA.WeftBobin AND WE.CompanyName = @c
            LEFT JOIN item FG ON FG.ItemCode = LA.FGItemCode AND FG.CompanyName = @c
            WHERE LA.companyId = @id AND LA.isActive = 'Yes' AND LF.isActive = 'Yes'
              AND ((@d BETWEEN LA.allocationdate AND LA.todate) OR (@d >= LA.allocationdate AND LA.todate IS NULL))
            ORDER BY LA.LoomNo
            """, conn))
        {
            cmd.Parameters.AddWithValue("@c", company);
            cmd.Parameters.AddWithValue("@id", companyId);
            cmd.Parameters.AddWithValue("@d", onDate.Date);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var material = Str(reader, 1);
                var type = Str(reader, 2);
                var size = Dec(reader, 3);
                var warpMesh = Dec(reader, 6);
                var weftMesh = Dec(reader, 7);
                var color = Str(reader, 21);
                var allocationType = Str(reader, 22);
                // Match FrmMISLOOMProductionEntryNew loom-select fill: Material + Size + Type + Color + AllocationType
                var quality = $"{material} {size:0.##} {type.ToUpperInvariant()} {color}".Trim();
                if (allocationType.Length > 0) quality = $"{quality} {allocationType}".Trim();
                allocations.Add(new
                {
                    loom = Convert.ToString(reader.GetValue(0)) ?? "",
                    quality,
                    tube = type.Equals("TUBE", StringComparison.OrdinalIgnoreCase) || type.Equals("GZT", StringComparison.OrdinalIgnoreCase),
                    size,
                    warpDnr = Dec(reader, 4),
                    weftDnr = Dec(reader, 5),
                    warpMesh,
                    weftMesh,
                    rfWidth = Dec(reader, 8),
                    rfNo = Dec(reader, 9),
                    gsm = Dec(reader, 10).ToString("0.##"),
                    // ERP Mesh cell is WarpMesh only (not "warp x weft")
                    mesh = warpMesh.ToString("0.##"),
                    sector = Str(reader, 11),
                    party = Str(reader, 12),
                    order = Str(reader, 13),
                    shrinkage = Dec(reader, 14),
                    warpCode = Str(reader, 15),
                    weftCode = Str(reader, 16),
                    fg = Str(reader, 17),
                    warp = Str(reader, 18),
                    weft = Str(reader, 19),
                    fgName = Str(reader, 20),
                });
            }
        }

        // Same FG list as ERP colFGCode on FrmMISLOOMProductionEntryNew
        var fgItems = new List<object>();
        await using (var cmd = new SqlCommand("""
            SELECT DISTINCT ItemCode, ItemName
            FROM item
            WHERE GroupName LIKE '%Fabric%'
              AND MISCATEGORY = 'SF'
              AND ItemName NOT LIKE '%cutpc%'
              AND ItemName LIKE '%ul%'
              AND Todate IS NULL
              AND CompanyName = @c
            ORDER BY ItemName
            """, conn))
        {
            cmd.Parameters.AddWithValue("@c", company);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                fgItems.Add(new { code = Str(reader, 0), name = Str(reader, 1) });
            }
        }

        var bobbins = await Stock(conn, company, "Loom Godown", ct);
        // Preview only (ERP RollNo() on loom select); the number is re-read inside the save transaction.
        var next = await NextRollPrefix(conn, null, company, "Loom", onDate, ct);
        return new { allocations, bobbins, fgItems, nextRollNo = $"{next.stem}-{next.index:00000}" };
    }

    public async Task<object> GetLaminationRollsAsync(string company, DateTime onDate, CancellationToken ct)
    {
        await using var conn = _db.CreateConnection();
        await using var cmd = new SqlCommand("dbo.sp_prod_LaminationRollList", conn)
        {
            CommandType = System.Data.CommandType.StoredProcedure,
            CommandTimeout = 60,
        };
        cmd.Parameters.AddWithValue("@vCompanyName", company);
        cmd.Parameters.AddWithValue("@dSysDate", onDate.Date);
        var rows = new List<object>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var nets = new List<int>();
        for (var i = 0; i < reader.FieldCount; i++)
        {
            if (reader.GetName(i).Equals("NetWt", StringComparison.OrdinalIgnoreCase)) nets.Add(i);
            else map[reader.GetName(i)] = i;
        }
        while (await reader.ReadAsync(ct))
        {
            var roll = Col(reader, map, "rollNo");
            var original = nets.Count > 0 ? DecAt(reader, nets[0]) : 0m;
            var pending = nets.Count > 1 ? DecAt(reader, nets[1]) : original;
            rows.Add(new
            {
                rollNo = roll,
                metre = ColDec(reader, map, "Metre"),
                gross = ColDec(reader, map, "GrossWt"),
                tare = ColDec(reader, map, "TareWt"),
                net = pending,
                originalNet = original,
                quality = Col(reader, map, "Quality"),
                gsm = Col(reader, map, "ReqGSM"),
                outsideRoll = Col(reader, map, "partyRollNo"),
                category = Col(reader, map, "Category"),
                party = Col(reader, map, "Partyname"),
                order = Col(reader, map, "MarketingOrderno"),
                ulCode = Col(reader, map, "FGItemCode"),
                lamCode = Col(reader, map, "FGLAMCode"),
                lamRoll = roll + "L",
            });
        }
        return rows;
    }

    public async Task<object> GetLaminationMaterialsAsync(string company, CancellationToken ct)
    {
        await using var conn = _db.CreateConnection();
        var fromGodown = await ScalarString(conn, null, """
            SELECT TOP 1 fromwarehouse FROM plantmaster
            WHERE companyname = @c AND plantname = 'Lamination' AND ISNULL(fromwarehouse, '') <> ''
            """, ct, ("@c", company));
        if (string.IsNullOrWhiteSpace(fromGodown)) fromGodown = "Raw Material Godown";
        return new { godown = fromGodown, items = await Stock(conn, company, fromGodown, ct) };
    }

    public async Task<List<object>> LoomRegisterAsync(
        string? company, DateTime from, DateTime to, string? username, bool viewAll, CancellationToken ct)
    {
        await using var conn = _db.CreateConnection();
        const string sql = """
            SELECT RecordLogid, CompanyName, Sysdate, MIN(Shift), MIN(UserName),
                   COUNT(DISTINCT LoomNo), COUNT(*), SUM(NetWt), SUM(Metre)
            FROM MISLOOMProductionEntryNew WITH (NOLOCK)
            WHERE Sysdate >= @from AND Sysdate < @toExclusive
              AND ISNULL(RecordLogid, 0) <> 0
              AND (@company IS NULL OR CompanyName = @company)
              AND (@viewAll = 1 OR UserName = @user)
            GROUP BY RecordLogid, CompanyName, Sysdate
            ORDER BY Sysdate DESC, RecordLogid DESC
            """;
        var rows = new List<object>();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@from", from.Date);
        cmd.Parameters.AddWithValue("@toExclusive", to.Date.AddDays(1));
        cmd.Parameters.AddWithValue("@company", string.IsNullOrWhiteSpace(company) ? DBNull.Value : company.Trim());
        cmd.Parameters.AddWithValue("@viewAll", viewAll ? 1 : 0);
        cmd.Parameters.AddWithValue("@user", (username ?? "").Trim());
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            rows.Add(new
            {
                recordLogId = reader.GetInt32(0),
                companyName = Str(reader, 1),
                entryDate = reader.GetDateTime(2).ToString("yyyy-MM-dd"),
                shift = Str(reader, 3),
                userName = Str(reader, 4),
                looms = reader.GetInt32(5),
                rolls = reader.GetInt32(6),
                netWt = Dec(reader, 7),
                metres = Dec(reader, 8),
            });
        return rows;
    }

    public async Task<List<object>> RecentLoomAsync(string company, DateTime onDate, CancellationToken ct)
    {
        await using var conn = _db.CreateConnection();
        const string sql = """
            SELECT RecordLogid, MIN(Shift), MIN(LoomNo), COUNT(*), SUM(NetWt)
            FROM MISLOOMProductionEntryNew WITH (NOLOCK)
            WHERE CompanyName = @c AND Sysdate = @d AND ISNULL(RecordLogid, 0) <> 0
            GROUP BY RecordLogid
            ORDER BY RecordLogid DESC
            """;
        var rows = new List<object>();
        await using (var cmd = new SqlCommand(sql, conn))
        {
            cmd.Parameters.AddWithValue("@c", company);
            cmd.Parameters.AddWithValue("@d", onDate.Date);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                rows.Add(new
                {
                    id = reader.GetInt32(0),
                    shift = Str(reader, 1),
                    loom = Convert.ToString(reader.GetValue(2)) ?? "",
                    rolls = reader.GetInt32(3),
                    net = Dec(reader, 4),
                });
        }
        await using (var waste = new SqlCommand("""
            SELECT RecordLogid, Consumption
            FROM ConsumptionMaster WITH (NOLOCK)
            WHERE Companyname = @c AND CAST([Date] AS date) = @d AND PlantName = 'Loom' AND ItemName = 'Wastage'
              AND ISNULL(RecordLogid, 0) <> 0
              AND RecordLogid NOT IN (
                  SELECT RecordLogid FROM MISLOOMProductionEntryNew
                  WHERE CompanyName = @c AND Sysdate = @d AND ISNULL(RecordLogid, 0) <> 0
              )
            ORDER BY RecordLogid DESC
            """, conn))
        {
            waste.Parameters.AddWithValue("@c", company);
            waste.Parameters.AddWithValue("@d", onDate.Date);
            await using var wasteReader = await waste.ExecuteReaderAsync(ct);
            while (await wasteReader.ReadAsync(ct))
                rows.Add(new
                {
                    id = Convert.ToInt32(wasteReader.GetValue(0)),
                    shift = "",
                    loom = "",
                    rolls = 0,
                    net = Dec(wasteReader, 1),
                });
        }
        return rows;
    }

    public async Task<List<object>> LoomEntryAsync(string company, int recordLogId, CancellationToken ct)
    {
        await using var conn = _db.CreateConnection();
        const string sql = """
            SELECT LoomNo, RollNo, Quality, Mesh, ReqGSM, Sector, Metre, GrossWt, TareWt, CoverWt, NetWt,
                   ActualGPM, ActualGSM, Remarks, Partyname, MarketingOrderno, WarpQty, WeftQty,
                   WarpBobbin, weftBobbin, FGItemCode
            FROM MISLOOMProductionEntryNew WITH (NOLOCK)
            WHERE CompanyName = @c AND RecordLogid = @id
            ORDER BY TransId
            """;
        var rows = new List<object>();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@c", company);
        cmd.Parameters.AddWithValue("@id", recordLogId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            rows.Add(new
            {
                loom = Convert.ToString(reader.GetValue(0)) ?? "",
                rollNo = Str(reader, 1),
                quality = Str(reader, 2),
                mesh = Str(reader, 3),
                gsm = Dec(reader, 4),
                sector = Str(reader, 5),
                metre = Dec(reader, 6),
                gross = Dec(reader, 7),
                tare = Dec(reader, 8),
                cover = Dec(reader, 9),
                net = Dec(reader, 10),
                gpm = Dec(reader, 11),
                actualGsm = Dec(reader, 12),
                remarks = Str(reader, 13),
                party = Str(reader, 14),
                order = Str(reader, 15),
                warpQty = Dec(reader, 16),
                weftQty = Dec(reader, 17),
                warpCode = Str(reader, 18),
                weftCode = Str(reader, 19),
                fg = Str(reader, 20),
            });
        return rows;
    }

    public async Task<object> SaveLoomAsync(LoomSaveRequest request, CancellationToken ct)
    {
        if (!LoomWip.Enabled)
            return await SaveLoomBobbinsAsync(request, ct);

        if (string.IsNullOrWhiteSpace(request.Company)) throw new ArgumentException("Choose a company.");
        var rolls = request.Rolls.Where(r => r.Net > 0).ToList();
        var wastage = Math.Round(request.WastageKg, 3);
        if (wastage < 0) throw new ArgumentException("Wastage cannot be negative.");
        if (rolls.Count == 0 && wastage <= 0) throw new ArgumentException("Enter at least one roll with a net weight, or the wastage produced.");
        if (rolls.Any(r => r.Metre <= 0)) throw new ArgumentException("Enter metre for every roll with a net weight.");
        if (rolls.Any(r => string.IsNullOrWhiteSpace(r.FgCode))) throw new ArgumentException("Select an FG code.");

        await using var conn = _db.CreateConnection();
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            await AssertDateOpen(conn, tx, request.Company, request.EntryDate, ct);
            var approved = await IsGodownApprover(conn, tx, request.Company, "Loom Godown", request.UserName, ct);
            var status = approved ? "Approved" : "Pending";
            var isUpdate = request.RecordLogId is > 0;
            // ERP save(false) numbers every roll fresh from RollNo(); save(true) keeps each row's roll no.
            if (!isUpdate)
                foreach (var roll in rolls) roll.RollNo = "";
            var kept = rolls.Where(r => !string.IsNullOrWhiteSpace(r.RollNo)).Select(r => r.RollNo.Trim()).ToList();
            if (kept.Count != kept.Distinct(StringComparer.OrdinalIgnoreCase).Count())
                throw new ArgumentException("The same roll no appears twice in this entry.");

            // Next index must be read before the entry's own rows are reversed, otherwise a roll added
            // while editing can be handed a roll no that is still kept on another row of this entry.
            var prefix = await NextRollPrefix(conn, tx, request.Company, "Loom", request.EntryDate, ct);
            var index = Math.Max(prefix.index, kept
                .Where(r => r.StartsWith(prefix.stem + "-", StringComparison.OrdinalIgnoreCase))
                .Select(IndexOf)
                .DefaultIfEmpty(0)
                .Max() + 1);

            var recordLogId = isUpdate
                ? request.RecordLogId!.Value
                : await SaveRecordLog(conn, tx, request.UserName, request.Company, "Loom Production Entry", ct);

            if (isUpdate)
                await ReverseLoom(conn, tx, request.Company, recordLogId, ct);

            await LoomWip.ConvertLooseTapeAsync(conn, tx, request.Company, request.EntryDate, ct);
            var wip = await LoomWip.OnHandAsync(conn, tx, request.Company, ct);
            var consumed = Math.Round(rolls.Sum(r => r.Net) + wastage, 3);
            foreach (var roll in rolls)
            {
                roll.WarpQty = roll.Net;
                roll.WeftQty = 0;
                roll.WarpCode = wip.Code;
                roll.WeftCode = wip.Code;
                roll.WarpName = wip.Name;
                roll.WeftName = wip.Name;
            }
            if (consumed > wip.Stock)
                throw new InvalidOperationException($"Consumption is above Loom Godown stock for {wip.Name}.");
            await GodownStockAsOf.EnsureCanIssueAsync(
                conn, tx, request.Company, "Loom Godown", wip.Code, consumed, request.EntryDate, ct, wip.Name, loomBobbins: true);

            var saved = new List<string>();
            foreach (var roll in rolls)
            {
                var rollNo = string.IsNullOrWhiteSpace(roll.RollNo) ? $"{prefix.stem}-{index:00000}" : roll.RollNo.Trim();
                var rollIndex = string.IsNullOrWhiteSpace(roll.RollNo) ? index : IndexOf(rollNo);
                await EnsureWarehouse(conn, tx, request.Company, RollMaterialGodown, roll.FgCode, ct);
                await Exec(conn, tx, """
                    INSERT INTO MISLOOMProductionEntryNew
                        (LoomNo, RollNo, Quality, Mesh, ReqGSM, Sector, Metre, GrossWt, TareWt, NetWt, ActualGPM, ActualGSM,
                         Remarks, CompanyName, Sysdate, UserName, Shift, RollIndex, Partyname, MarketingOrderno,
                         hodApprove, hodApprovedate, exciseApprove, exciseApprovedate, RecordLogid, CoverWt,
                         WarpQty, WeftQty, WarpBobbin, weftBobbin, FGItemCode)
                    VALUES
                        (@loom, @roll, @quality, @mesh, @gsm, @sector, @metre, @gross, @tare, @net, @gpm, @agsm,
                         @remarks, @c, @d, @user, @shift, @idx, @party, @ord,
                         @status, CASE WHEN @status = 'Approved' THEN CAST(GETDATE() AS date) ELSE NULL END,
                         'Pending', NULL, @log, @cover, @warpQty, @weftQty, @warp, @weft, @fg)
                    """, ct,
                    ("@loom", roll.LoomNo), ("@roll", rollNo), ("@quality", roll.Quality), ("@mesh", roll.Mesh),
                    ("@gsm", roll.Gsm), ("@sector", roll.Sector), ("@metre", roll.Metre), ("@gross", roll.Gross),
                    ("@tare", roll.Tare), ("@net", roll.Net), ("@gpm", roll.Gpm), ("@agsm", roll.ActualGsm),
                    ("@remarks", roll.Remarks), ("@c", request.Company), ("@d", request.EntryDate.Date),
                    ("@user", request.UserName ?? ""), ("@shift", request.Shift), ("@idx", rollIndex),
                    ("@party", roll.Party), ("@ord", roll.Order), ("@status", status), ("@log", recordLogId),
                    ("@cover", roll.Cover), ("@warpQty", roll.WarpQty), ("@weftQty", roll.WeftQty),
                    ("@warp", roll.WarpCode), ("@weft", roll.WeftCode), ("@fg", roll.FgCode));
                var transId = await ScalarInt(conn, tx, "SELECT MAX(transid) FROM MISLOOMProductionEntryNew", ct);
                await Journal(conn, tx, transId, request.EntryDate, request.Company, "Production", roll.FgCode, roll.Net, recordLogId, roll.FgCode, rollNo, "Loom", ct);
                await Journal(conn, tx, transId, request.EntryDate, request.Company, "Consumption", "Loom WIP", roll.Net, recordLogId, roll.WarpCode, "..", "Loom", ct);
                await Exec(conn, tx, """
                    UPDATE warehouse SET StkInHand = ROUND(StkInHand + @qty, 2)
                    WHERE CompanyName = @c AND WarehouseName = @w AND ItemCode = @code
                    """, ct, ("@qty", roll.Net), ("@c", request.Company), ("@w", RollMaterialGodown), ("@code", roll.FgCode));
                // The roll is on the transfer ledger as moved off the loom, so the roll and
                // despatch screens find it in Roll Material Godown without a manual transfer.
                await Exec(conn, tx, """
                    INSERT INTO Prod_RMD_InOut
                        (vCompanyName, iQty, vFromGodown, vToGodown, vItemCode, vItemName, dSysdate, iActualGSM, iMeter,
                         vUserName, vType, vCategory, vRollType, vStatus, fPendingQty, FGITEMCODE)
                    VALUES (@c, ROUND(@net, 2), 'Loom Godown', @w, @roll, @quality, @d, @gsm, ROUND(@metre, 2),
                         @user, 'Loom', 'IN', 'UnLaminated', 'Approved', ROUND(@net, 2), @fg)
                    """, ct,
                    ("@c", request.Company), ("@net", roll.Net), ("@w", RollMaterialGodown), ("@roll", rollNo),
                    ("@quality", roll.Quality), ("@d", request.EntryDate.Date), ("@gsm", (double)roll.Gsm),
                    ("@metre", roll.Metre), ("@user", request.UserName ?? ""), ("@fg", roll.FgCode));
                if (string.IsNullOrWhiteSpace(roll.RollNo)) index++;
                saved.Add(rollNo);
            }

            var groupNo = await ScalarDecimal(conn, tx, "SELECT ISNULL(MAX(fGroupNo) + 1, 2000) FROM Prod_ConsumptionMaster_Bifercation", ct);
            await Exec(conn, tx, """
                INSERT INTO Prod_ConsumptionMaster_Bifercation
                    (dsysDate, vItemBiferacation, vItemCode, vItemName, fConsumption, fGroupNo, vPlantName, vCompanyName, vUserName, fRateConsumption, fRateProduction, RecordLogid)
                VALUES (@d, @name, @code, 'BOBIN', @qty, @grp, 'LOOM', @c, @user, 0, 0, @log)
                """, ct,
                ("@d", request.EntryDate.Date), ("@name", wip.Name), ("@code", wip.Code), ("@qty", consumed),
                ("@grp", groupNo), ("@c", request.Company), ("@user", request.UserName ?? ""), ("@log", recordLogId));
            if (await ExecRows(conn, tx, """
                UPDATE warehouse SET StkInHand = ROUND(StkInHand - @qty, 2)
                WHERE CompanyName = @c AND WarehouseName = 'Loom Godown' AND ItemCode = @code
                  AND ROUND(StkInHand - @qty, 2) >= -0.0005
                """, ct, ("@qty", consumed), ("@c", request.Company), ("@code", wip.Code)) != 1)
                throw new InvalidOperationException($"{wip.Name} in Loom Godown does not have enough stock for this entry.");
            await Exec(conn, tx, """
                INSERT INTO ConsumptionMaster (ItemName, Consumption, GroupNo, Date, PlantName, Companyname, Username, RecordLogid)
                VALUES ('Bobin', @net, @grp, @d, 'Loom', @c, @user, @log)
                """, ct,
                ("@net", rolls.Sum(r => r.Net) + wastage), ("@grp", groupNo), ("@d", request.EntryDate.Date),
                ("@c", request.Company), ("@user", request.UserName ?? ""), ("@log", recordLogId));

            if (wastage > 0)
            {
                await Exec(conn, tx, """
                    INSERT INTO WarehouseStoreoutwards (itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
                    VALUES (@code, @name, @qty, 0, @d, @c, 'Loom Godown', 'Loom')
                    """, ct,
                    ("@code", wip.Code), ("@name", wip.Name), ("@qty", wastage),
                    ("@d", request.EntryDate.Date), ("@c", request.Company));
                var waste = await PostPlantWastageAsync(conn, tx, request.Company, "Loom", wastage, request.EntryDate, ct);
                await Exec(conn, tx, """
                    INSERT INTO ConsumptionMaster (ItemName, Consumption, GroupNo, Date, PlantName, Companyname, Username, RecordLogid)
                    VALUES ('Wastage', @qty, @grp, @d, 'Loom', @c, @user, @log)
                    """, ct,
                    ("@qty", wastage), ("@grp", groupNo), ("@d", request.EntryDate.Date),
                    ("@c", request.Company), ("@user", request.UserName ?? ""), ("@log", recordLogId));
                await Journal(conn, tx, recordLogId, request.EntryDate, request.Company, "Production", waste.name, wastage, recordLogId, waste.code, "..", "Loom", ct);
            }

            await tx.CommitAsync(ct);
            return new { recordLogId, rollNos = saved, wastage };
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task DeleteLoomAsync(ProductionDeleteRequest request, CancellationToken ct)
    {
        await using var conn = _db.CreateConnection();
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            if (LoomWip.Enabled)
                await ReverseLoom(conn, tx, request.Company, request.Id, ct);
            else
                await ReverseLoomBobbins(conn, tx, request.Company, request.Id, ct);
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<object> GetNeedleSetupAsync(string company, DateTime onDate, CancellationToken ct)
    {
        await using var conn = _db.CreateConnection();
        var fgItems = new List<object>();
        await using (var cmd = new SqlCommand("""
            SELECT DISTINCT ItemCode, ItemName
            FROM item
            WHERE CompanyName = @c
              AND Todate IS NULL
              AND MISCATEGORY = 'SF'
              AND ISNULL(MISGRUPITEM, '') = 'PP Webbing'
              AND ItemName NOT LIKE '%CUTPC%'
            ORDER BY ItemName
            """, conn))
        {
            cmd.Parameters.AddWithValue("@c", company);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                fgItems.Add(new { code = Str(reader, 0), name = Str(reader, 1) });
        }
        var next = await NextRollPrefix(conn, null, company, "NeedleLoom", onDate, ct);
        return new { fgItems, nextRollNo = $"{next.stem}-{next.index:00000}" };
    }

    public async Task<object> SaveNeedleAsync(NeedleSaveRequest request, CancellationToken ct)
    {
        if (!LoomWip.Enabled)
            return await SaveNeedleRollsAsync(request, ct);

        if (string.IsNullOrWhiteSpace(request.Company)) throw new ArgumentException("Choose a company.");
        var rolls = request.Rolls.Where(r => r.Net > 0).ToList();
        var wastage = Math.Round(request.WastageKg, 3);
        if (wastage < 0) throw new ArgumentException("Wastage cannot be negative.");
        if (rolls.Count == 0 && wastage <= 0) throw new ArgumentException("Enter at least one roll with a net weight, or the wastage produced.");
        if (rolls.Any(r => string.IsNullOrWhiteSpace(r.FgCode))) throw new ArgumentException("Select an FG code.");

        await using var conn = _db.CreateConnection();
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            await AssertDateOpen(conn, tx, request.Company, request.EntryDate, ct);
            await LoomWip.ConvertLooseTapeAsync(conn, tx, request.Company, request.EntryDate, ct);
            var tape = await LoomTapeAsync(conn, tx, request.Company, ct);
            var needed = rolls.Sum(r => r.Net) + wastage;
            if (tape.stock < needed)
                throw new InvalidOperationException($"Not enough {tape.name} in Loom Godown. On hand {tape.stock:0.00}, rolls and wastage need {needed:0.00}.");
            if (rolls.All(r => r.TransId is not > 0))
                await GodownStockAsOf.EnsureCanIssueAsync(
                    conn, tx, request.Company, "Loom Godown", tape.code, needed, request.EntryDate, ct, tape.name);
            var approved = await IsGodownApprover(conn, tx, request.Company, "Needle Loom Godown", request.UserName, ct);
            var status = approved ? "Approved" : "Pending";
            var prefix = await NextRollPrefix(conn, tx, request.Company, "NeedleLoom", request.EntryDate, ct);
            var index = prefix.index;
            var saved = new List<object>();
            if (rolls.Count == 0)
            {
                var wasteItem = await PlantWastageItemAsync(conn, tx, request.Company, NeedleTapeDestination, ct);
                await Exec(conn, tx, """
                    INSERT INTO misneedleloomproductionentry
                        (RollNo, Size, ReqGPM, Color, Marking, Quality, NetWt, Remarks, CompanyName, Sysdate, Shift, RollIndex,
                         LoomNo, PartyName, MarketingOrdNo, HODApprove, HODApproveDate, ExiceApprove, ExiceApproveDate, RollType, UserName, FGITEMCODE, IsCons)
                    VALUES
                        ('Wastage', 0, 0, '', '', @quality, 0, 'Wastage only', @c, @d, @shift, 0,
                         0, '', '', @status, CASE WHEN @status = 'Approved' THEN CAST(GETDATE() AS date) ELSE NULL END,
                         'Pending', NULL, 'Wastage', @user, @fg, 1)
                    """, ct,
                    ("@quality", wasteItem.name), ("@c", request.Company), ("@d", request.EntryDate.Date),
                    ("@shift", request.Shift), ("@status", status), ("@user", request.UserName ?? ""), ("@fg", wasteItem.code));
                var transId = await ScalarInt(conn, tx, "SELECT MAX(transid) FROM misneedleloomproductionentry", ct);
                await ConsumeLoomTapeAsync(conn, tx, request, wastage, "Wastage", transId, ct);
                var waste = await PostPlantWastageAsync(conn, tx, request.Company, NeedleTapeDestination, wastage, request.EntryDate, ct);
                await Exec(conn, tx, """
                    INSERT INTO ConsumptionMaster (ItemName, Consumption, GroupNo, Date, PlantName, Companyname, Username)
                    VALUES ('Bobin', @qty, @grp, @d, 'Needle Loom', @c, @user)
                    """, ct,
                    ("@qty", wastage), ("@grp", transId), ("@d", request.EntryDate.Date),
                    ("@c", request.Company), ("@user", request.UserName ?? ""));
                await Exec(conn, tx, """
                    INSERT INTO ConsumptionMaster (ItemName, Consumption, GroupNo, Date, PlantName, Companyname, Username)
                    VALUES ('Wastage', @qty, @grp, @d, 'Needle Loom', @c, @user)
                    """, ct,
                    ("@qty", wastage), ("@grp", transId), ("@d", request.EntryDate.Date),
                    ("@c", request.Company), ("@user", request.UserName ?? ""));
                await Journal(conn, tx, transId, request.EntryDate, request.Company, "Production", waste.name, wastage, transId, waste.code, "Wastage", "NLoom", ct);
                saved.Add(new { transId, rollNo = "Wastage" });
                await tx.CommitAsync(ct);
                return new { rolls = saved, net = 0m, wastage };
            }
            foreach (var roll in rolls)
            {
                if (roll.TransId is > 0)
                    await DeleteNeedleRow(conn, tx, request, roll.TransId.Value, ct);
                var rollNo = string.IsNullOrWhiteSpace(roll.RollNo) ? $"{prefix.stem}-{index:00000}" : roll.RollNo.Trim();
                var rollIndex = string.IsNullOrWhiteSpace(roll.RollNo) ? index : IndexOf(rollNo);
                await EnsureWarehouse(conn, tx, request.Company, "Roll Material Godown", roll.FgCode, ct);
                await Exec(conn, tx, """
                    INSERT INTO misneedleloomproductionentry
                        (RollNo, Size, ReqGPM, Color, Marking, Quality, NetWt, Remarks, CompanyName, Sysdate, Shift, RollIndex,
                         LoomNo, PartyName, MarketingOrdNo, HODApprove, HODApproveDate, ExiceApprove, ExiceApproveDate, RollType, UserName, FGITEMCODE, IsCons)
                    VALUES
                        (@roll, @size, @gpm, @colour, @marking, @quality, @net, @remarks, @c, @d, @shift, @idx,
                         @loom, @party, @ord, @status, CASE WHEN @status = 'Approved' THEN CAST(GETDATE() AS date) ELSE NULL END,
                         'Pending', NULL, @type, @user, @fg, 1)
                    """, ct,
                    ("@roll", rollNo), ("@size", roll.Size), ("@gpm", roll.ReqGpm), ("@colour", roll.Colour),
                    ("@marking", roll.Marking), ("@quality", roll.Quality), ("@net", roll.Net), ("@remarks", string.IsNullOrWhiteSpace(roll.Remarks) ? "." : roll.Remarks),
                    ("@c", request.Company), ("@d", request.EntryDate.Date), ("@shift", request.Shift), ("@idx", rollIndex),
                    ("@loom", roll.LoomNo), ("@party", roll.Party), ("@ord", roll.Order), ("@status", status),
                    ("@type", string.IsNullOrWhiteSpace(roll.RollType) ? "PP Webbing & Tie" : roll.RollType),
                    ("@user", request.UserName ?? ""), ("@fg", roll.FgCode));
                var transId = await ScalarInt(conn, tx, "SELECT MAX(transid) FROM misneedleloomproductionentry", ct);
                var fgName = await ScalarString(conn, tx, "SELECT TOP 1 ItemName FROM item WHERE ItemCode = @code AND CompanyName = @c", ct, ("@code", roll.FgCode), ("@c", request.Company));
                await Journal(conn, tx, transId, request.EntryDate, request.Company, "Production", string.IsNullOrWhiteSpace(fgName) ? roll.FgCode : fgName, roll.Net, transId, roll.FgCode, rollNo, "NLoom", ct);
                await Exec(conn, tx, """
                    UPDATE warehouse SET StkInHand = ROUND(StkInHand + @qty, 2)
                    WHERE CompanyName = @c AND WarehouseName = 'Roll Material Godown' AND ItemCode = @code
                    """, ct, ("@qty", roll.Net), ("@c", request.Company), ("@code", roll.FgCode));
                await Exec(conn, tx, """
                    IF NOT EXISTS (
                        SELECT 1 FROM Prod_RMD_InOut
                        WHERE vCompanyName = @c AND vItemCode = @roll AND vType = 'NeedleLoom'
                    )
                    INSERT INTO Prod_RMD_InOut
                        (vCompanyName, iQty, vFromGodown, vToGodown, vItemCode, vItemName, dSysdate,
                         vUserName, vType, vCategory, vStatus, fPendingQty, FGITEMCODE)
                    VALUES (@c, ROUND(@net, 2), 'NeedleLoom Godown', 'Roll Material Godown', @roll, @quality, @d,
                         @user, 'NeedleLoom', 'IN', 'Approved', ROUND(@net, 2), @fg)
                    """, ct,
                    ("@c", request.Company), ("@net", roll.Net), ("@roll", rollNo),
                    ("@quality", roll.Quality ?? ""), ("@d", request.EntryDate.Date),
                    ("@user", request.UserName ?? ""), ("@fg", roll.FgCode));
                await ConsumeLoomTapeAsync(conn, tx, request, roll.Net, rollNo, transId, ct);
                var rollWastage = saved.Count == 0 ? wastage : 0m;
                await Exec(conn, tx, """
                    INSERT INTO ConsumptionMaster (ItemName, Consumption, GroupNo, Date, PlantName, Companyname, Username)
                    VALUES ('Bobin', @qty, @grp, @d, 'Needle Loom', @c, @user)
                    """, ct,
                    ("@qty", roll.Net + rollWastage), ("@grp", transId), ("@d", request.EntryDate.Date),
                    ("@c", request.Company), ("@user", request.UserName ?? ""));
                if (rollWastage > 0)
                {
                    await ConsumeLoomTapeAsync(conn, tx, request, rollWastage, rollNo, transId, ct);
                    var waste = await PostPlantWastageAsync(conn, tx, request.Company, NeedleTapeDestination, rollWastage, request.EntryDate, ct);
                    await Exec(conn, tx, """
                        INSERT INTO ConsumptionMaster (ItemName, Consumption, GroupNo, Date, PlantName, Companyname, Username)
                        VALUES ('Wastage', @qty, @grp, @d, 'Needle Loom', @c, @user)
                        """, ct,
                        ("@qty", rollWastage), ("@grp", transId), ("@d", request.EntryDate.Date),
                        ("@c", request.Company), ("@user", request.UserName ?? ""));
                    await Journal(conn, tx, transId, request.EntryDate, request.Company, "Production", waste.name, rollWastage, transId, waste.code, rollNo, "NLoom", ct);
                }
                saved.Add(new { transId, rollNo });
                if (string.IsNullOrWhiteSpace(roll.RollNo)) index++;
            }
            await tx.CommitAsync(ct);
            return new { rolls = saved, net = rolls.Sum(r => r.Net), wastage };
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task DeleteNeedleAsync(ProductionDeleteRequest request, CancellationToken ct)
    {
        await using var conn = _db.CreateConnection();
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            var found = await ScalarInt(conn, tx, "SELECT COUNT(*) FROM misneedleloomproductionentry WHERE TRANSID = @id AND CompanyName = @c", ct, ("@id", request.Id), ("@c", request.Company));
            if (!LoomWip.Enabled)
            {
                if (found == 0) throw new InvalidOperationException("Needle loom roll was not found.");
                await DeleteNeedleBobbinRow(conn, tx, new NeedleSaveRequest { Company = request.Company, UserName = request.UserName, EntryDate = request.EntryDate }, request.Id, ct);
            }
            else if (found > 0)
                await DeleteNeedleRow(conn, tx, new NeedleSaveRequest { Company = request.Company, UserName = request.UserName, EntryDate = request.EntryDate }, request.Id, ct);
            else
                await ReverseNeedleWastageOnly(conn, tx, request, ct);
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<List<object>> RecentNeedleAsync(string company, DateTime onDate, CancellationToken ct)
    {
        await using var conn = _db.CreateConnection();
        const string sql = """
            SELECT TRANSID, Shift, RollNo,
                   CASE WHEN RollNo = 'Wastage' THEN ISNULL((
                       SELECT SUM(Consumption) FROM ConsumptionMaster
                       WHERE Companyname = @c AND GroupNo = misneedleloomproductionentry.TRANSID
                         AND PlantName = 'Needle Loom' AND ItemName = 'Wastage'
                   ), 0) ELSE NetWt END,
                   LoomNo
            FROM misneedleloomproductionentry WITH (NOLOCK)
            WHERE CompanyName = @c AND Sysdate = @d
            ORDER BY TRANSID DESC
            """;
        var rows = new List<object>();
        await using (var cmd = new SqlCommand(sql, conn))
        {
            cmd.Parameters.AddWithValue("@c", company);
            cmd.Parameters.AddWithValue("@d", onDate.Date);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                rows.Add(new { id = reader.GetInt32(0), shift = Str(reader, 1), rollNo = Str(reader, 2), net = Dec(reader, 3), loom = Convert.ToString(reader.GetValue(4)) ?? "" });
        }
        await using (var waste = new SqlCommand("""
            SELECT GroupNo, Consumption
            FROM ConsumptionMaster WITH (NOLOCK)
            WHERE Companyname = @c AND CAST([Date] AS date) = @d AND PlantName = 'Needle Loom' AND ItemName = 'Wastage'
              AND GroupNo NOT IN (SELECT TRANSID FROM misneedleloomproductionentry WHERE CompanyName = @c AND Sysdate = @d)
            ORDER BY GroupNo DESC
            """, conn))
        {
            waste.Parameters.AddWithValue("@c", company);
            waste.Parameters.AddWithValue("@d", onDate.Date);
            await using var reader = await waste.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                rows.Add(new { id = Convert.ToInt32(reader.GetValue(0)), shift = "", rollNo = "Wastage", net = Dec(reader, 1), loom = "" });
        }
        return rows;
    }

    public async Task<object> SaveLaminationAsync(LaminationSaveRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Company)) throw new ArgumentException("Choose a company.");
        var rolls = request.Rolls.Where(r => r.LamNet > 0).ToList();
        var wastesPreview = new[] { request.Wastage, request.FabricTrim, request.FabricWaste, request.LumpsWastage };
        if (rolls.Count == 0 && wastesPreview.Sum() <= 0) throw new ArgumentException("Tick at least one roll and enter the laminated net weight, or enter the wastage produced.");
        if (rolls.Any(r => string.IsNullOrWhiteSpace(r.LamCode))) throw new ArgumentException("A ticked roll needs an FG LAM code.");
        if (rolls.Any(r => string.IsNullOrWhiteSpace(r.LamRoll))) throw new ArgumentException("A ticked roll needs a laminated roll number.");
        if (rolls.Any(r => r.LamGross - r.LamTare < r.SourceNet))
            throw new ArgumentException("A laminated roll cannot weigh less than its fabric.");
        var materials = request.Materials
            .Where(m => !string.IsNullOrWhiteSpace(m.ItemCode) && m.Qty > 0)
            .GroupBy(m => m.ItemCode.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => (code: g.Key, qty: Math.Round(g.Sum(m => m.Qty), 3)))
            .ToList();
        if (request.Materials.Any(m => m.Qty < 0)) throw new ArgumentException("Material quantity cannot be negative.");
        var wastes = new[] { request.Wastage, request.FabricTrim, request.FabricWaste, request.LumpsWastage };
        if (wastes.Any(w => w < 0)) throw new ArgumentException("Wastage cannot be negative.");
        var waste = Math.Round(wastes.Sum(), 3);
        var coating = Math.Round(rolls.Sum(r => r.LamGross - r.LamTare - r.SourceNet), 3);
        var used = Math.Round(materials.Sum(m => m.qty), 3);
        if (materials.Count == 0)
            throw new ArgumentException($"Enter the material used. The coating is {coating:0.###} kg, plus wastage {waste:0.###} kg.");
        if (Math.Round(used, 2) != Math.Round(coating + waste, 2))
            throw new ArgumentException($"Material used is {used:0.###} kg. It must equal the coating {coating:0.###} kg plus wastage {waste:0.###} kg, which is {coating + waste:0.###} kg.");

        await using var conn = _db.CreateConnection();
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            await AssertDateOpen(conn, tx, request.Company, request.EntryDate, ct);
            var approved = await IsGodownApprover(conn, tx, request.Company, "Lamination Godown", request.UserName, ct);
            var status = approved ? "Approved" : "Pending";
            foreach (var source in rolls.GroupBy(r => r.UlCode.Trim(), StringComparer.OrdinalIgnoreCase))
            {
                var onHand = await ScalarDecimal(conn, tx, """
                    SELECT ROUND(ISNULL(SUM(StkInHand), 0), 2) FROM warehouse WITH (UPDLOCK, HOLDLOCK)
                    WHERE CompanyName = @c AND WarehouseName = 'Lamination Godown' AND ItemCode = @code
                    """, ct, ("@c", request.Company), ("@code", source.Key));
                var need = source.Sum(r => r.SourceNet);
                if (Math.Round(need, 2) > onHand)
                    throw new InvalidOperationException($"Only {onHand:0.##} kg of {source.Key} is in Lamination Godown. The rolls need {need:0.##} kg. Move the rolls to Lamination Godown first.");
                await GodownStockAsOf.EnsureCanIssueAsync(
                    conn, tx, request.Company, "Lamination Godown", source.Key, need, request.EntryDate, ct, source.Key);
            }
            var fromGodown = await ScalarString(conn, tx, """
                SELECT TOP 1 fromwarehouse FROM plantmaster
                WHERE companyname = @c AND plantname = 'Lamination' AND ISNULL(fromwarehouse, '') <> ''
                """, ct, ("@c", request.Company));
            if (string.IsNullOrWhiteSpace(fromGodown)) fromGodown = "Raw Material Godown";
            var materialRows = new List<(string code, string name, string subGroup, decimal qty)>();
            foreach (var m in materials)
            {
                string name = "", subGroup = "";
                decimal stock = 0;
                await using (var cmd = new SqlCommand("""
                    SELECT TOP 1 ItemName, ISNULL(SubGroupName, ''), ROUND(ISNULL(StkInHand, 0), 3)
                    FROM warehouse WITH (UPDLOCK, HOLDLOCK)
                    WHERE CompanyName = @c AND WarehouseName = @w AND ItemCode = @code
                    """, conn, tx))
                {
                    cmd.Parameters.AddWithValue("@c", request.Company);
                    cmd.Parameters.AddWithValue("@w", fromGodown);
                    cmd.Parameters.AddWithValue("@code", m.code);
                    await using var reader = await cmd.ExecuteReaderAsync(ct);
                    if (await reader.ReadAsync(ct))
                    {
                        name = Str(reader, 0);
                        subGroup = Str(reader, 1);
                        stock = Dec(reader, 2);
                    }
                }
                if (name.Length == 0)
                    throw new InvalidOperationException($"{m.code} is not in {fromGodown}.");
                if (stock < m.qty)
                    throw new InvalidOperationException($"Not enough {name} in {fromGodown}. On hand {stock:0.##}, entered {m.qty:0.##}.");
                await GodownStockAsOf.EnsureCanIssueAsync(
                    conn, tx, request.Company, fromGodown, m.code, m.qty, request.EntryDate, ct, name);
                materialRows.Add((m.code, name, subGroup, m.qty));
            }
            var index = await ScalarInt(conn, tx, "SELECT ISNULL(MAX(RollIndex), 0) FROM MISLaminationEntry WHERE Companyname = @c", ct, ("@c", request.Company));
            var saved = new List<object>();
            foreach (var roll in rolls)
            {
                index++;
                await EnsureWarehouse(conn, tx, request.Company, "Lamination Godown", roll.UlCode, ct);
                await EnsureWarehouse(conn, tx, request.Company, "Lamination Godown", roll.LamCode, ct);
                var lamNet = roll.LamGross - roll.LamTare;
                await Exec(conn, tx, """
                    INSERT INTO MISLaminationEntry
                        (URollNo, UMetre, UGrossWt, UTareWt, UNetWt, RollNo, Metre, GrossWt, TareWT, NetWt, ActualGPM, ActualGSM,
                         Remarks, Companyname, Sysdate, shift, Username, Size, GSM, Quality, color, Category, Sector, RollIndex,
                         HodApprove, HodApprovedate, ExciseApprove, ExciseApprovedate, vInternalRoll, FGItemCode, FGLAMCode, IsCons)
                    VALUES
                        (@uRoll, @uMetre, @uGross, @uTare, @uNet, @roll, @metre, @gross, @tare, @net, @gpm, @gsm,
                         @remarks, @c, @d, @shift, @user, @size, @lamGsm, @quality, @colour, @category, @sector, @idx,
                         @status, CASE WHEN @status = 'Approved' THEN CAST(GETDATE() AS date) ELSE NULL END,
                         'Pending', NULL, @internal, @ul, @lam, 1)
                    """, ct,
                    ("@uRoll", roll.SourceRoll), ("@uMetre", roll.SourceMetre), ("@uGross", roll.SourceGross), ("@uTare", roll.SourceTare), ("@uNet", roll.SourceNet),
                    ("@roll", roll.LamRoll), ("@metre", roll.LamMetre), ("@gross", roll.LamGross), ("@tare", roll.LamTare), ("@net", lamNet),
                    ("@gpm", roll.ActualGpm), ("@gsm", roll.ActualGsm), ("@remarks", roll.Remarks), ("@c", request.Company), ("@d", request.EntryDate.Date),
                    ("@shift", request.Shift), ("@user", request.UserName ?? ""), ("@size", roll.LamSize), ("@lamGsm", roll.LamGsm),
                    ("@quality", roll.Quality), ("@colour", roll.Colour), ("@category", roll.Category), ("@sector", roll.Sector), ("@idx", index),
                    ("@status", status), ("@internal", roll.InternalRoll), ("@ul", roll.UlCode), ("@lam", roll.LamCode));
                var transId = await ScalarInt(conn, tx, "SELECT MAX(transid) FROM MISLaminationEntry", ct);
                await Journal(conn, tx, transId, request.EntryDate, request.Company, "Consumption", roll.UlCode, roll.SourceNet, transId, roll.UlCode, roll.SourceRoll, "Lamination", ct);
                await Journal(conn, tx, transId, request.EntryDate, request.Company, "Production", roll.LamCode, lamNet, transId, roll.LamCode, roll.LamRoll, "Lamination", ct);
                if (await ExecRows(conn, tx, """
                    UPDATE warehouse SET StkInHand = ROUND(StkInHand - @qty, 2)
                    WHERE CompanyName = @c AND WarehouseName = 'Lamination Godown' AND ItemCode = @code
                      AND ROUND(StkInHand - @qty, 2) >= -0.0005
                    """, ct, ("@qty", roll.SourceNet), ("@c", request.Company), ("@code", roll.UlCode)) != 1)
                    throw new InvalidOperationException($"{roll.UlCode} in Lamination Godown does not have enough stock for this entry.");
                await Exec(conn, tx, """
                    UPDATE warehouse SET StkInHand = ROUND(StkInHand + @qty, 2)
                    WHERE CompanyName = @c AND WarehouseName = 'Lamination Godown' AND ItemCode = @code
                    """, ct, ("@qty", lamNet), ("@c", request.Company), ("@code", roll.LamCode));
                saved.Add(new { transId, rollNo = roll.LamRoll });
            }

            var group = await ScalarInt(conn, tx, "SELECT ISNULL(MAX(GroupSrNo), 0) + 1 FROM TapePlantConsumption WITH (UPDLOCK, HOLDLOCK)", ct);
            var product = rolls.Count > 0
                ? await ScalarString(conn, tx, "SELECT TOP 1 ItemName FROM item WHERE CompanyName = @c AND ItemCode = @code", ct,
                    ("@c", request.Company), ("@code", rolls[0].LamCode))
                : (await PlantWastageItemAsync(conn, tx, request.Company, "Lamination", ct)).name;
            var first = true;
            foreach (var m in materialRows)
            {
                var updated = await ExecRows(conn, tx, """
                    UPDATE warehouse SET StkInHand = ROUND(StkInHand - @qty, 3)
                    WHERE CompanyName = @c AND WarehouseName = @w AND ItemCode = @code
                      AND ROUND(StkInHand - @qty, 3) >= -0.0005
                    """, ct, ("@qty", m.qty), ("@c", request.Company), ("@w", fromGodown), ("@code", m.code));
                if (updated != 1)
                    throw new InvalidOperationException($"{m.name} in {fromGodown} does not have enough stock for this entry.");
                await Exec(conn, tx, """
                    INSERT INTO WarehouseStoreoutwards (itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
                    VALUES (@code, @name, @qty, 0, @d, @c, @w, 'Lamination')
                    """, ct,
                    ("@code", m.code), ("@name", m.name), ("@qty", m.qty), ("@d", request.EntryDate.Date),
                    ("@c", request.Company), ("@w", fromGodown));
                await Exec(conn, tx, """
                    INSERT INTO TapePlantConsumption (
                      sysDate, PlantName, PlantSubName, PlantItemName, Quality, Grade, Shift, Sector, Qty, Wastage,
                      GroupSrNo, companyname, hodapprove, exciseapprove, exciseapproveDate, itemcode, ProductionType,
                      fTrimWastage, fSweepingWastage, fTapeLumpsWastage, fTapeOthersWastage,
                      RateConsumption, RateWastage, RateProduction, fFabricTrim, fFabricwaste, fNewLumpsWs)
                    VALUES (
                      @d, 'Lamination', '', @product, @quality, @grade, @shift, '', @qty, @waste,
                      @group, @c, @status, 'Approved', CAST(GETDATE() AS date), @code, 'Production',
                      0, 0, 0, 0, 0, 15, 0, @ftrim, @fwaste, @flumps)
                    """, ct,
                    ("@d", request.EntryDate.Date), ("@product", product), ("@quality", m.subGroup), ("@grade", m.name),
                    ("@shift", request.Shift), ("@qty", m.qty), ("@waste", first ? request.Wastage : 0m), ("@group", group),
                    ("@c", request.Company), ("@status", status), ("@code", m.code),
                    ("@ftrim", first ? request.FabricTrim : 0m), ("@fwaste", first ? request.FabricWaste : 0m),
                    ("@flumps", first ? request.LumpsWastage : 0m));
                await Journal(conn, tx, group, request.EntryDate, request.Company, "Consumption", m.name, m.qty, group, m.code, "..", "Lamination", ct);
                first = false;
            }
            if (waste > 0)
            {
                var item = await PostPlantWastageAsync(conn, tx, request.Company, "Lamination", waste, request.EntryDate, ct);
                await Journal(conn, tx, group, request.EntryDate, request.Company, "Production", item.name, waste, group, item.code, "..", "Lamination", ct);
            }

            await tx.CommitAsync(ct);
            return new
            {
                rolls = saved,
                source = rolls.Sum(r => r.SourceNet),
                laminated = rolls.Sum(r => r.LamGross - r.LamTare),
                material = used,
                wastage = waste,
            };
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<List<object>> CuttingRegisterAsync(
        string? company, DateTime from, DateTime to, string? username, bool viewAll, CancellationToken ct)
    {
        await using var conn = _db.CreateConnection();
        const string sql = """
            SELECT companyname, sysdate, Shift, BuyerName, PONO,
                   COUNT(*), SUM(Netwt), SUM(CutPcs), SUM(WastageInKG)
            FROM CuttingEntry WITH (NOLOCK)
            WHERE sysdate >= @from AND sysdate < @toExclusive
              AND (@company IS NULL OR companyname = @company)
              AND (@viewAll = 1 OR Remarks LIKE @userTag)
            GROUP BY companyname, sysdate, Shift, BuyerName, PONO
            ORDER BY sysdate DESC, PONO
            """;
        var rows = new List<object>();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@from", from.Date);
        cmd.Parameters.AddWithValue("@toExclusive", to.Date.AddDays(1));
        cmd.Parameters.AddWithValue("@company", string.IsNullOrWhiteSpace(company) ? DBNull.Value : company.Trim());
        cmd.Parameters.AddWithValue("@viewAll", viewAll ? 1 : 0);
        var userKey = (username ?? "").Trim();
        cmd.Parameters.AddWithValue("@userTag", viewAll || string.IsNullOrEmpty(userKey) ? "%" : $"Portal:{userKey}|%");
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            rows.Add(new
            {
                companyName = Str(reader, 0),
                entryDate = reader.GetDateTime(1).ToString("yyyy-MM-dd"),
                shift = Str(reader, 2),
                buyerName = Str(reader, 3),
                poNo = Str(reader, 4),
                rolls = reader.GetInt32(5),
                netWt = Dec(reader, 6),
                cutPcs = Dec(reader, 7),
                wastageKg = Dec(reader, 8),
            });
        return rows;
    }

    public async Task<List<object>> RecentCuttingAsync(string company, DateTime onDate, CancellationToken ct)
    {
        await using var conn = _db.CreateConnection();
        const string sql = """
            SELECT transid, Shift, RollNo, Netwt, CutPcs, UseFor, BuyerName, PONO
            FROM CuttingEntry WITH (NOLOCK)
            WHERE companyname = @c AND sysdate = @d
            ORDER BY transid DESC
            """;
        var rows = new List<object>();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@c", company);
        cmd.Parameters.AddWithValue("@d", onDate.Date);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            rows.Add(new
            {
                id = reader.GetInt32(0),
                shift = Str(reader, 1),
                rollNo = Str(reader, 2),
                netWt = Dec(reader, 3),
                cutPcs = Dec(reader, 4),
                useFor = Str(reader, 5),
                buyerName = Str(reader, 6),
                poNo = Str(reader, 7),
            });
        return rows;
    }

    public async Task<List<object>> CuttingRollsAsync(
        string company, string warehouse, string rollType, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(company)) throw new ArgumentException("Choose a company.");
        var wh = string.IsNullOrWhiteSpace(warehouse) ? "Cutting Godown" : warehouse.Trim();
        var status = string.IsNullOrWhiteSpace(rollType) ? "Loom" : rollType.Trim();
        await using var conn = _db.CreateConnection();
        const string sql = """
            SELECT Partyname, MarketingOrderno, RollNO, PartyRollNo, LamRollNo, Quality, OrderWt, ReqGSm,
                   Netwt, Quantity, Category, Metre, Remarks, FGItemCode, FgCutitemcode
            FROM vw_Prod_CuttingRoll WITH (NOLOCK)
            WHERE status = @status AND CompanyName = @c AND Warehouse = @wh
              AND RollNo NOT IN (
                  SELECT vItemCode FROM Prod_RMD_InOut WITH (NOLOCK)
                  WHERE vFromGodown = 'Cutting Godown' AND Warehouse <> 'Cutting Godown_Deleted'
                    AND vToGodown = 'Stock Adjustment Entry'
                  GROUP BY vItemCode)
            ORDER BY RollNO
            """;
        var rows = new List<object>();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@status", status);
        cmd.Parameters.AddWithValue("@c", company.Trim());
        cmd.Parameters.AddWithValue("@wh", wh);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new
            {
                partyName = Str(reader, 0),
                marketingOrdNo = Str(reader, 1),
                rollNo = Str(reader, 2),
                partyRollNo = Str(reader, 3),
                lamRollNo = Str(reader, 4),
                quality = Str(reader, 5),
                orderWt = Dec(reader, 6),
                reqGsm = Str(reader, 7),
                netWt = Dec(reader, 8),
                quantity = Dec(reader, 9),
                category = Str(reader, 10),
                metre = Dec(reader, 11),
                remarks = Str(reader, 12),
                fgItemCode = Str(reader, 13),
                fgCutItemCode = Str(reader, 14),
            });
        }
        return rows;
    }

    public async Task<object> SaveCuttingAsync(CuttingSaveRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Company)) throw new ArgumentException("Choose a company.");
        var lines = request.Lines.Where(l => l.NetWt > 0 || l.CutPcs > 0 || !string.IsNullOrWhiteSpace(l.RollNo)).ToList();
        if (lines.Count == 0) throw new ArgumentException("Enter at least one cutting line with roll, weight, or pieces.");

        await using var conn = _db.CreateConnection();
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            await AssertDateOpen(conn, tx, request.Company, request.EntryDate, ct);
            var year = FiscalYear(request.EntryDate);
            var userTag = $"Portal:{(request.UserName ?? "").Trim()}|";
            var warehouse = string.IsNullOrWhiteSpace(request.Warehouse) ? "Cutting Godown" : request.Warehouse.Trim();
            var saved = new List<int>();
            var stocked = 0;
            foreach (var line in lines)
            {
                if (string.IsNullOrWhiteSpace(line.RollNo))
                    throw new ArgumentException("Each cutting line needs a roll number.");

                var rollNo = line.RollNo.Trim();
                var rollSize = string.IsNullOrWhiteSpace(line.RollSize) ? "Full" : line.RollSize.Trim();
                var isPartial = !rollSize.Equals("Full", StringComparison.OrdinalIgnoreCase);
                var cutSuffix = isPartial ? "CUT" : "";
                var cutRollNo = rollNo + cutSuffix;
                var rollType = string.IsNullOrWhiteSpace(line.RollType)
                    ? (string.IsNullOrWhiteSpace(request.RollType) ? "Loom" : request.RollType.Trim())
                    : line.RollType.Trim();
                var useFor = string.IsNullOrWhiteSpace(line.UseFor)
                    ? (string.IsNullOrWhiteSpace(request.UseFor) ? "SMALL BAG" : request.UseFor.Trim())
                    : line.UseFor.Trim();
                var fgItem = (line.FgItemCode ?? "").Trim();
                var fgCut = (line.FgCutItemCode ?? "").Trim();
                var finNet = line.NetWt - line.WastageKg;
                if (finNet < 0) finNet = 0;
                // Match ERP Full-cut path: finished net equals source net when RollSize is Full.
                if (!isPartial) finNet = line.NetWt;
                var remarks = userTag + (line.Remarks ?? "").Trim();

                if (!string.IsNullOrWhiteSpace(fgCut))
                    await EnsureWarehouse(conn, tx, request.Company, "Cutting Godown", fgCut, ct);
                if (!string.IsNullOrWhiteSpace(fgItem))
                    await EnsureWarehouse(conn, tx, request.Company, warehouse, fgItem, ct);
                await EnsureWarehouse(conn, tx, request.Company, warehouse, "WIP00031", ct);

                await Exec(conn, tx, """
                    INSERT INTO CuttingEntry
                        (BuyerName, PONO, MarketingOrdNo, RollNo, Size, ReqGSM, Color, Netwt, OrderQty, Cutsize, RollSize,
                         CutPcs, BalCutPcs, WastageInKG, Remarks, sysdate, companyname, warehouse, year, Shift,
                         FinCutPcs, FinCutSize, FinWastage, FinNetwt, CutRollNo, RollType, UseFor, FgItemcode, FgCutitemcode)
                    VALUES
                        (@buyer, @pono, @mord, @roll, @size, @gsm, @color, @net, @ordQty, @cutsize, @rollSize,
                         @cutPcs, @bal, @waste, @remarks, @d, @c, @wh, @yr, @shift,
                         @cutPcs, @cutsize, @waste, @finNet, @cutRoll, @rollType, @useFor, @fgItem, @fgCut)
                    """, ct,
                    ("@buyer", request.BuyerName), ("@pono", request.PoNo),
                    ("@mord", string.IsNullOrWhiteSpace(request.MarketingOrdNo) ? request.PoNo : request.MarketingOrdNo),
                    ("@roll", rollNo), ("@size", line.Size ?? ""), ("@gsm", line.ReqGsm ?? ""), ("@color", line.Color ?? ""),
                    ("@net", line.NetWt), ("@ordQty", line.OrderQty > 0 ? line.OrderQty : request.HeaderOrderQty),
                    ("@cutsize", line.CutSize), ("@rollSize", rollSize),
                    ("@cutPcs", line.CutPcs), ("@bal", line.BalCutPcs ?? ""), ("@waste", line.WastageKg),
                    ("@remarks", remarks), ("@d", request.EntryDate.Date), ("@c", request.Company),
                    ("@wh", warehouse), ("@yr", year), ("@shift", request.Shift),
                    ("@finNet", finNet), ("@cutRoll", cutRollNo), ("@rollType", rollType), ("@useFor", useFor),
                    ("@fgItem", string.IsNullOrWhiteSpace(fgItem) ? DBNull.Value : fgItem),
                    ("@fgCut", string.IsNullOrWhiteSpace(fgCut) ? DBNull.Value : fgCut));

                var transId = await ScalarInt(conn, tx, "SELECT MAX(transid) FROM CuttingEntry", ct);
                saved.Add(transId);

                if (!string.IsNullOrWhiteSpace(fgItem) && !string.IsNullOrWhiteSpace(fgCut))
                {
                    var fgItemName = await ResolveItemName(conn, tx, request.Company, fgItem, ct);
                    var fgCutName = await ResolveItemName(conn, tx, request.Company, fgCut, ct);
                    var prodQty = isPartial ? finNet : line.NetWt;
                    var journalRoll = isPartial ? cutRollNo : rollNo;

                    await Journal(conn, tx, transId, request.EntryDate, request.Company, "Consumption",
                        string.IsNullOrWhiteSpace(fgItemName) ? fgItem : fgItemName, line.NetWt, transId, fgItem, rollNo, "Cutting", ct);
                    await Journal(conn, tx, transId, request.EntryDate, request.Company, "Production",
                        string.IsNullOrWhiteSpace(fgCutName) ? fgCut : fgCutName, prodQty, transId, fgCut, journalRoll, "Cutting", ct);
                    if (line.WastageKg > 0)
                    {
                        await Journal(conn, tx, transId, request.EntryDate, request.Company, "Production",
                            "Wastage/Scrap", line.WastageKg, transId, "WIP00031", "..", "Cutting", ct);
                    }

                    await Exec(conn, tx, """
                        UPDATE Warehouse SET StkInHand = ROUND(StkInHand + @qty, 2)
                        WHERE CompanyName = @c AND WarehouseName = @wh AND ItemCode = 'WIP00031'
                        """, ct, ("@qty", line.WastageKg), ("@c", request.Company), ("@wh", warehouse));
                    await Exec(conn, tx, """
                        UPDATE Warehouse SET StkInHand = ROUND(StkInHand + @qty, 2)
                        WHERE CompanyName = @c AND WarehouseName = @wh AND ItemCode = @code
                        """, ct, ("@qty", isPartial ? line.NetWt : finNet), ("@c", request.Company), ("@wh", warehouse), ("@code", fgCut));
                    await GodownStockAsOf.EnsureCanIssueAsync(
                        conn, tx, request.Company, warehouse, fgItem, line.NetWt, request.EntryDate, ct, fgItem);
                    if (await ExecRows(conn, tx, """
                        UPDATE Warehouse SET StkInHand = ROUND(StkInHand - @qty, 2)
                        WHERE CompanyName = @c AND WarehouseName = @wh AND ItemCode = @code
                          AND ROUND(StkInHand - @qty, 2) >= -0.0005
                        """, ct, ("@qty", line.NetWt), ("@c", request.Company), ("@wh", warehouse), ("@code", fgItem)) != 1)
                        throw new InvalidOperationException($"{fgItem} in {warehouse} does not have enough stock for this cutting.");

                    var wastageType = rollType.Equals("NeedleLoom", StringComparison.OrdinalIgnoreCase)
                        ? "Webbing+Tie"
                        : (rollNo.EndsWith("L", StringComparison.OrdinalIgnoreCase) ? "LamFabrics" : "UnLamFabrics");
                    if (line.WastageKg > 0)
                    {
                        var updated = await ExecRows(conn, tx, """
                            UPDATE Prod_Cutting_Wastage
                            SET netwt = netwt + @waste
                            WHERE CONVERT(date, sysdate) = @d AND companyname = @c AND Type = @type
                              AND WastageType = @wtype AND ToWarehouseName = 'Cutting Godown'
                            """, ct,
                            ("@waste", line.WastageKg), ("@d", request.EntryDate.Date), ("@c", request.Company),
                            ("@type", rollType), ("@wtype", wastageType));
                        if (updated == 0)
                        {
                            await Exec(conn, tx, """
                                INSERT INTO Prod_Cutting_Wastage
                                    (sysdate, companyname, netwt, used, Type, RollNo, WastageType, Accepted, ToWarehouseName)
                                VALUES
                                    (@d, @c, @waste, 0, @type, @rollKey, @wtype, 'Yes', 'Cutting Godown')
                                """, ct,
                                ("@d", request.EntryDate.Date), ("@c", request.Company), ("@waste", line.WastageKg),
                                ("@type", rollType), ("@rollKey", request.EntryDate.ToString("yyyyMMdd")),
                                ("@wtype", wastageType));
                        }
                    }

                    var remainQty = line.NetWt - finNet - line.WastageKg;
                    if (remainQty < 0) remainQty = 0;
                    await Exec(conn, tx, """
                        UPDATE Prod_RMD_InOut SET fPendingQty = @remain
                        WHERE vCompanyName = @c AND vToGodown = @wh AND vItemCode = @roll
                        """, ct, ("@remain", remainQty), ("@c", request.Company), ("@wh", warehouse), ("@roll", rollNo));
                    stocked++;
                }
            }
            await tx.CommitAsync(ct);
            return new { saved = saved.Count, transIds = saved, stockPosted = stocked };
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    private static async Task<string> ResolveItemName(
        SqlConnection conn, SqlTransaction tx, string company, string itemCode, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(itemCode)) return "";
        var name = await ScalarString(conn, tx, """
            SELECT TOP 1 ItemName FROM item WITH (NOLOCK)
            WHERE ItemCode = @code AND CompanyName = @c
            """, ct, ("@code", itemCode), ("@c", company));
        if (!string.IsNullOrWhiteSpace(name)) return name;
        return await ScalarString(conn, tx, """
            SELECT TOP 1 ItemName FROM warehouse WITH (NOLOCK)
            WHERE ItemCode = @code AND CompanyName = @c
            """, ct, ("@code", itemCode), ("@c", company));
    }

    private static string FiscalYear(DateTime date)
    {
        var start = date.Month >= 4 ? date.Year : date.Year - 1;
        return $"{start % 100:D2}-{(start + 1) % 100:D2}";
    }

    public async Task<List<object>> RecentLaminationAsync(string company, DateTime onDate, CancellationToken ct)
    {
        await using var conn = _db.CreateConnection();
        const string sql = """
            SELECT transid, shift, RollNo, UNetWt, NetWt
            FROM MISLaminationEntry WITH (NOLOCK)
            WHERE Companyname = @c AND Sysdate = @d
            ORDER BY transid DESC
            """;
        var rows = new List<object>();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@c", company);
        cmd.Parameters.AddWithValue("@d", onDate.Date);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            rows.Add(new { id = reader.GetInt32(0), shift = Str(reader, 1), rollNo = Str(reader, 2), source = Dec(reader, 3), laminated = Dec(reader, 4) });
        return rows;
    }

    private const string RollMaterialGodown = "Roll Material Godown";
    private const string WastageGodown = "Wastage Godown";

    private async Task<object> SaveLoomBobbinsAsync(LoomSaveRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Company)) throw new ArgumentException("Choose a company.");
        var rolls = request.Rolls.Where(r => r.Net > 0).ToList();
        if (rolls.Count == 0) throw new ArgumentException("Enter at least one roll with a net weight.");
        if (rolls.Any(r => r.Metre <= 0)) throw new ArgumentException("Enter metre for every roll with a net weight.");
        if (rolls.Any(r => string.IsNullOrWhiteSpace(r.FgCode))) throw new ArgumentException("Select an FG code.");
        var bobbinTotal = rolls.Sum(r => r.WarpQty + r.WeftQty);
        if (Math.Round(bobbinTotal, 3) != Math.Round(rolls.Sum(r => r.Net), 3))
            throw new ArgumentException("Consumption does not match production.");

        await using var conn = _db.CreateConnection();
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            await AssertDateOpen(conn, tx, request.Company, request.EntryDate, ct);
            var approved = await IsGodownApprover(conn, tx, request.Company, "Loom Godown", request.UserName, ct);
            var status = approved ? "Approved" : "Pending";
            var isUpdate = request.RecordLogId is > 0;
            if (!isUpdate)
                foreach (var roll in rolls) roll.RollNo = "";
            var kept = rolls.Where(r => !string.IsNullOrWhiteSpace(r.RollNo)).Select(r => r.RollNo.Trim()).ToList();
            if (kept.Count != kept.Distinct(StringComparer.OrdinalIgnoreCase).Count())
                throw new ArgumentException("The same roll no appears twice in this entry.");

            var prefix = await NextRollPrefix(conn, tx, request.Company, "Loom", request.EntryDate, ct);
            var index = Math.Max(prefix.index, kept
                .Where(r => r.StartsWith(prefix.stem + "-", StringComparison.OrdinalIgnoreCase))
                .Select(IndexOf)
                .DefaultIfEmpty(0)
                .Max() + 1);

            var recordLogId = isUpdate
                ? request.RecordLogId!.Value
                : await SaveRecordLog(conn, tx, request.UserName, request.Company, "Loom Production Entry", ct);

            if (isUpdate)
                await ReverseLoomBobbins(conn, tx, request.Company, recordLogId, ct);

            var groups = new Dictionary<string, (string name, decimal qty)>(StringComparer.OrdinalIgnoreCase);
            foreach (var roll in rolls)
            {
                roll.WarpCode = await ResolveItem(conn, tx, request.Company, "Loom Godown", roll.WarpCode, roll.WarpName, ct);
                roll.WeftCode = await ResolveItem(conn, tx, request.Company, "Loom Godown", roll.WeftCode, roll.WeftName, ct);
                AddBobbin(groups, roll.WarpCode, roll.WarpName, roll.WarpQty);
                AddBobbin(groups, roll.WeftCode, roll.WeftName, roll.WeftQty);
            }
            foreach (var pair in groups)
            {
                var stock = await ScalarDecimal(conn, tx, """
                    SELECT ROUND(ISNULL(StkInHand, 0), 2) FROM warehouse WITH (UPDLOCK, HOLDLOCK)
                    WHERE CompanyName = @c AND WarehouseName = 'Loom Godown' AND ItemCode = @code
                    """, ct, ("@c", request.Company), ("@code", pair.Key));
                if (pair.Value.qty > stock)
                    throw new InvalidOperationException($"Consumption is above Loom Godown stock for {pair.Value.name}.");
            }

            var saved = new List<string>();
            foreach (var roll in rolls)
            {
                var rollNo = string.IsNullOrWhiteSpace(roll.RollNo) ? $"{prefix.stem}-{index:00000}" : roll.RollNo.Trim();
                var rollIndex = string.IsNullOrWhiteSpace(roll.RollNo) ? index : IndexOf(rollNo);
                await EnsureWarehouse(conn, tx, request.Company, "Loom Godown", roll.FgCode, ct);
                await Exec(conn, tx, """
                    INSERT INTO MISLOOMProductionEntryNew
                        (LoomNo, RollNo, Quality, Mesh, ReqGSM, Sector, Metre, GrossWt, TareWt, NetWt, ActualGPM, ActualGSM,
                         Remarks, CompanyName, Sysdate, UserName, Shift, RollIndex, Partyname, MarketingOrderno,
                         hodApprove, hodApprovedate, exciseApprove, exciseApprovedate, RecordLogid, CoverWt,
                         WarpQty, WeftQty, WarpBobbin, weftBobbin, FGItemCode)
                    VALUES
                        (@loom, @roll, @quality, @mesh, @gsm, @sector, @metre, @gross, @tare, @net, @gpm, @agsm,
                         @remarks, @c, @d, @user, @shift, @idx, @party, @ord,
                         @status, CASE WHEN @status = 'Approved' THEN CAST(GETDATE() AS date) ELSE NULL END,
                         'Pending', NULL, @log, @cover, @warpQty, @weftQty, @warp, @weft, @fg)
                    """, ct,
                    ("@loom", roll.LoomNo), ("@roll", rollNo), ("@quality", roll.Quality), ("@mesh", roll.Mesh),
                    ("@gsm", roll.Gsm), ("@sector", roll.Sector), ("@metre", roll.Metre), ("@gross", roll.Gross),
                    ("@tare", roll.Tare), ("@net", roll.Net), ("@gpm", roll.Gpm), ("@agsm", roll.ActualGsm),
                    ("@remarks", roll.Remarks), ("@c", request.Company), ("@d", request.EntryDate.Date),
                    ("@user", request.UserName ?? ""), ("@shift", request.Shift), ("@idx", rollIndex),
                    ("@party", roll.Party), ("@ord", roll.Order), ("@status", status), ("@log", recordLogId),
                    ("@cover", roll.Cover), ("@warpQty", roll.WarpQty), ("@weftQty", roll.WeftQty),
                    ("@warp", roll.WarpCode), ("@weft", roll.WeftCode), ("@fg", roll.FgCode));
                var transId = await ScalarInt(conn, tx, "SELECT MAX(transid) FROM MISLOOMProductionEntryNew", ct);
                await Journal(conn, tx, transId, request.EntryDate, request.Company, "Production", roll.FgCode, roll.Net, recordLogId, roll.FgCode, rollNo, "Loom", ct);
                await Journal(conn, tx, transId, request.EntryDate, request.Company, "Consumption", "Bobbin", roll.WarpQty, recordLogId, roll.WarpCode, "..", "Loom", ct);
                await Journal(conn, tx, transId, request.EntryDate, request.Company, "Consumption", "Bobbin", roll.WeftQty, recordLogId, roll.WeftCode, "..", "Loom", ct);
                await Exec(conn, tx, """
                    UPDATE warehouse SET StkInHand = ROUND(StkInHand + @qty, 2)
                    WHERE CompanyName = @c AND WarehouseName = 'Loom Godown' AND ItemCode = @code
                    """, ct, ("@qty", roll.Net), ("@c", request.Company), ("@code", roll.FgCode));
                if (string.IsNullOrWhiteSpace(roll.RollNo)) index++;
                saved.Add(rollNo);
            }

            var groupNo = await ScalarDecimal(conn, tx, "SELECT ISNULL(MAX(fGroupNo) + 1, 2000) FROM Prod_ConsumptionMaster_Bifercation", ct);
            foreach (var pair in groups)
            {
                await Exec(conn, tx, """
                    INSERT INTO Prod_ConsumptionMaster_Bifercation
                        (dsysDate, vItemBiferacation, vItemCode, vItemName, fConsumption, fGroupNo, vPlantName, vCompanyName, vUserName, fRateConsumption, fRateProduction, RecordLogid)
                    VALUES (@d, @name, @code, 'BOBIN', @qty, @grp, 'LOOM', @c, @user, 0, 0, @log)
                    """, ct,
                    ("@d", request.EntryDate.Date), ("@name", pair.Value.name), ("@code", pair.Key), ("@qty", pair.Value.qty),
                    ("@grp", groupNo), ("@c", request.Company), ("@user", request.UserName ?? ""), ("@log", recordLogId));
                await Exec(conn, tx, """
                    UPDATE warehouse SET StkInHand = ROUND(StkInHand - @qty, 2)
                    WHERE CompanyName = @c AND WarehouseName = 'Loom Godown' AND ItemCode = @code
                    """, ct, ("@qty", pair.Value.qty), ("@c", request.Company), ("@code", pair.Key));
            }
            await Exec(conn, tx, """
                INSERT INTO ConsumptionMaster (ItemName, Consumption, GroupNo, Date, PlantName, Companyname, Username, RecordLogid)
                VALUES ('Bobin', @net, @grp, @d, 'Loom', @c, @user, @log)
                """, ct,
                ("@net", rolls.Sum(r => r.Net)), ("@grp", groupNo), ("@d", request.EntryDate.Date),
                ("@c", request.Company), ("@user", request.UserName ?? ""), ("@log", recordLogId));

            await tx.CommitAsync(ct);
            return new { recordLogId, rollNos = saved };
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    private async Task<object> SaveNeedleRollsAsync(NeedleSaveRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Company)) throw new ArgumentException("Choose a company.");
        var rolls = request.Rolls.Where(r => r.Net > 0).ToList();
        if (rolls.Count == 0) throw new ArgumentException("Enter at least one roll with a net weight.");
        if (rolls.Any(r => string.IsNullOrWhiteSpace(r.FgCode))) throw new ArgumentException("Select an FG code.");

        await using var conn = _db.CreateConnection();
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            await AssertDateOpen(conn, tx, request.Company, request.EntryDate, ct);
            var approved = await IsGodownApprover(conn, tx, request.Company, "Needle Loom Godown", request.UserName, ct);
            var status = approved ? "Approved" : "Pending";
            var prefix = await NextRollPrefix(conn, tx, request.Company, "NeedleLoom", request.EntryDate, ct);
            var index = prefix.index;
            var saved = new List<object>();
            foreach (var roll in rolls)
            {
                if (roll.TransId is > 0)
                    await DeleteNeedleBobbinRow(conn, tx, request, roll.TransId.Value, ct);
                var rollNo = string.IsNullOrWhiteSpace(roll.RollNo) ? $"{prefix.stem}-{index:00000}" : roll.RollNo.Trim();
                var rollIndex = string.IsNullOrWhiteSpace(roll.RollNo) ? index : IndexOf(rollNo);
                await EnsureWarehouse(conn, tx, request.Company, "Roll Material Godown", roll.FgCode, ct);
                await Exec(conn, tx, """
                    INSERT INTO misneedleloomproductionentry
                        (RollNo, Size, ReqGPM, Color, Marking, Quality, NetWt, Remarks, CompanyName, Sysdate, Shift, RollIndex,
                         LoomNo, PartyName, MarketingOrdNo, HODApprove, HODApproveDate, ExiceApprove, ExiceApproveDate, RollType, UserName, FGITEMCODE, IsCons)
                    VALUES
                        (@roll, @size, @gpm, @colour, @marking, @quality, @net, @remarks, @c, @d, @shift, @idx,
                         @loom, @party, @ord, @status, CASE WHEN @status = 'Approved' THEN CAST(GETDATE() AS date) ELSE NULL END,
                         'Pending', NULL, @type, @user, @fg, 1)
                    """, ct,
                    ("@roll", rollNo), ("@size", roll.Size), ("@gpm", roll.ReqGpm), ("@colour", roll.Colour),
                    ("@marking", roll.Marking), ("@quality", roll.Quality), ("@net", roll.Net), ("@remarks", string.IsNullOrWhiteSpace(roll.Remarks) ? "." : roll.Remarks),
                    ("@c", request.Company), ("@d", request.EntryDate.Date), ("@shift", request.Shift), ("@idx", rollIndex),
                    ("@loom", roll.LoomNo), ("@party", roll.Party), ("@ord", roll.Order), ("@status", status),
                    ("@type", string.IsNullOrWhiteSpace(roll.RollType) ? "PP Webbing & Tie" : roll.RollType),
                    ("@user", request.UserName ?? ""), ("@fg", roll.FgCode));
                var transId = await ScalarInt(conn, tx, "SELECT MAX(transid) FROM misneedleloomproductionentry", ct);
                var fgName = await ScalarString(conn, tx, "SELECT TOP 1 ItemName FROM item WHERE ItemCode = @code AND CompanyName = @c", ct, ("@code", roll.FgCode), ("@c", request.Company));
                await Journal(conn, tx, transId, request.EntryDate, request.Company, "Production", string.IsNullOrWhiteSpace(fgName) ? roll.FgCode : fgName, roll.Net, transId, roll.FgCode, rollNo, "NLoom", ct);
                await Exec(conn, tx, """
                    UPDATE warehouse SET StkInHand = ROUND(StkInHand + @qty, 2)
                    WHERE CompanyName = @c AND WarehouseName = 'Roll Material Godown' AND ItemCode = @code
                    """, ct, ("@qty", roll.Net), ("@c", request.Company), ("@code", roll.FgCode));
                saved.Add(new { transId, rollNo });
                if (string.IsNullOrWhiteSpace(roll.RollNo)) index++;
            }
            await tx.CommitAsync(ct);
            return new { rolls = saved, net = rolls.Sum(r => r.Net) };
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    private static async Task ReverseLoomBobbins(SqlConnection conn, SqlTransaction tx, string company, int recordLogId, CancellationToken ct)
    {
        await using (var cmd = new SqlCommand("""
            SELECT FGItemCode, NetWt FROM MISLOOMProductionEntryNew WITH (UPDLOCK, HOLDLOCK)
            WHERE CompanyName = @c AND RecordLogid = @id
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("@c", company);
            cmd.Parameters.AddWithValue("@id", recordLogId);
            var rows = new List<(string code, decimal net)>();
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                rows.Add((Str(reader, 0), Dec(reader, 1)));
            await reader.CloseAsync();
            foreach (var row in rows)
                await Exec(conn, tx, """
                    UPDATE warehouse SET StkInHand = ROUND(StkInHand - @qty, 2)
                    WHERE CompanyName = @c AND WarehouseName = 'Loom Godown' AND ItemCode = @code
                    """, ct, ("@qty", row.net), ("@c", company), ("@code", row.code));
        }
        await Exec(conn, tx, "DELETE FROM Prod_ConsumptionMaster_Bifercation WHERE RecordLogid = @id AND vPlantName = 'LOOM'", ct, ("@id", recordLogId));
        await Exec(conn, tx, "DELETE FROM MISLOOMProductionEntryNew WHERE CompanyName = @c AND RecordLogid = @id", ct, ("@c", company), ("@id", recordLogId));
        await Exec(conn, tx, "DELETE FROM ConsumptionMaster WHERE Companyname = @c AND RecordLogid = @id AND PlantName = 'Loom'", ct, ("@c", company), ("@id", recordLogId));
        await Exec(conn, tx, "DELETE FROM stockJournalProd WHERE recordLogId = @id AND plantname = 'Loom' AND company_name = @c", ct, ("@id", recordLogId), ("@c", company));
    }

    private static async Task DeleteNeedleBobbinRow(SqlConnection conn, SqlTransaction tx, NeedleSaveRequest request, int transId, CancellationToken ct)
    {
        string rollNo = "";
        decimal net = 0;
        string fg = "";
        await using (var cmd = new SqlCommand("""
            SELECT RollNo, NetWt, FGITEMCODE FROM misneedleloomproductionentry WITH (UPDLOCK, HOLDLOCK)
            WHERE TRANSID = @id AND CompanyName = @c
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("@id", transId);
            cmd.Parameters.AddWithValue("@c", request.Company);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) throw new InvalidOperationException("Needle loom roll was not found.");
            rollNo = Str(reader, 0);
            net = Dec(reader, 1);
            fg = Str(reader, 2);
        }
        await Exec(conn, tx, "DELETE FROM Prod_RMD_InOut WHERE vItemCode = @roll", ct, ("@roll", rollNo));
        await Exec(conn, tx, """
            UPDATE warehouse SET StkInHand = ROUND(StkInHand - @qty, 2)
            WHERE CompanyName = @c AND WarehouseName = 'Roll Material Godown' AND ItemCode = @code
            """, ct, ("@qty", net), ("@c", request.Company), ("@code", fg));
        var name = await ScalarString(conn, tx, "SELECT TOP 1 ItemName FROM item WHERE ItemCode = @code AND CompanyName = @c", ct, ("@code", fg), ("@c", request.Company));
        await Journal(conn, tx, transId, request.EntryDate, request.Company, "Production", string.IsNullOrWhiteSpace(name) ? fg : name, -net, transId, fg, rollNo, "NLoom", ct);
        await Exec(conn, tx, "DELETE FROM misneedleloomproductionentry WHERE TRANSID = @id AND RollNo = @roll", ct, ("@id", transId), ("@roll", rollNo));
    }

    private static async Task ReverseLoom(SqlConnection conn, SqlTransaction tx, string company, int recordLogId, CancellationToken ct)
    {
        var rows = new List<(string code, decimal net, string roll, DateTime date)>();
        await using (var cmd = new SqlCommand("""
            SELECT FGItemCode, NetWt, RollNo, Sysdate FROM MISLOOMProductionEntryNew WITH (UPDLOCK, HOLDLOCK)
            WHERE CompanyName = @c AND RecordLogid = @id
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("@c", company);
            cmd.Parameters.AddWithValue("@id", recordLogId);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                rows.Add((Str(reader, 0), Dec(reader, 1), Str(reader, 2), reader.GetDateTime(3)));
        }
        foreach (var row in rows)
        {
            var moves = await ScalarInt(conn, tx, """
                SELECT COUNT(*) FROM Prod_RMD_InOut
                WHERE vCompanyName = @c AND vItemCode = @roll AND vType = 'Loom'
                """, ct, ("@c", company), ("@roll", row.roll));
            if (moves > 1)
                throw new InvalidOperationException($"Roll {row.roll} has already moved on from Roll Material Godown, so this entry cannot be changed.");
            var godown = moves == 1 ? RollMaterialGodown : "Loom Godown";
            if (await ExecRows(conn, tx, """
                UPDATE warehouse SET StkInHand = ROUND(StkInHand - @qty, 2)
                WHERE CompanyName = @c AND WarehouseName = @w AND ItemCode = @code
                  AND ROUND(StkInHand - @qty, 2) >= -0.0005
                """, ct, ("@qty", row.net), ("@c", company), ("@w", godown), ("@code", row.code)) != 1)
                throw new InvalidOperationException($"{row.code} in {godown} does not have enough stock to reverse this roll.");
            if (moves == 1)
                await Exec(conn, tx, """
                    DELETE FROM Prod_RMD_InOut WHERE vCompanyName = @c AND vItemCode = @roll AND vType = 'Loom'
                    """, ct, ("@c", company), ("@roll", row.roll));
        }

        // TR_SetBackBobinQty puts the bifercation kilograms back on Loom Godown when the rows are deleted.

        var wastage = await ScalarDecimal(conn, tx, """
            SELECT ISNULL(SUM(Consumption), 0) FROM ConsumptionMaster
            WHERE Companyname = @c AND RecordLogid = @id AND PlantName = 'Loom' AND ItemName = 'Wastage'
            """, ct, ("@c", company), ("@id", recordLogId));
        if (wastage > 0)
        {
            var onDate = rows.Count > 0
                ? rows[0].date.Date
                : await ScalarDate(conn, tx, """
                    SELECT TOP 1 CAST([Date] AS date) FROM ConsumptionMaster
                    WHERE Companyname = @c AND RecordLogid = @id AND PlantName = 'Loom' AND ItemName = 'Wastage'
                    """, ct, ("@c", company), ("@id", recordLogId)) ?? DateTime.Today;
            await ReversePlantWastageAsync(conn, tx, company, "Loom", wastage, onDate, ct);
            await Exec(conn, tx, """
                DELETE TOP (1) FROM WarehouseStoreoutwards
                WHERE companyname = @c AND fromwarehouse = 'Loom Godown' AND towarehouse = 'Loom'
                  AND ABS(ISNULL(qty, 0) - @qty) < 0.05 AND CAST(sysdate AS date) = @d
                """, ct, ("@c", company), ("@qty", wastage), ("@d", onDate));
        }
        await Exec(conn, tx, "DELETE FROM Prod_ConsumptionMaster_Bifercation WHERE RecordLogid = @id AND vPlantName = 'LOOM'", ct, ("@id", recordLogId));
        await Exec(conn, tx, "DELETE FROM MISLOOMProductionEntryNew WHERE CompanyName = @c AND RecordLogid = @id", ct, ("@c", company), ("@id", recordLogId));
        await Exec(conn, tx, "DELETE FROM ConsumptionMaster WHERE Companyname = @c AND RecordLogid = @id AND PlantName = 'Loom'", ct, ("@c", company), ("@id", recordLogId));
        await Exec(conn, tx, "DELETE FROM stockJournalProd WHERE recordLogId = @id AND plantname = 'Loom' AND company_name = @c", ct, ("@id", recordLogId), ("@c", company));
    }

    private static async Task<(string code, string name)> PlantWastageItemAsync(
        SqlConnection conn, SqlTransaction tx, string company, string plant, CancellationToken ct)
    {
        var code = await ScalarString(conn, tx, """
            SELECT TOP 1 wastageItemCode FROM plantmaster
            WHERE companyname = @c AND plantname = @p AND ISNULL(wastageItemCode, '') <> ''
            """, ct, ("@c", company), ("@p", plant));
        if (string.IsNullOrWhiteSpace(code)) code = "WIP00031";
        var name = await ScalarString(conn, tx, "SELECT TOP 1 ItemName FROM item WHERE CompanyName = @c AND ItemCode = @code", ct, ("@c", company), ("@code", code.Trim()));
        return (code.Trim(), string.IsNullOrWhiteSpace(name) ? "PP/HD Wastage/Scrap" : name.Trim());
    }

    // Plant wastage is its own production: it lands in Wastage Godown from the plant,
    // and the stock report counts it only on the wastage item.
    private static async Task<(string code, string name)> PostPlantWastageAsync(
        SqlConnection conn, SqlTransaction tx, string company, string plant, decimal qty, DateTime onDate, CancellationToken ct)
    {
        var item = await PlantWastageItemAsync(conn, tx, company, plant, ct);
        await EnsureWarehouse(conn, tx, company, WastageGodown, item.code, ct);
        var updated = await ExecRows(conn, tx, """
            UPDATE warehouse SET StkInHand = ROUND(ISNULL(StkInHand, 0) + @qty, 2)
            WHERE CompanyName = @c AND WarehouseName = @w AND ItemCode = @code
            """, ct, ("@qty", qty), ("@c", company), ("@w", WastageGodown), ("@code", item.code));
        if (updated < 1)
            throw new InvalidOperationException($"{item.name} is not in {WastageGodown}.");
        await Exec(conn, tx, """
            INSERT INTO WarehouseStoreinwards (Itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
            VALUES (@code, @name, @qty, 0, @d, @c, @plant, @w)
            """, ct,
            ("@code", item.code), ("@name", item.name), ("@qty", qty), ("@d", onDate.Date),
            ("@c", company), ("@plant", plant), ("@w", WastageGodown));
        return item;
    }

    private static async Task ReversePlantWastageAsync(
        SqlConnection conn, SqlTransaction tx, string company, string plant, decimal qty, DateTime onDate, CancellationToken ct)
    {
        var item = await PlantWastageItemAsync(conn, tx, company, plant, ct);
        if (await ExecRows(conn, tx, """
            UPDATE warehouse SET StkInHand = ROUND(ISNULL(StkInHand, 0) - @qty, 2)
            WHERE CompanyName = @c AND WarehouseName = @w AND ItemCode = @code
              AND ROUND(ISNULL(StkInHand, 0) - @qty, 2) >= -0.0005
            """, ct, ("@qty", qty), ("@c", company), ("@w", WastageGodown), ("@code", item.code)) != 1)
            throw new InvalidOperationException($"{item.code} in {WastageGodown} does not have enough stock to reverse this wastage.");
        await Exec(conn, tx, """
            DELETE TOP (1) FROM WarehouseStoreinwards
            WHERE companyname = @c AND Itemcode = @code AND fromwarehouse = @plant AND towarehouse = @w
              AND ABS(ISNULL(qty, 0) - @qty) < 0.05 AND CAST(sysdate AS date) = @d
            """, ct, ("@c", company), ("@code", item.code), ("@plant", plant), ("@w", WastageGodown), ("@qty", qty), ("@d", onDate.Date));
    }

    private const string NeedleTapeDestination = "Needle Loom";

    private static async Task<(string code, string name, decimal stock)> LoomTapeAsync(
        SqlConnection conn, SqlTransaction tx, string company, CancellationToken ct)
    {
        string code = "";
        string name = "";
        decimal stock = 0;
        await using var cmd = new SqlCommand("""
            SELECT TOP 1 ItemCode, ItemName, ROUND(ISNULL(StkInHand, 0), 2)
            FROM warehouse WITH (UPDLOCK, HOLDLOCK)
            WHERE CompanyName = @c AND WarehouseName = 'Loom Godown'
              AND ItemName = 'Loom WIP'
            ORDER BY StkInHand DESC
            """, conn, tx);
        cmd.Parameters.AddWithValue("@c", company);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            code = Str(reader, 0);
            name = Str(reader, 1);
            stock = Dec(reader, 2);
        }
        if (string.IsNullOrWhiteSpace(code))
            throw new InvalidOperationException("Loom WIP is not in Loom Godown.");
        return (code, name, stock);
    }

    private static async Task ConsumeLoomTapeAsync(
        SqlConnection conn, SqlTransaction tx, NeedleSaveRequest request, decimal qty, string rollNo, int transId, CancellationToken ct)
    {
        var (code, name, stock) = await LoomTapeAsync(conn, tx, request.Company, ct);
        if (stock < qty)
            throw new InvalidOperationException($"Not enough {name} in Loom Godown. On hand {stock:0.00}, this roll needs {qty:0.00}.");
        await GodownStockAsOf.EnsureCanIssueAsync(
            conn, tx, request.Company, "Loom Godown", code, qty, request.EntryDate, ct, name);
        var updated = await ExecRows(conn, tx, """
            UPDATE warehouse SET StkInHand = ROUND(StkInHand - @qty, 2)
            WHERE CompanyName = @c AND WarehouseName = 'Loom Godown' AND ItemCode = @code
              AND ROUND(StkInHand - @qty, 2) >= -0.0005
            """, ct, ("@qty", qty), ("@c", request.Company), ("@code", code));
        if (updated != 1)
            throw new InvalidOperationException($"{name} in Loom Godown does not have enough stock for this roll.");
        await Exec(conn, tx, """
            INSERT INTO WarehouseStoreoutwards (itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
            VALUES (@code, @name, @qty, 0, @d, @c, 'Loom Godown', @to)
            """, ct,
            ("@code", code), ("@name", name), ("@qty", qty), ("@d", request.EntryDate.Date),
            ("@c", request.Company), ("@to", NeedleTapeDestination));
        await Journal(conn, tx, transId, request.EntryDate, request.Company, "Consumption", name, qty, transId, code, rollNo, "NLoom", ct);
    }

    private static async Task RestoreLoomTapeAsync(
        SqlConnection conn, SqlTransaction tx, NeedleSaveRequest request, decimal qty, CancellationToken ct)
    {
        var (code, _, _) = await LoomTapeAsync(conn, tx, request.Company, ct);
        await Exec(conn, tx, """
            UPDATE warehouse SET StkInHand = ROUND(StkInHand + @qty, 2)
            WHERE CompanyName = @c AND WarehouseName = 'Loom Godown' AND ItemCode = @code
            """, ct, ("@qty", qty), ("@c", request.Company), ("@code", code));
        await Exec(conn, tx, """
            DELETE TOP (1) FROM WarehouseStoreoutwards
            WHERE companyname = @c AND itemcode = @code
              AND fromwarehouse = 'Loom Godown' AND towarehouse = @to
              AND ABS(ISNULL(qty, 0) - @qty) < 0.05
            """, ct, ("@c", request.Company), ("@code", code), ("@to", NeedleTapeDestination), ("@qty", qty));
    }

    private static async Task DeleteNeedleRow(SqlConnection conn, SqlTransaction tx, NeedleSaveRequest request, int transId, CancellationToken ct)
    {
        string rollNo = "";
        decimal net = 0;
        string fg = "";
        await using (var cmd = new SqlCommand("""
            SELECT RollNo, NetWt, FGITEMCODE FROM misneedleloomproductionentry WITH (UPDLOCK, HOLDLOCK)
            WHERE TRANSID = @id AND CompanyName = @c
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("@id", transId);
            cmd.Parameters.AddWithValue("@c", request.Company);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct)) throw new InvalidOperationException("Needle loom roll was not found.");
            rollNo = Str(reader, 0);
            net = Dec(reader, 1);
            fg = Str(reader, 2);
        }
        if (net > 0)
        {
            await Exec(conn, tx, "DELETE FROM Prod_RMD_InOut WHERE vItemCode = @roll", ct, ("@roll", rollNo));
            if (await ExecRows(conn, tx, """
                UPDATE warehouse SET StkInHand = ROUND(StkInHand - @qty, 2)
                WHERE CompanyName = @c AND WarehouseName = 'Roll Material Godown' AND ItemCode = @code
                  AND ROUND(StkInHand - @qty, 2) >= -0.0005
                """, ct, ("@qty", net), ("@c", request.Company), ("@code", fg)) != 1)
                throw new InvalidOperationException($"{fg} in Roll Material Godown does not have enough stock to reverse this roll.");
            await RestoreLoomTapeAsync(conn, tx, request, net, ct);
        }
        var wastage = await ScalarDecimal(conn, tx, """
            SELECT ISNULL(SUM(Consumption), 0) FROM ConsumptionMaster
            WHERE Companyname = @c AND GroupNo = @id AND PlantName = 'Needle Loom' AND ItemName = 'Wastage'
              AND CAST([Date] AS date) = (SELECT CAST(Sysdate AS date) FROM misneedleloomproductionentry WHERE TRANSID = @id)
            """, ct, ("@c", request.Company), ("@id", transId));
        if (wastage > 0)
        {
            var onDate = await ScalarString(conn, tx, "SELECT CONVERT(varchar(10), Sysdate, 23) FROM misneedleloomproductionentry WHERE TRANSID = @id", ct, ("@id", transId));
            await RestoreLoomTapeAsync(conn, tx, request, wastage, ct);
            await ReversePlantWastageAsync(conn, tx, request.Company, NeedleTapeDestination, wastage,
                DateTime.TryParse(onDate, out var d) ? d : request.EntryDate, ct);
        }
        await Exec(conn, tx, """
            DELETE FROM ConsumptionMaster WHERE Companyname = @c AND GroupNo = @id AND PlantName = 'Needle Loom' AND ItemName IN ('Bobin', 'Wastage')
              AND CAST([Date] AS date) = (SELECT CAST(Sysdate AS date) FROM misneedleloomproductionentry WHERE TRANSID = @id)
            """, ct, ("@c", request.Company), ("@id", transId));
        var name = await ScalarString(conn, tx, "SELECT TOP 1 ItemName FROM item WHERE ItemCode = @code AND CompanyName = @c", ct, ("@code", fg), ("@c", request.Company));
        await Journal(conn, tx, transId, request.EntryDate, request.Company, "Production", string.IsNullOrWhiteSpace(name) ? fg : name, net > 0 ? -net : -wastage, transId, fg, rollNo, "NLoom", ct);
        await Exec(conn, tx, "DELETE FROM misneedleloomproductionentry WHERE TRANSID = @id AND RollNo = @roll", ct, ("@id", transId), ("@roll", rollNo));
    }

    private static void AddBobbin(Dictionary<string, (string name, decimal qty)> groups, string code, string name, decimal qty)
    {
        if (qty <= 0 || string.IsNullOrWhiteSpace(code)) return;
        if (groups.TryGetValue(code, out var existing)) groups[code] = (existing.name, existing.qty + qty);
        else groups[code] = (string.IsNullOrWhiteSpace(name) ? code : name, qty);
    }

    private static async Task<string> ResolveItem(SqlConnection conn, SqlTransaction tx, string company, string warehouse, string code, string name, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(code)) return code.Trim();
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Each roll needs a warp bobbin and a weft bobbin.");
        var found = await ScalarString(conn, tx, """
            SELECT TOP 1 ItemCode FROM warehouse
            WHERE CompanyName = @c AND WarehouseName = @w AND ItemName = @n
            """, ct, ("@c", company), ("@w", warehouse), ("@n", name.Trim()));
        if (string.IsNullOrWhiteSpace(found)) throw new ArgumentException($"Bobbin {name} is not in {warehouse}.");
        return found;
    }

    private static async Task<(string stem, int index)> NextRollPrefix(SqlConnection conn, SqlTransaction? tx, string company, string kind, DateTime date, CancellationToken ct)
    {
        var code = (await ScalarString(conn, tx, "SELECT TOP 1 ISNULL(IndentCode, '') FROM FactoryInfo WHERE Name = @c", ct, ("@c", company))).Trim();
        if (code.Length == 0)
            throw new InvalidOperationException("This factory has no indent code, so a roll number cannot be formed.");
        var month = "ABCDEFGHIJKL"[date.Month - 1];
        var stem = kind == "NeedleLoom"
            ? $"{code}-NL-I{date:yy}{month}"
            : $"{code}-L-I{date:yy}{month}";
        var table = kind == "NeedleLoom" ? "misneedleloomproductionentry" : "misloomproductionentrynew";
        var index = await ScalarInt(conn, tx, $"""
            SELECT ISNULL(MAX(RollIndex), 0) + 1 FROM {table}
            WHERE CompanyName = @c AND Sysdate >= @from AND Sysdate < @to
            """, ct, ("@c", company), ("@from", new DateTime(date.Year, 1, 1)), ("@to", new DateTime(date.Year + 1, 1, 1)));
        if (index < 1) index = 1;
        return (stem, index);
    }

    private static int IndexOf(string rollNo)
    {
        var parts = rollNo.Split('-');
        return int.TryParse(parts.Length == 0 ? "" : parts[^1], out var n) ? n : 0;
    }

    private static async Task EnsureWarehouse(SqlConnection conn, SqlTransaction tx, string company, string warehouse, string itemCode, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(itemCode)) return;
        var count = await ScalarInt(conn, tx, """
            SELECT COUNT(*) FROM warehouse WHERE ItemCode = @code AND CompanyName = @c AND WarehouseName = @w
            """, ct, ("@code", itemCode), ("@c", company), ("@w", warehouse));
        if (count > 0) return;
        await Exec(conn, tx, """
            INSERT INTO warehouse
                (ItemCode, ItemName, GroupName, Deptt, Minlevel, Maxlevel, ReOrder, Unit, StkInHand, TypeVendor, NameVendor, EmailVendor,
                 QtyOrder, MnthlyConsum, Rate, CompanyName, LoginName, Dummy1, OpeningStock, SubGroupName, WareHouseName)
            SELECT ItemCode, ItemName, GroupName, Deptt, Minlevel, Maxlevel, ReOrder, Unit, 0, TypeVendor, NameVendor, EmailVendor,
                   QtyOrder, MnthlyConsum, Rate, CompanyName, LoginName, Dummy1, OpeningStock, SubGroupName, @w
            FROM item WHERE ItemCode = @code AND CompanyName = @c
            """, ct, ("@w", warehouse), ("@code", itemCode), ("@c", company));
    }

    private static async Task<List<object>> Stock(SqlConnection conn, string company, string warehouse, CancellationToken ct)
    {
        var rows = new List<object>();
        await using var cmd = new SqlCommand("""
            SELECT ItemCode, ItemName, ROUND(StkInHand, 2)
            FROM warehouse WITH (NOLOCK)
            WHERE StkInHand > 0 AND CompanyName = @c AND WarehouseName = @w
            ORDER BY ItemName
            """, conn);
        cmd.Parameters.AddWithValue("@c", company);
        cmd.Parameters.AddWithValue("@w", warehouse);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            rows.Add(new { itemCode = Str(reader, 0), item = Str(reader, 1), stock = Dec(reader, 2) });
        return rows;
    }

    private static async Task AssertDateOpen(SqlConnection conn, SqlTransaction tx, string company, DateTime date, CancellationToken ct)
    {
        var frozen = await ScalarInt(conn, tx, """
            SELECT COUNT(*) FROM freezeProdEntry WITH (NOLOCK)
            WHERE CompanyName = @c
              AND @d <= (SELECT DATEADD(day, -2, MAX(sysdate)) FROM freezeProdEntry WITH (NOLOCK) WHERE companyname = @c)
            """, ct, ("@c", company), ("@d", date.Date));
        if (frozen > 0) throw new InvalidOperationException("Entry on this Date is Freezed. So, You Can't do Entry.");
    }

    private static async Task<bool> IsGodownApprover(SqlConnection conn, SqlTransaction tx, string company, string warehouse, string user, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user)) return false;
        var n = await ScalarInt(conn, tx, """
            SELECT COUNT(*) FROM warehousemaster
            WHERE companyname = @c AND warehousename = @w
              AND @u IN (approvalauth1, approvalauth2, approvalauth3, approvalauth4, approvalauth5)
            """, ct, ("@c", company), ("@w", warehouse), ("@u", user.Trim()));
        return n > 0;
    }

    private static async Task<int> SaveRecordLog(SqlConnection conn, SqlTransaction tx, string user, string company, string remarks, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("dbo.sp_SaveRecordLog", conn, tx) { CommandType = System.Data.CommandType.StoredProcedure };
        cmd.Parameters.AddWithValue("@RecordLogId", DBNull.Value);
        cmd.Parameters.AddWithValue("@UserName", user ?? "");
        cmd.Parameters.AddWithValue("@Flag", "RG");
        cmd.Parameters.AddWithValue("@Remarks", remarks + " " + company);
        var id = await cmd.ExecuteScalarAsync(ct);
        return id == null || id is DBNull ? 0 : Convert.ToInt32(id);
    }

    private static async Task Journal(
        SqlConnection conn, SqlTransaction tx, int journalNo, DateTime date, string company, string type, string itemName,
        decimal qty, int recordLogId, string itemCode, string rollNo, string plant, CancellationToken ct)
    {
        var start = date.Month >= 4 ? date.Year : date.Year - 1;
        var year = $"{start % 100:D2}-{(start + 1) % 100:D2}";
        await Exec(conn, tx, """
            EXEC dbo.Insert_StockJournal
                @stock_journal_no, @sysdate, @companyname, @type, @itemname, @qty, @rate, @amount, @unit,
                @yr, @recordlogid, @srno, @itemcode, @rollno, @plantname
            """, ct,
            ("@stock_journal_no", journalNo), ("@sysdate", date.Date), ("@companyname", company), ("@type", type),
            ("@itemname", itemName ?? ""), ("@qty", qty), ("@rate", 0m), ("@amount", 0m), ("@unit", "KGS"),
            ("@yr", year), ("@recordlogid", recordLogId), ("@srno", journalNo), ("@itemcode", itemCode ?? ""),
            ("@rollno", rollNo ?? ""), ("@plantname", plant));
    }

    private static async Task Exec(SqlConnection conn, SqlTransaction tx, string sql, CancellationToken ct, params (string name, object? value)[] args)
    {
        await ExecRows(conn, tx, sql, ct, args);
    }

    private static async Task<int> ExecRows(SqlConnection conn, SqlTransaction tx, string sql, CancellationToken ct, params (string name, object? value)[] args)
    {
        await using var cmd = new SqlCommand(sql, conn, tx);
        foreach (var (name, value) in args)
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task ReverseNeedleWastageOnly(SqlConnection conn, SqlTransaction tx, ProductionDeleteRequest request, CancellationToken ct)
    {
        var wastage = await ScalarDecimal(conn, tx, """
            SELECT ISNULL(SUM(Consumption), 0) FROM ConsumptionMaster
            WHERE Companyname = @c AND GroupNo = @id AND PlantName = 'Needle Loom' AND ItemName = 'Wastage'
            """, ct, ("@c", request.Company), ("@id", request.Id));
        if (wastage <= 0) throw new InvalidOperationException("Needle loom roll was not found.");
        var onDate = await ScalarDate(conn, tx, """
            SELECT TOP 1 CAST([Date] AS date) FROM ConsumptionMaster
            WHERE Companyname = @c AND GroupNo = @id AND PlantName = 'Needle Loom' AND ItemName = 'Wastage'
            """, ct, ("@c", request.Company), ("@id", request.Id)) ?? request.EntryDate.Date;
        await RestoreLoomTapeAsync(conn, tx, new NeedleSaveRequest { Company = request.Company, UserName = request.UserName, EntryDate = onDate }, wastage, ct);
        await ReversePlantWastageAsync(conn, tx, request.Company, NeedleTapeDestination, wastage, onDate, ct);
        await Exec(conn, tx, """
            DELETE FROM ConsumptionMaster
            WHERE Companyname = @c AND GroupNo = @id AND PlantName = 'Needle Loom' AND ItemName IN ('Bobin', 'Wastage')
            """, ct, ("@c", request.Company), ("@id", request.Id));
    }

    private static async Task<DateTime?> ScalarDate(SqlConnection conn, SqlTransaction? tx, string sql, CancellationToken ct, params (string name, object? value)[] args)
    {
        await using var cmd = new SqlCommand(sql, conn, tx);
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        var result = await cmd.ExecuteScalarAsync(ct);
        if (result == null || result is DBNull) return null;
        return Convert.ToDateTime(result).Date;
    }

    private static async Task<int> ScalarInt(SqlConnection conn, SqlTransaction? tx, string sql, CancellationToken ct, params (string name, object? value)[] args)
    {
        await using var cmd = new SqlCommand(sql, conn, tx);
        foreach (var (name, arg) in args) cmd.Parameters.AddWithValue(name, arg ?? DBNull.Value);
        var value = await cmd.ExecuteScalarAsync(ct);
        return value == null || value is DBNull ? 0 : Convert.ToInt32(value);
    }

    private static async Task<decimal> ScalarDecimal(SqlConnection conn, SqlTransaction? tx, string sql, CancellationToken ct, params (string name, object? value)[] args)
    {
        await using var cmd = new SqlCommand(sql, conn, tx);
        foreach (var (name, arg) in args) cmd.Parameters.AddWithValue(name, arg ?? DBNull.Value);
        var value = await cmd.ExecuteScalarAsync(ct);
        return value == null || value is DBNull ? 0m : Convert.ToDecimal(value);
    }

    private static async Task<string> ScalarString(SqlConnection conn, SqlTransaction? tx, string sql, CancellationToken ct, params (string name, object? value)[] args)
    {
        await using var cmd = new SqlCommand(sql, conn, tx);
        foreach (var (name, arg) in args) cmd.Parameters.AddWithValue(name, arg ?? DBNull.Value);
        var value = await cmd.ExecuteScalarAsync(ct);
        return value == null || value is DBNull ? "" : Convert.ToString(value) ?? "";
    }

    private static string Str(SqlDataReader reader, int i) => reader.IsDBNull(i) ? "" : Convert.ToString(reader.GetValue(i)) ?? "";
    private static decimal Dec(SqlDataReader reader, int i) => reader.IsDBNull(i) ? 0m : Convert.ToDecimal(reader.GetValue(i));
    private static decimal DecAt(SqlDataReader reader, int i) => Dec(reader, i);
    private static string Col(SqlDataReader reader, Dictionary<string, int> map, string name) => map.TryGetValue(name, out var i) ? Str(reader, i) : "";
    private static decimal ColDec(SqlDataReader reader, Dictionary<string, int> map, string name) => map.TryGetValue(name, out var i) ? Dec(reader, i) : 0m;
}
