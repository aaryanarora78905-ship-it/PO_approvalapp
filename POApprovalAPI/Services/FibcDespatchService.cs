using System.Data;
using Microsoft.Data.SqlClient;
using static POApprovalAPI.Services.BagDespatchShared;

namespace POApprovalAPI.Services;

/// <summary>
/// FrmFIBCDespatchEntry. Pending bails come from the same query as sp_Prod_DispatchBail; whole bails are ticked
/// and despatched under one generated packing list, then the bag weight leaves FIBC Bag Godown for Despatch.
/// </summary>
public class FibcDespatchService
{
    const string BagGodown = "FIBC Bag Godown";
    private readonly DatabaseService _database;
    private readonly InvoiceRuleDespatchService _despatch;

    public FibcDespatchService(DatabaseService database, InvoiceRuleDespatchService despatch)
    {
        _database = database;
        _despatch = despatch;
    }

    const string PendingSql = """
        SELECT DISTINCT b.TransId, b.SysDate, M.CompanyName AS PartyName, ISNULL(b.MarketingOrdNo, '') AS MarketingOrdNo,
            ISNULL(b.BuyerOrdNo, '') AS BuyerOrdNo, b.BailNo, ISNULL(b.BailPcs, 0) AS BailPcs, ISNULL(b.BailWt, 0) AS BailWt,
            ISNULL(b.PalatWt, 0) AS PalatWt, ISNULL(NULLIF(RTRIM(b.FGItemCode), ''), ISNULL(mi.itemcode, '')) AS ItemCode
        FROM FIBCBailingEntry b WITH (NOLOCK)
        INNER JOIN Despatch.dbo.CompanyMaster M WITH (NOLOCK) ON M.CompanyName = b.PartyName
        LEFT JOIN FIBCDespatch d WITH (NOLOCK)
            ON b.BuyerOrdNo = d.PONO AND b.PartyName = d.PartyName AND b.CompanyName = d.CompanyName AND d.BailNo = b.BailNo
        OUTER APPLY (
            SELECT TOP 1 RTRIM(x.itemcode) AS itemcode FROM Despatch.dbo.MarketingInvItem x WITH (NOLOCK)
            WHERE x.ItemNO = b.MarketingOrdNo
        ) mi
        WHERE d.vVehicleNo IS NULL
          AND b.CompanyName = @co
          AND CAST(b.SysDate AS date) <= @dt
        """;

    public async Task<List<FibcPendingBail>> PendingAsync(string company, DateTime asOf, CancellationToken ct)
    {
        await using var connection = _database.CreateConnection();
        return await ReadPending(connection, null, Need(company, "Company"), asOf, null, ct);
    }

