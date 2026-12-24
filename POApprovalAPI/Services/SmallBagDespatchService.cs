using System.Data;
using Microsoft.Data.SqlClient;
using static POApprovalAPI.Services.BagDespatchShared;

namespace POApprovalAPI.Services;

/// <summary>
/// FrmSmallBagBailForDespatch. Pending bails are the remaining pcs and weight per bail as sp_Prod_SB_DispatchBail returns them;
/// pcs and weight can be cut down before saving, so one bail can go out over several despatches.
/// </summary>
public class SmallBagDespatchService
{
    const string BagGodown = "Small Bag Godown";
    private readonly DatabaseService _database;
    private readonly InvoiceRuleDespatchService _despatch;

    public SmallBagDespatchService(DatabaseService database, InvoiceRuleDespatchService despatch)
    {
        _database = database;
        _despatch = despatch;
    }

    const string PendingSql = """
        SELECT * FROM (
            SELECT SB.SysDate, SB.PartyName, SB.MarketingOrdNo, SB.BuyerOrdNo, SB.BailNo,
                CAST(SB.PCS AS float) - ISNULL(SUM(d.PCS), 0) AS BailPcs, CAST(SB.Weight AS float) - ISNULL(SUM(d.Weight), 0) AS BailWt,
                ISNULL(SB.PalatWt, 0) AS PalatWt, SB.ProductionSmallBagEntryID AS TransId, ISNULL(SO.BagSize, '') AS BagSize, ISNULL(SO.Remark, '') AS Remark,
                SB.IndexNo, ISNULL(SB.InternalBailNo, '') AS InternalBailNo,
                ISNULL(NULLIF(RTRIM(SB.FGItemCode), ''), ISNULL((SELECT TOP 1 RTRIM(x.itemcode) FROM Despatch.dbo.MarketingInvItem x WITH (NOLOCK) WHERE x.ItemNO = SB.MarketingOrdNo), '')) AS ItemCode
            FROM SmallBagBaillingEntry SB WITH (NOLOCK)
            LEFT JOIN SmallBagBailForDespatch d WITH (NOLOCK)
                ON SB.BuyerOrdNo = d.BuyerOrdNo AND SB.PartyName = d.PartyName AND SB.MarketingOrdNo = d.MarketingOrdNo
               AND SB.CompanyName = d.CompanyName AND SB.BailNo = d.BailNo
            LEFT JOIN SmallBagPartyOrderMaster SO WITH (NOLOCK)
                ON SO.CompanyName = SB.CompanyName AND SB.PartyName = SO.PartyName AND SB.MarketingOrdNo = SO.MarketingOrdNo
            WHERE SB.CompanyName = @co {0}
              AND SB.MarketingOrdNo NOT IN (SELECT MarketingOrdNo FROM SmallBagPartyOrderMaster WITH (NOLOCK) WHERE isfreeze = 'yes' AND MarketingOrdNo IS NOT NULL)
            GROUP BY SB.SysDate, SB.PartyName, SB.MarketingOrdNo, SB.BuyerOrdNo, SB.BailNo, SB.PCS, SB.Weight, SB.PalatWt,
                SB.ProductionSmallBagEntryID, SO.BagSize, SO.Remark, SB.IndexNo, SB.InternalBailNo, SB.FGItemCode
        ) a WHERE a.BailPcs > 0
        ORDER BY SysDate, PartyName, MarketingOrdNo, IndexNo, BailNo, BuyerOrdNo
        """;

    public async Task<List<string>> PartiesAsync(string company, CancellationToken ct)
    {
        await using var connection = _database.CreateConnection();
        var rows = await Rows(connection, null,
            "SELECT DISTINCT RTRIM(PartyName) AS PartyName FROM SmallBagBaillingEntry WITH (NOLOCK) WHERE CompanyName = @co AND ISNULL(PartyName, '') <> '' ORDER BY 1",
            ct, ("@co", Need(company, "Company")));
        return rows.Select(r => Str(r["PartyName"])).ToList();
    }

    public async Task<List<Dictionary<string, object?>>> PendingAsync(string company, IReadOnlyList<string> parties, CancellationToken ct)
    {
        await using var connection = _database.CreateConnection();
        return await ReadPending(connection, null, Need(company, "Company"), parties, null, ct);
    }

    static Task<List<Dictionary<string, object?>>> ReadPending(SqlConnection connection, SqlTransaction? tx, string company,
        IReadOnlyList<string>? parties, IReadOnlyList<int>? ids, CancellationToken ct)
    {
        var args = new List<(string, object?)> { ("@co", company) };
        var filter = "";
        if (parties is { Count: > 0 })
        {
            filter += " AND SB.PartyName IN (" + string.Join(",", parties.Select((_, i) => "@p" + i)) + ")";
            args.AddRange(parties.Select((p, i) => ("@p" + i, (object?)p)));
        }
        if (ids != null)
        {
            filter += ids.Count == 0 ? " AND 1 = 0" : " AND SB.ProductionSmallBagEntryID IN (" + string.Join(",", ids.Select((_, i) => "@id" + i)) + ")";
            args.AddRange(ids.Select((id, i) => ("@id" + i, (object?)id)));
        }
        return Rows(connection, tx, string.Format(PendingSql, filter), ct, args.ToArray());
    }