    static async Task<List<FibcPendingBail>> ReadPending(SqlConnection connection, SqlTransaction? tx, string company, DateTime asOf, IReadOnlyCollection<int>? ids, CancellationToken ct)
    {
        var sql = PendingSql;
        if (ids != null) sql += " AND b.TransId IN (" + string.Join(",", ids.Select((_, i) => "@id" + i)) + ")";
        sql += " ORDER BY b.SysDate, PartyName, MarketingOrdNo, BuyerOrdNo, b.BailNo";
        await using var cmd = new SqlCommand(sql, connection, tx) { CommandTimeout = 120 };
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@dt", SqlDbType.Date).Value = asOf.Date;
        if (ids != null)
        {
            var i = 0;
            foreach (var id in ids) cmd.Parameters.Add("@id" + i++, SqlDbType.Int).Value = id;
        }
        var rows = new List<FibcPendingBail>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new FibcPendingBail
            {
                TransId = Convert.ToInt32(reader["TransId"]),
                SysDate = reader["SysDate"] is DateTime d ? d.ToString("yyyy-MM-dd") : "",
                PartyName = $"{reader["PartyName"]}".Trim(),
                MarketingOrdNo = $"{reader["MarketingOrdNo"]}".Trim(),
                BuyerOrdNo = $"{reader["BuyerOrdNo"]}".Trim(),
                BailNo = $"{reader["BailNo"]}".Trim(),
                BailPcs = Convert.ToDecimal(reader["BailPcs"]),
                BailWt = Convert.ToDecimal(reader["BailWt"]),
                PalatWt = Convert.ToDecimal(reader["PalatWt"]),
                ItemCode = $"{reader["ItemCode"]}".Trim(),
            });
        }
        return rows;
    }

    public async Task<List<Dictionary<string, object?>>> RecentAsync(string company, DateTime? from, CancellationToken ct)
    {
        await using var connection = _database.CreateConnection();
        var sql = (from == null ? "SELECT TOP 100" : "SELECT") + """
             transid, sysdate, PartyName, PONO, BailNo, Qty, Wt, InvNo, PACKINGLISTNO, ExciseNo, vVehicleNo,
                ReceivingCompany, Color, PrintLable, ContainerNo, BailCoverWt, Remarks, LoginName
            FROM FIBCDespatch WITH (NOLOCK)
            WHERE CompanyName = @co
            """ + (from == null ? "" : " AND sysdate >= @from") + " ORDER BY transid DESC";
        var args = new List<(string, object?)> { ("@co", Need(company, "Company")) };
        if (from != null) args.Add(("@from", from.Value.Date));
        return await Rows(connection, null, sql, ct, args.ToArray());
    }

    public async Task<List<string>> InternalCompaniesAsync(CancellationToken ct)
    {
        await using var connection = _database.CreateConnection();
        var rows = await Rows(connection, null, "SELECT DISTINCT RTRIM(Firmname) AS name FROM vw_InternalVendor WITH (NOLOCK) WHERE ISNULL(Firmname, '') <> '' ORDER BY 1", ct);
        return rows.Select(r => Str(r["name"])).ToList();
    }

    public async Task<(string Message, string PackingListNo)> SaveAsync(FibcDespatchDocument doc, CancellationToken ct)
    {
        var company = Need(doc.CompanyName, "Company");
        var invoiceNo = (doc.InvoiceNo ?? "").Trim();
        if (invoiceNo.Length == 0) throw new ArgumentException("Please write Invoice Number.");
        var picked = doc.Bails.Where(b => b.TransId > 0).GroupBy(b => b.TransId).Select(g => g.First()).ToList();
        if (picked.Count == 0) throw new ArgumentException("Please select any Row for Despatch");
        var receiving = doc.InternalMove ? (doc.ReceivingCompany ?? "").Trim() : "";
        if (doc.InternalMove && receiving.Length == 0) throw new ArgumentException("Please Select Inter Company Name");
        var date = DateTime.TryParse(doc.DespatchDate, out var parsed) ? parsed.Date : DateTime.Today;
        if (date > DateTime.Today) throw new ArgumentException("Despatch date cannot be after today.");
        var fyStart = new DateTime(DateTime.Today.Month >= 4 ? DateTime.Today.Year : DateTime.Today.Year - 1, 4, 1);

        await using var connection = _database.CreateConnection();
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        string packing;
        List<FibcPendingBail> bails;
        try
        {
            var dup = await Scalar(connection, tx, """
                SELECT COUNT(*) FROM FIBCDespatch WITH (UPDLOCK, HOLDLOCK)
                WHERE CompanyName = @co AND InvNo = @inv AND sysdate BETWEEN @fy AND GETDATE()
                """, ct, ("@co", company), ("@inv", invoiceNo), ("@fy", fyStart));
            if (Convert.ToInt32(dup) > 0) throw new ArgumentException("Invoice Number already exists.");

            bails = await ReadPending(connection, tx, company, date, picked.Select(p => p.TransId).ToList(), ct);
            if (bails.Count != picked.Count) throw new ArgumentException("Some ticked bails are already despatched or are dated after the despatch date. Reload the list.");
            var noItem = bails.FirstOrDefault(b => b.ItemCode.Length == 0);
            if (noItem != null) throw new ArgumentException("Bag item was not found for order " + noItem.MarketingOrdNo + ".");

            packing = await WarehouseTransferPackingList.GenerateAsync(connection, company, ct, tx);
            var exciseNo = int.TryParse(doc.ExciseNo, out var start) && start > 0 ? start : 1;
            var extras = picked.ToDictionary(p => p.TransId);
            foreach (var bail in bails.OrderBy(b => b.BuyerOrdNo, StringComparer.Ordinal).ThenBy(b => b.BailNo, StringComparer.Ordinal))
            {
                var extra = extras[bail.TransId];
                await InsertDespatch(connection, tx, company, date, bail, extra, doc.UserName, invoiceNo, doc.Remarks, doc.Vehicle,
                    receiving, exciseNo++, extra.Colour, doc.ContainerNo, packing, ct);
            }
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }

        foreach (var group in bails.GroupBy(b => b.ItemCode, StringComparer.OrdinalIgnoreCase))
            await _despatch.MoveBagToDespatchAsync(company, BagGodown, group.Key, group.Sum(b => b.BailWt), ct, date);

        foreach (var order in bails.Select(b => b.BuyerOrdNo).Where(o => o.Length > 0).Distinct())
            await FreezeIfDoneAsync(connection, company, order, ct);

        var pcs = bails.Sum(b => b.BailPcs);
        var kg = bails.Sum(b => b.BailWt);
        return ($"FIBC Despatch Entry Saved. Packing list {packing}: {bails.Count} bail(s), {pcs:0.##} pcs, {kg:0.###} kg moved from FIBC Bag Godown to Despatch.", packing);
    }

    static async Task InsertDespatch(SqlConnection connection, SqlTransaction tx, string company, DateTime date, FibcPendingBail bail, FibcDespatchBail extra,
        string? user, string invoiceNo, string? remarks, string? vehicle, string receiving, int exciseNo, string? colour, string? container, string packing, CancellationToken ct)
    {
        await Exec(connection, tx, """
            INSERT INTO FIBCDespatch
                (CompanyName, sysdate, PartyName, PONO, Qty, Wt, BailNo, LoginName, InvNo, Remarks, vVehicleNo,
                 ReceivingCompany, ExciseNo, PrintLable, Color, ContainerNo, PACKINGLISTNO, BailCoverWt)
            VALUES
                (@co, @dt, @party, @po, @pcs, @wt, @bail, @user, @inv, @remarks, @vehicle,
                 @recv, @excise, @label, @color, @container, @pack, @cover)
            """, ct,
            ("@co", company), ("@dt", date), ("@party", bail.PartyName), ("@po", bail.BuyerOrdNo),
            ("@pcs", bail.BailPcs), ("@wt", bail.BailWt), ("@bail", bail.BailNo), ("@user", user ?? ""),
            ("@inv", invoiceNo), ("@remarks", (remarks ?? "").ToUpperInvariant()), ("@vehicle", vehicle ?? ""),
            ("@recv", receiving), ("@excise", exciseNo), ("@label", extra.PrintLabel ?? ""), ("@color", colour ?? ""),
            ("@container", container ?? ""), ("@pack", packing), ("@cover", Num(extra.CoverWt)));
        await Exec(connection, tx, "UPDATE FIBCBailingEntry SET PalatWt = @pallet WHERE TransId = @id AND CompanyName = @co", ct,
            ("@pallet", Num(extra.PalletWt)), ("@id", bail.TransId), ("@co", company));
        await AddPackingLine(connection, tx, packing, bail.ItemCode, bail.BailWt, ct);
    }

    /// <summary>BtnUpdate: header fields on this row and the whole packing list, plus any bails added with Load Bails.</summary>
    public async Task<string> UpdateAsync(FibcUpdateDocument doc, CancellationToken ct)
    {
        var company = Need(doc.CompanyName, "Company");
        var packing = Need(doc.PackingListNo, "Packing list");
        if (doc.InternalMove && string.IsNullOrWhiteSpace(doc.ReceivingCompany)) throw new ArgumentException("Please Select Inter Company Name");
        var receiving = doc.InternalMove ? doc.ReceivingCompany!.Trim() : "";
        var added = doc.AddBails.Where(b => b.TransId > 0).GroupBy(b => b.TransId).Select(g => g.First()).ToList();

        await using var connection = _database.CreateConnection();
        if (await PackingListMappedAsync(connection, null, packing, ct)) throw new ArgumentException(AlreadyInvoiced);
        var entry = (await Rows(connection, null, "SELECT sysdate, InvNo FROM FIBCDespatch WHERE transid = @id AND CompanyName = @co", ct,
            ("@id", doc.TransId), ("@co", company))).FirstOrDefault() ?? throw new ArgumentException("This despatch row no longer exists.");
        var date = DateTime.Parse(Str(entry["sysdate"]));
        if (added.Count > 0 && (DateTime.Today - date).TotalDays > 7)
            throw new ArgumentException("Despatch date is more than 7 days.Updation in packing list is not allowed");

        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        List<FibcPendingBail> bails = new();
        try
        {
            await Exec(connection, tx, """
                UPDATE FIBCDespatch SET InvNo = @inv, Remarks = @remarks, vVehicleNo = @vehicle, PrintLable = @label,
                    ExciseNo = @excise, ContainerNo = @container, BailCoverWt = @cover
                WHERE transid = @id AND CompanyName = @co
                """, ct,
                ("@inv", doc.InvoiceNo ?? ""), ("@remarks", (doc.Remarks ?? "").ToUpperInvariant()), ("@vehicle", doc.Vehicle ?? ""),
                ("@label", doc.PrintLabel ?? ""), ("@excise", int.TryParse(doc.ExciseNo, out var ex) ? ex : (object?)null),
                ("@container", doc.ContainerNo ?? ""), ("@cover", Num(doc.CoverWt)), ("@id", doc.TransId), ("@co", company));
            await Exec(connection, tx, """
                UPDATE FIBCDespatch SET InvNo = @inv, Remarks = @remarks, vVehicleNo = @vehicle, ContainerNo = @container, ReceivingCompany = @recv
                WHERE PACKINGLISTNO = @pack AND CompanyName = @co
                """, ct,
                ("@inv", doc.InvoiceNo ?? ""), ("@remarks", (doc.Remarks ?? "").ToUpperInvariant()), ("@vehicle", doc.Vehicle ?? ""),
                ("@container", doc.ContainerNo ?? ""), ("@recv", receiving), ("@pack", packing), ("@co", company));

            if (added.Count > 0)
            {
                bails = await ReadPending(connection, tx, company, date, added.Select(a => a.TransId).ToList(), ct);
                if (bails.Count != added.Count) throw new ArgumentException("Some ticked bails are already despatched. Reload the list.");
                var noItem = bails.FirstOrDefault(b => b.ItemCode.Length == 0);
                if (noItem != null) throw new ArgumentException("Bag item was not found for order " + noItem.MarketingOrdNo + ".");
                var next = Convert.ToInt32(await Scalar(connection, tx, "SELECT ISNULL(MAX(ISNULL(ExciseNo, 0)), 0) FROM FIBCDespatch WHERE PACKINGLISTNO = @pack", ct, ("@pack", packing)) ?? 0) + 1;
                var extras = added.ToDictionary(a => a.TransId);
                foreach (var bail in bails.OrderBy(b => b.BuyerOrdNo, StringComparer.Ordinal).ThenBy(b => b.BailNo, StringComparer.Ordinal))
                    await InsertDespatch(connection, tx, company, date, bail, extras[bail.TransId], doc.UserName, doc.InvoiceNo ?? "", doc.Remarks,
                        doc.Vehicle, receiving, next++, doc.Colour, doc.ContainerNo, packing, ct);
            }
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }

        foreach (var group in bails.GroupBy(b => b.ItemCode, StringComparer.OrdinalIgnoreCase))
            await _despatch.MoveBagToDespatchAsync(company, BagGodown, group.Key, group.Sum(b => b.BailWt), ct, date);
        return bails.Count > 0
            ? $"FIBC Despatch Entry Updated Succesfully. {bails.Count} bail(s) added to packing list {packing}."
            : "FIBC Despatch Entry Updated Succesfully";
    }

    /// <summary>BtnDelete: only before the packing list is invoiced, and only for a despatch under two days old.</summary>
    public async Task<string> DeleteAsync(string company, int transId, CancellationToken ct)
    {
        var co = Need(company, "Company");
        await using var connection = _database.CreateConnection();
        var row = (await Rows(connection, null, """
            SELECT d.sysdate, d.PartyName, d.PONO, d.BailNo, ISNULL(d.Wt, 0) AS Wt, ISNULL(d.PACKINGLISTNO, '') AS PackingListNo, ISNULL(d.InvNo, '') AS InvNo,
                ISNULL((SELECT TOP 1 ISNULL(NULLIF(RTRIM(b.FGItemCode), ''), (SELECT TOP 1 RTRIM(x.itemcode) FROM Despatch.dbo.MarketingInvItem x WITH (NOLOCK) WHERE x.ItemNO = b.MarketingOrdNo))
                    FROM FIBCBailingEntry b WITH (NOLOCK)
                    WHERE b.CompanyName = d.CompanyName AND b.PartyName = d.PartyName AND b.BuyerOrdNo = d.PONO AND b.BailNo = d.BailNo), '') AS ItemCode
            FROM FIBCDespatch d WITH (NOLOCK)
            WHERE d.transid = @id AND d.CompanyName = @co
            """, ct, ("@id", transId), ("@co", co))).FirstOrDefault() ?? throw new ArgumentException("This despatch row no longer exists.");
        var packing = Str(row["PackingListNo"]);
        if (await PackingListMappedAsync(connection, null, packing, ct)) throw new ArgumentException("Invoice is already Generated.\nYou can't delete this Record");
        var date = DateTime.Parse(Str(row["sysdate"]));
        var days = (DateTime.Now - date).TotalDays;
        if (days >= 2) throw new ArgumentException($"Invoice is {Math.Round(days, 0)} Days old.\nOnly 1 days old Invoice you can change");

        var item = Str(row["ItemCode"]);
        var kg = Dec(row["Wt"]);
        await using (var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct))
        {
            await Exec(connection, tx, "DELETE FROM FIBCDespatch WHERE transid = @id AND CompanyName = @co", ct, ("@id", transId), ("@co", co));
            if (item.Length > 0) await RemovePackingLine(connection, tx, packing, item, kg, ct);
            await tx.CommitAsync(ct);
        }
        if (item.Length > 0) await _despatch.MoveDespatchBackToBagAsync(co, BagGodown, item, kg, ct, date);
        return $"FIBC Despatch Entry Deleted Succesfully. Bail {Str(row["BailNo"])} is back on FIBC Bag Godown and on the pending list.";
    }

    /// <summary>btnRefresh (Re-Number): excise numbers again from the lowest one, in order of buyer order and bail.</summary>
    public async Task<string> RenumberAsync(string company, string packingList, CancellationToken ct)
    {
        var co = Need(company, "Company");
        var packing = Need(packingList, "Packing list");
        await using var connection = _database.CreateConnection();
        if (await PackingListMappedAsync(connection, null, packing, ct)) throw new ArgumentException(AlreadyInvoiced);
        await Exec(connection, null, """
            DECLARE @start int = (SELECT ISNULL(MIN(ExciseNo), 0) FROM FIBCDespatch WHERE PACKINGLISTNO = @pack AND CompanyName = @co);
            IF @start = 0 SET @start = 1;
            WITH ordered AS (
                SELECT ExciseNo, ROW_NUMBER() OVER (ORDER BY CompanyName, PONO, BailNo) - 1 AS n
                FROM FIBCDespatch WHERE PACKINGLISTNO = @pack AND CompanyName = @co)
            UPDATE ordered SET ExciseNo = @start + n;
            """, ct, ("@pack", packing), ("@co", co));
        return "Re-Numbering done for Packing List :" + packing;
    }

    /// <summary>button1 (Update Inv No) and button3 (Update Internal): the whole packing list at once.</summary>
    public async Task<string> UpdatePackingListAsync(string company, string packingList, string? invoiceNo, string? receivingCompany, CancellationToken ct)
    {
        var co = Need(company, "Company");
        var packing = Need(packingList, "Packing list");
        await using var connection = _database.CreateConnection();
        if (invoiceNo != null)
        {
            await Exec(connection, null, "UPDATE FIBCDespatch SET InvNo = @inv WHERE PackingListNo = @pack AND CompanyName = @co", ct,
                ("@inv", invoiceNo.Trim()), ("@pack", packing), ("@co", co));
            return "Invoice No updated successfully";
        }
        await Exec(connection, null, "UPDATE FIBCDespatch SET ReceivingCompany = @recv WHERE PackingListNo = @pack AND CompanyName = @co", ct,
            ("@recv", (receivingCompany ?? "").Trim()), ("@pack", packing), ("@co", co));
        return "Internal Despatch company updated successfully";
    }

    /// <summary>chkbailtransfer: FIBC orders with bags still to despatch, as the desktop form lists them.</summary>
    public async Task<List<Dictionary<string, object?>>> TransferOrdersAsync(string company, CancellationToken ct)
    {
        var co = Need(company, "Company");
        await using var connection = _database.CreateConnection();
        return await Rows(connection, null, """
            SELECT v.ItemNo AS MarketingOrdNo, v.BuyerOrderNo AS PONO, (ISNULL(v.Qty, 0) - ISNULL(FD.PQty, 0)) AS BagPcs, v.BuyerName AS PartyName
            FROM Despatch.dbo.vw_ProductionCompAndMarkInvNo v WITH (NOLOCK)
            LEFT JOIN (
                SELECT FD.PONO, ISNULL(SUM(FD.Qty), 0) AS PQty FROM FIBCDespatch FD WITH (NOLOCK)
                WHERE CompanyName = @co GROUP BY FD.PONO
            ) FD ON FD.PONO = v.BuyerOrderNo
            WHERE v.ItemNo IS NOT NULL AND v.Deptt IN ('Big Bags', 'FIBC')
              AND (v.CompanyName = @co OR v.ProductionCompanyName = @co)
              AND (ISNULL(v.Qty, 0) - ISNULL(FD.PQty, 0)) > 0
            ORDER BY v.BuyerName
            """, ct, ("@co", co));
    }

    /// <summary>btnbailtransfer: ticked pending bails move to another order with new bail numbers.</summary>
    public async Task<string> TransferAsync(FibcTransferDocument doc, CancellationToken ct)
    {
        var co = Need(doc.CompanyName, "Company");
        var party = Need(doc.PartyName, "Party name");
        var po = Need(doc.BuyerOrdNo, "Buyer ord no");
        var mkt = Need(doc.MarketingOrdNo, "Marketing ord no");
        var ids = doc.TransIds.Where(id => id > 0).Distinct().ToList();
        if (ids.Count == 0) throw new ArgumentException("Tick the bails to transfer.");
        var date = DateTime.TryParse(doc.TransferDate, out var parsed) ? parsed.Date : DateTime.Today;

        await using var connection = _database.CreateConnection();
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        var moved = new List<string>();
        try
        {
            var bails = await ReadPending(connection, tx, co, DateTime.Today, ids, ct);
            if (bails.Count != ids.Count) throw new ArgumentException("Some ticked bails are already despatched. Reload the list.");
            var newItem = Str(await Scalar(connection, tx, "SELECT TOP 1 ISNULL(itemcode, '') FROM Despatch.dbo.MarketingInvItem WHERE ItemNO = @m", ct, ("@m", mkt)));
            var last = Convert.ToInt32(await Scalar(connection, tx,
                "SELECT TOP 1 ISNULL(IndexNo, 0) FROM FIBCBailingEntry WITH (UPDLOCK) WHERE BuyerOrdNo = @po AND CompanyName = @co ORDER BY IndexNo DESC", ct,
                ("@po", po), ("@co", co)) ?? 0);
            var code = Str(await Scalar(connection, tx, "SELECT IndentCode FROM FactoryInfo WHERE name = @co", ct, ("@co", co)));
            foreach (var bail in bails)
            {
                var oldItem = Str(await Scalar(connection, tx, "SELECT TOP 1 ISNULL(itemcode, '') FROM Despatch.dbo.MarketingInvItem WHERE ItemNO = @m", ct, ("@m", bail.MarketingOrdNo)));
                if (!string.Equals(oldItem, newItem, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException($"Item mismatch issue for BailNo: {bail.BailNo} of OrderNo: {bail.BuyerOrdNo}");
                last++;
                var newBail = code + "-BAIL-" + last;
                await Exec(connection, tx, """
                    UPDATE FIBCBailingEntry SET PartyName = @party, BailNo = @bail, BuyerOrdNo = @po, MarketingOrdNo = @mkt, IndexNo = @idx
                    WHERE TransId = @id AND CompanyName = @co
                    """, ct, ("@party", party), ("@bail", newBail), ("@po", po), ("@mkt", mkt), ("@idx", last), ("@id", bail.TransId), ("@co", co));
                await Exec(connection, tx, """
                    INSERT INTO FIBCBailTransfer (CompanyName, Transferdt, Old_PartyName, Old_BuyerOrdNo, Old_MarketingOrdNo, Old_BailNo,
                        New_PartyName, New_BuyerOrdNo, New_MarketingOrdNo, New_BailNo, username)
                    VALUES (@co, @dt, @oparty, @opo, @omkt, @obail, @party, @po, @mkt, @bail, @user)
                    """, ct, ("@co", co), ("@dt", date), ("@oparty", bail.PartyName), ("@opo", bail.BuyerOrdNo), ("@omkt", bail.MarketingOrdNo),
                    ("@obail", bail.BailNo), ("@party", party), ("@po", po), ("@mkt", mkt), ("@bail", newBail), ("@user", doc.UserName ?? ""));
                moved.Add($"{bail.BailNo} → {newBail}");
            }
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
        return "Bails Transffered Sucessfully. " + string.Join(", ", moved);
    }

    static async Task FreezeIfDoneAsync(SqlConnection connection, string company, string buyerOrder, CancellationToken ct)
    {
        await Exec(connection, null, """
            IF OBJECT_ID('dbo.vw_marketingorderstatus') IS NOT NULL
               AND OBJECT_ID('Despatch.dbo.Vw_MarketingInvoice') IS NOT NULL
               AND OBJECT_ID('Despatch.dbo.FreezeMarketingOrder') IS NOT NULL
            EXEC sp_executesql N'
                IF EXISTS (SELECT 1 FROM dbo.vw_marketingorderstatus WHERE pono = @po AND companyname = @co AND orderqty - dispatchqty <= 0)
                BEGIN
                    DECLARE @mk varchar(100) = (SELECT TOP 1 MarketingInvNo FROM Despatch.dbo.Vw_MarketingInvoice WHERE BuyerOrderNo = @po AND companyname = @co);
                    IF ISNULL(@mk, '''') <> ''''
                       AND NOT EXISTS (SELECT 1 FROM Despatch.dbo.FreezeMarketingOrder WHERE OrderNo = @po AND companyname = @co)
                        INSERT INTO Despatch.dbo.FreezeMarketingOrder (orderno, sysdate, companyname) VALUES (@mk, GETDATE(), @co);
                END', N'@po varchar(100), @co varchar(150)', @po = @po, @co = @co;
            """, ct, ("@po", buyerOrder), ("@co", company));
    }
}

public class FibcPendingBail
{
    public int TransId { get; set; }
    public string SysDate { get; set; } = "";
    public string PartyName { get; set; } = "";
    public string MarketingOrdNo { get; set; } = "";
    public string BuyerOrdNo { get; set; } = "";
    public string BailNo { get; set; } = "";
    public decimal BailPcs { get; set; }
    public decimal BailWt { get; set; }
    public decimal PalatWt { get; set; }
    public string ItemCode { get; set; } = "";
}

public class FibcDespatchDocument
{
    public string? CompanyName { get; set; }
    public string? DespatchDate { get; set; }
    public string? InvoiceNo { get; set; }
    public string? ExciseNo { get; set; }
    public string? Vehicle { get; set; }
    public string? Remarks { get; set; }
    public string? ContainerNo { get; set; }
    public bool InternalMove { get; set; }
    public string? ReceivingCompany { get; set; }
    public string? UserName { get; set; }
    public List<FibcDespatchBail> Bails { get; set; } = new();
}

public class FibcDespatchBail
{
    public int TransId { get; set; }
    public string? PalletWt { get; set; }
    public string? CoverWt { get; set; }
    public string? PrintLabel { get; set; }
    public string? Colour { get; set; }
}

public class FibcUpdateDocument
{
    public string? CompanyName { get; set; }
    public int TransId { get; set; }
    public string? PackingListNo { get; set; }
    public string? InvoiceNo { get; set; }
    public string? Remarks { get; set; }
    public string? Vehicle { get; set; }
    public string? PrintLabel { get; set; }
    public string? ExciseNo { get; set; }
    public string? ContainerNo { get; set; }
    public string? CoverWt { get; set; }
    public string? Colour { get; set; }
    public bool InternalMove { get; set; }
    public string? ReceivingCompany { get; set; }
    public string? UserName { get; set; }
    public List<FibcDespatchBail> AddBails { get; set; } = new();
}

public class FibcTransferDocument
{
    public string? CompanyName { get; set; }
    public string? TransferDate { get; set; }
    public string? PartyName { get; set; }
    public string? BuyerOrdNo { get; set; }
    public string? MarketingOrdNo { get; set; }
    public string? UserName { get; set; }
    public List<int> TransIds { get; set; } = new();
}