    public async Task<List<Dictionary<string, object?>>> RecentAsync(string company, DateTime asOf, CancellationToken ct)
    {
        await using var connection = _database.CreateConnection();
        return await Rows(connection, null, """
            SELECT d.TransId, d.SysDate, d.PartyName, d.MarketingOrdNo, d.BuyerOrdNo, d.BailNo, d.PCS, d.Weight, d.InvNo, d.Remarks, d.PACKINGLISTNO,
                ISNULL(d.ReceivingCompany, '') AS ReceivingCompany, ISNULL(b.ProductionSmallBagEntryID, 0) AS BagEntryId
            FROM SmallBagBailForDespatch d WITH (NOLOCK)
            OUTER APPLY (
                SELECT TOP 1 s.ProductionSmallBagEntryID FROM SmallBagBaillingEntry s WITH (NOLOCK)
                WHERE s.CompanyName = d.CompanyName AND s.PartyName = d.PartyName AND s.MarketingOrdNo = d.MarketingOrdNo
                  AND s.BuyerOrdNo = d.BuyerOrdNo AND s.BailNo = d.BailNo
            ) b
            WHERE d.CompanyName = @co AND d.Deppt = 'Small Bag' AND d.SysDate >= @from
            ORDER BY d.TransId DESC
            """, ct, ("@co", Need(company, "Company")), ("@from", new DateTime(asOf.Year, asOf.Month, 1)));
    }

    public async Task<(string Message, string PackingListNo)> SaveAsync(SmallBagDespatchDocument doc, CancellationToken ct)
    {
        var company = Need(doc.CompanyName, "Company");
        var invoiceNo = (doc.InvoiceNo ?? "").Trim();
        if (invoiceNo.Length == 0) throw new ArgumentException("Please enter Inv No..");
        var receiving = doc.InternalMove ? (doc.ReceivingCompany ?? "").Trim() : "";
        if (doc.InternalMove && receiving.Length == 0) throw new ArgumentException("Please Select Inter Company Name");
        var date = DateTime.TryParse(doc.DespatchDate, out var parsed) ? parsed.Date : DateTime.Today;
        if (date > DateTime.Today) throw new ArgumentException("Despatch date cannot be after today.");

        await using var connection = _database.CreateConnection();
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        string packing;
        List<Line> lines;
        try
        {
            lines = await CheckLines(connection, tx, company, doc.Bails, ct);
            if (lines.Count == 0) throw new ArgumentException("Tick at least one bail to despatch.");
            packing = await WarehouseTransferPackingList.GenerateAsync(connection, company, ct, tx);
            foreach (var line in lines)
                await Insert(connection, tx, company, date, line, doc.Remarks, invoiceNo, packing, receiving, ct);
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
        await MoveOut(company, lines, date, ct);
        return ($"Data Saved Succesfully. Packing list {packing}: {lines.Count} bail(s), {lines.Sum(l => l.Pcs):0.##} pcs, {lines.Sum(l => l.Kg):0.###} kg moved from Small Bag Godown to Despatch.", packing);
    }

    /// <summary>BtnUpdate: the edited row is replaced by the ticked grid rows (its own bail with new pcs/wt, plus any loaded bails).</summary>
    public async Task<string> UpdateAsync(SmallBagUpdateDocument doc, CancellationToken ct)
    {
        var company = Need(doc.CompanyName, "Company");
        if ((doc.InvoiceNo ?? "").Trim().Length == 0) throw new ArgumentException("Please enter Inv No..");
        var receiving = doc.InternalMove ? (doc.ReceivingCompany ?? "").Trim() : "";
        if (doc.InternalMove && receiving.Length == 0) throw new ArgumentException("Please Select Inter Company Name");

        await using var connection = _database.CreateConnection();
        var old = await ReadSaved(connection, company, doc.TransId, ct);
        var packing = Str(old["PACKINGLISTNO"]);
        if (await PackingListMappedAsync(connection, null, packing, ct)) throw new ArgumentException("Invoice is already Generated.\nYou can't delete this Record");
        var date = DateTime.Parse(Str(old["SysDate"]));
        var loaded = doc.Bails.Any(b => b.TransId != Convert.ToInt32(old["BagEntryId"] ?? 0));
        if (loaded && (DateTime.Today - date).TotalDays > 7)
            throw new ArgumentException("Despatch date is more than 7 days.Updation in packing list is not allowed");

        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        List<Line> lines;
        try
        {
            await Exec(connection, tx, "DELETE FROM SmallBagBailForDespatch WHERE TransId = @id AND Deppt = 'Small Bag'", ct, ("@id", doc.TransId));
            var oldItem = Str(old["ItemCode"]);
            if (oldItem.Length > 0) await RemovePackingLine(connection, tx, packing, oldItem, Dec(old["Weight"]), ct);
            lines = await CheckLines(connection, tx, company, doc.Bails, ct);
            foreach (var line in lines)
                await Insert(connection, tx, company, date, line, doc.Remarks, doc.InvoiceNo!.Trim(), packing, receiving, ct);
            await Exec(connection, tx, """
                UPDATE SmallBagBailForDespatch SET InvNo = @inv, Remarks = @remarks, MainRemarks = @remarks, ReceivingCompany = @recv
                WHERE PACKINGLISTNO = @pack AND CompanyName = @co AND Deppt = 'Small Bag'
                """, ct, ("@inv", doc.InvoiceNo!.Trim()), ("@remarks", doc.Remarks ?? ""), ("@recv", receiving), ("@pack", packing), ("@co", company));
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
        var oldKg = Dec(old["Weight"]);
        if (Str(old["ItemCode"]).Length > 0 && oldKg > 0)
            await _despatch.MoveDespatchBackToBagAsync(company, BagGodown, Str(old["ItemCode"]), oldKg, ct, date);
        await MoveOut(company, lines, date, ct);
        return lines.Count == 0
            ? "Data Saved Succesfully. Nothing was ticked, so the row was removed from packing list " + packing + "."
            : $"Data Saved Succesfully. Packing list {packing} now carries {lines.Count} updated bail row(s).";
    }

    public async Task<string> DeleteAsync(string company, int transId, CancellationToken ct)
    {
        var co = Need(company, "Company");
        await using var connection = _database.CreateConnection();
        var old = await ReadSaved(connection, co, transId, ct);
        var packing = Str(old["PACKINGLISTNO"]);
        if (await PackingListMappedAsync(connection, null, packing, ct)) throw new ArgumentException("Invoice is already Generated.\nYou can't delete this Record");
        var item = Str(old["ItemCode"]);
        var kg = Dec(old["Weight"]);
        await using (var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct))
        {
            await Exec(connection, tx, "DELETE FROM SmallBagBailForDespatch WHERE Deppt = 'Small Bag' AND TransId = @id", ct, ("@id", transId));
            if (item.Length > 0) await RemovePackingLine(connection, tx, packing, item, kg, ct);
            await tx.CommitAsync(ct);
        }
        if (item.Length > 0 && kg > 0) await _despatch.MoveDespatchBackToBagAsync(co, BagGodown, item, kg, ct, DateTime.Parse(Str(old["SysDate"])));
        return $"Data Deleted Succesfully. Bail {Str(old["BailNo"])} is back on Small Bag Godown and on the pending list.";
    }

    /// <summary>btninup: the internal-despatch company for the whole packing list.</summary>
    public async Task<string> UpdateInternalAsync(string company, string packingList, string? receivingCompany, CancellationToken ct)
    {
        var co = Need(company, "Company");
        var packing = Need(packingList, "Packing list");
        await using var connection = _database.CreateConnection();
        if (await PackingListMappedAsync(connection, null, packing, ct)) throw new ArgumentException(AlreadyInvoiced);
        await Exec(connection, null, "UPDATE SmallBagBailForDespatch SET ReceivingCompany = @recv WHERE PackingListNo = @pack AND CompanyName = @co", ct,
            ("@recv", (receivingCompany ?? "").Trim()), ("@pack", packing), ("@co", co));
        return "Internal Despatch company updated successfully";
    }

    static async Task<Dictionary<string, object?>> ReadSaved(SqlConnection connection, string company, int transId, CancellationToken ct)
        => (await Rows(connection, null, """
            SELECT d.TransId, d.SysDate, d.BailNo, ISNULL(d.Weight, 0) AS Weight, ISNULL(d.PACKINGLISTNO, '') AS PACKINGLISTNO,
                ISNULL(b.ProductionSmallBagEntryID, 0) AS BagEntryId,
                ISNULL(NULLIF(RTRIM(b.FGItemCode), ''), ISNULL((SELECT TOP 1 RTRIM(x.itemcode) FROM Despatch.dbo.MarketingInvItem x WITH (NOLOCK) WHERE x.ItemNO = d.MarketingOrdNo), '')) AS ItemCode
            FROM SmallBagBailForDespatch d WITH (NOLOCK)
            OUTER APPLY (
                SELECT TOP 1 s.ProductionSmallBagEntryID, s.FGItemCode FROM SmallBagBaillingEntry s WITH (NOLOCK)
                WHERE s.CompanyName = d.CompanyName AND s.PartyName = d.PartyName AND s.MarketingOrdNo = d.MarketingOrdNo
                  AND s.BuyerOrdNo = d.BuyerOrdNo AND s.BailNo = d.BailNo
            ) b
            WHERE d.TransId = @id AND d.CompanyName = @co AND d.Deppt = 'Small Bag'
            """, ct, ("@id", transId), ("@co", company))).FirstOrDefault()
           ?? throw new ArgumentException("This despatch row no longer exists.");

    sealed record Line(Dictionary<string, object?> Bail, decimal Pcs, decimal Kg, decimal Pallet)
    {
        public string Item => Str(Bail["ItemCode"]);
    }

    static async Task<List<Line>> CheckLines(SqlConnection connection, SqlTransaction tx, string company, List<SmallBagDespatchBail> picked, CancellationToken ct)
    {
        var wanted = picked.Where(b => b.TransId > 0).GroupBy(b => b.TransId).Select(g => g.First()).ToList();
        var pending = (await ReadPending(connection, tx, company, null, wanted.Select(b => b.TransId).ToList(), ct))
            .ToDictionary(r => Convert.ToInt32(r["TransId"]));
        var lines = new List<Line>();
        foreach (var pick in wanted)
        {
            if (!pending.TryGetValue(pick.TransId, out var bail))
                throw new ArgumentException("A ticked bail is already fully despatched. Reload the list.");
            var bailNo = Str(bail["BailNo"]);
            var pcs = Num(pick.Pcs);
            var kg = Num(pick.Weight);
            if (pcs <= 0 || kg <= 0) throw new ArgumentException($"Enter pcs and weight for bail {bailNo}.");
            if (pcs > Dec(bail["BailPcs"])) throw new ArgumentException($"Bail {bailNo} has only {Dec(bail["BailPcs"]):0.##} pcs left to despatch.");
            if (kg > Dec(bail["BailWt"]) + 0.001m) throw new ArgumentException($"Bail {bailNo} has only {Dec(bail["BailWt"]):0.###} kg left to despatch.");
            if (Str(bail["ItemCode"]).Length == 0) throw new ArgumentException("Bag item was not found for order " + Str(bail["MarketingOrdNo"]) + ".");
            lines.Add(new Line(bail, pcs, kg, Num(pick.PalletWt)));
        }
        return lines;
    }

    static async Task Insert(SqlConnection connection, SqlTransaction tx, string company, DateTime date, Line line, string? remarks,
        string invoiceNo, string packing, string receiving, CancellationToken ct)
    {
        await Exec(connection, tx, """
            INSERT INTO SmallBagBailForDespatch
                (BailNo, CompanyName, PartyName, MarketingOrdNo, PCS, Weight, SysDate, Remarks, InvNo, Deppt, PalatWt, MainRemarks, BuyerOrdNo, PACKINGLISTNO, ReceivingCompany)
            VALUES (@bail, @co, @party, @mkt, @pcs, @wt, @dt, @remarks, @inv, 'Small Bag', @pallet, @remarks, @po, @pack, @recv)
            """, ct,
            ("@bail", Str(line.Bail["BailNo"])), ("@co", company), ("@party", Str(line.Bail["PartyName"])), ("@mkt", Str(line.Bail["MarketingOrdNo"])),
            ("@pcs", (int)Math.Round(line.Pcs)), ("@wt", line.Kg), ("@dt", date), ("@remarks", remarks ?? ""), ("@inv", invoiceNo),
            ("@pallet", line.Pallet), ("@po", Str(line.Bail["BuyerOrdNo"])), ("@pack", packing), ("@recv", receiving));
        await AddPackingLine(connection, tx, packing, line.Item, line.Kg, ct);
    }

    async Task MoveOut(string company, List<Line> lines, DateTime date, CancellationToken ct)
    {
        foreach (var group in lines.GroupBy(l => l.Item, StringComparer.OrdinalIgnoreCase))
            await _despatch.MoveBagToDespatchAsync(company, BagGodown, group.Key, group.Sum(l => l.Kg), ct, date);
    }
}

public class SmallBagDespatchDocument
{
    public string? CompanyName { get; set; }
    public string? DespatchDate { get; set; }
    public string? InvoiceNo { get; set; }
    public string? Remarks { get; set; }
    public bool InternalMove { get; set; }
    public string? ReceivingCompany { get; set; }
    public List<SmallBagDespatchBail> Bails { get; set; } = new();
}

public class SmallBagUpdateDocument : SmallBagDespatchDocument
{
    public int TransId { get; set; }
}

public class SmallBagDespatchBail
{
    public int TransId { get; set; }
    public string? Pcs { get; set; }
    public string? Weight { get; set; }
    public string? PalletWt { get; set; }
}
