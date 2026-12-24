using System.Data;
using Microsoft.Data.SqlClient;
using POApprovalAPI.Models;

namespace POApprovalAPI.Services;

public partial class WarehouseTransferService
{
    const string SmallBagGodown = "Small Bag Godown";
    const string SmallBagPlant = "Small Bag";
    const string SmallBagWipName = "Small Bags WIP";

    public async Task<object> GetSmallBagBailSetupAsync(
        string companyName, string? buyerOrderNo, string? partyName, DateTime? searchDate, CancellationToken ct)
    {
        var company = (companyName ?? "").Trim();
        if (company.Length == 0) throw new ArgumentException("Company is required.");
        var order = (buyerOrderNo ?? "").Trim();
        var party = (partyName ?? "").Trim();

        await using var connection = _database.CreateConnection();
        var parties = new Dictionary<string, Dictionary<string, HashSet<string>>>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"
SELECT buyername, buyerorderno, ItemNO
FROM Despatch.dbo.vw_ProductionCompAndMarkInvNo WITH (NOLOCK)
WHERE ProductionCompanyName = @co
  AND buyername IS NOT NULL AND LTRIM(RTRIM(buyername)) <> ''";
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var name = reader.GetString(0).Trim();
                var buyerOrder = reader.IsDBNull(1) ? "" : reader.GetString(1).Trim();
                var invoice = reader.IsDBNull(2) ? "" : reader.GetString(2).Trim();
                if (!parties.TryGetValue(name, out var orders))
                    parties[name] = orders = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
                if (!orders.TryGetValue(buyerOrder, out var invoices))
                    orders[buyerOrder] = invoices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (invoice.Length > 0) invoices.Add(invoice);
            }
        }

        var indent = "";
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "SELECT TOP 1 ISNULL(IndentCode, '') FROM FactoryInfo WHERE Name = @co";
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            indent = Convert.ToString(await cmd.ExecuteScalarAsync(ct))?.Trim() ?? "";
        }

        var nextIndex = 1;
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"
SELECT ISNULL(MAX(IndexNo), 0) + 1
FROM SmallBagBaillingEntry
WHERE CompanyName = @co
  AND (@bo = '' OR BuyerOrdNo = @bo)
  AND (@party = '' OR PartyName = @party)";
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            cmd.Parameters.Add("@bo", SqlDbType.VarChar, 100).Value = order;
            cmd.Parameters.Add("@party", SqlDbType.VarChar, 150).Value = party;
            nextIndex = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
            if (nextIndex < 1) nextIndex = 1;
        }

        var wip = await FindItemAsync(connection, null, company, SmallBagWipName, ct);
        double wipKg = 0;
        if (wip.Code.Length > 0)
        {
            await using var wipCmd = connection.CreateCommand();
            wipCmd.CommandText = @"
SELECT ISNULL(SUM(StkInHand), 0) FROM WareHouse
WHERE CompanyName = @co AND WareHouseName = @wh AND ItemCode = @ic";
            wipCmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            wipCmd.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = SmallBagGodown;
            wipCmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = wip.Code;
            wipKg = Convert.ToDouble(await wipCmd.ExecuteScalarAsync(ct));
        }

        var fg = await ResolveSmallBagFgAsync(connection, null, company, order, "", ct);

        var recent = new List<object>();
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = @"
SELECT TOP 50 BailNo, PCS, Weight, PalatWt, AvgBagWt, PartyName, BuyerOrdNo, MarketingOrdNo,
       CONVERT(varchar(10), SysDate, 23), vShift, ProductionSmallBagEntryID, FGItemCode
FROM SmallBagBaillingEntry
WHERE CompanyName = @co
  AND (@party = '' OR PartyName = @party)
  AND (@bo = '' OR BuyerOrdNo = @bo)
  AND (@day IS NULL OR CAST(SysDate AS date) = @day)
ORDER BY ProductionSmallBagEntryID DESC";
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            cmd.Parameters.Add("@party", SqlDbType.VarChar, 150).Value = party;
            cmd.Parameters.Add("@bo", SqlDbType.VarChar, 100).Value = order;
            cmd.Parameters.Add("@day", SqlDbType.Date).Value = searchDate.HasValue ? searchDate.Value.Date : DBNull.Value;
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                recent.Add(new
                {
                    bailNo = reader.IsDBNull(0) ? "" : reader.GetString(0).Trim(),
                    bailPcs = reader.IsDBNull(1) ? 0d : Convert.ToDouble(reader.GetValue(1)),
                    bailWt = reader.IsDBNull(2) ? 0d : Convert.ToDouble(reader.GetValue(2)),
                    palletWt = reader.IsDBNull(3) ? 0d : Convert.ToDouble(reader.GetValue(3)),
                    avgBagWt = reader.IsDBNull(4) ? 0d : Convert.ToDouble(reader.GetValue(4)),
                    partyName = reader.IsDBNull(5) ? "" : reader.GetString(5).Trim(),
                    buyerOrderNo = reader.IsDBNull(6) ? "" : reader.GetString(6).Trim(),
                    marketingOrderNo = reader.IsDBNull(7) ? "" : reader.GetString(7).Trim(),
                    date = reader.IsDBNull(8) ? "" : reader.GetString(8),
                    shift = reader.IsDBNull(9) ? "" : reader.GetString(9).Trim(),
                    transId = reader.IsDBNull(10) ? 0 : Convert.ToInt32(reader.GetValue(10)),
                    fgItemCode = reader.IsDBNull(11) ? "" : reader.GetString(11).Trim(),
                });
            }
        }

        return new
        {
            parties = parties.OrderBy(p => p.Key).Select(p => new
            {
                name = p.Key,
                orders = p.Value.OrderBy(o => o.Key).Select(o => new
                {
                    orderNo = o.Key,
                    invoices = o.Value.OrderBy(i => i).ToList(),
                }).ToList(),
            }).ToList(),
            nextBailNo = indent.Length == 0 ? "" : $"{indent}-BAIL-{nextIndex:00}",
            nextIndex,
            recent,
            wipKg,
            wipItemCode = wip.Code,
            fgItemCode = fg.Code,
            fgItemName = fg.Name,
        };
    }

    public async Task<WarehouseTransferExecuteResponse> BailSmallBagAsync(SmallBagBailRequest request, CancellationToken ct)
    {
        var company = (request.CompanyName ?? "").Trim();
        var party = (request.PartyName ?? "").Trim();
        var buyerOrder = (request.BuyerOrderNo ?? "").Trim();
        var marketing = (request.MarketingOrderNo ?? "").Trim();
        var shift = string.IsNullOrWhiteSpace(request.Shift) ? "A" : request.Shift.Trim();
        var user = string.IsNullOrWhiteSpace(request.Username) ? "tester" : request.Username.Trim();
        var when = request.BailDate == default ? DateTime.Today : request.BailDate.Date;
        var lines = request.Lines.Where(l => l.BailWt > 0 || l.BailPcs > 0 || !string.IsNullOrWhiteSpace(l.BailNo)).ToList();
        if (company.Length == 0) return Fail("Company is required.");
        if (party.Length == 0) return Fail("Party name is required.");
        if (buyerOrder.Length == 0) return Fail("Buyer order no. is required.");
        if (marketing.Length == 0) return Fail("Marketing order no. is required.");
        if (lines.Count == 0) return Fail("Enter at least one bail.");
        var qty = lines.Sum(l => l.BailWt);
        if (qty <= 0) return Fail("Bail weight must be greater than zero.");
        var wastage = request.WastageKg;
        if (wastage < 0) return Fail("Wastage cannot be negative.");
        if (when > DateTime.Today) return Fail("Bail date cannot be after today.");

        await using var connection = _database.CreateConnection();
        if (!await IsProductionDateOpenAsync(connection, company, when, ct))
            return Fail("Production entry is frozen for this date.");

        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        try
        {
            await using (var match = connection.CreateCommand())
            {
                match.Transaction = tx;
                match.CommandText = @"
SELECT COUNT(*) FROM Despatch.dbo.vw_ProductionCompAndMarkInvNo
WHERE ProductionCompanyName = @co AND buyername = @party AND buyerorderno = @bo
  AND (@mkt = '' OR ItemNO = @mkt)";
                match.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                match.Parameters.Add("@party", SqlDbType.VarChar, 150).Value = party;
                match.Parameters.Add("@bo", SqlDbType.VarChar, 100).Value = buyerOrder;
                match.Parameters.Add("@mkt", SqlDbType.VarChar, 100).Value = marketing;
                var found = Convert.ToInt32(await match.ExecuteScalarAsync(ct));
                if (found == 0)
                {
                    await tx.RollbackAsync(ct);
                    return Fail("Please select proper Marketing Ord No. and PO No. for Selected Party");
                }
            }

            var wip = await FindItemAsync(connection, tx, company, SmallBagWipName, ct);
            if (wip.Code.Length == 0)
            {
                await tx.RollbackAsync(ct);
                return Fail("No Item Code is created for Small Bags WIP.");
            }

            var fg = await ResolveSmallBagFgAsync(connection, tx, company, marketing, request.FgItemCode, ct);
            if (fg.Code.Length == 0)
            {
                await tx.RollbackAsync(ct);
                return Fail("Bag item was not found for order " + marketing + ".");
            }

            var indent = "";
            await using (var idCmd = connection.CreateCommand())
            {
                idCmd.Transaction = tx;
                idCmd.CommandText = "SELECT TOP 1 ISNULL(IndentCode, '') FROM FactoryInfo WHERE Name = @co";
                idCmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                indent = Convert.ToString(await idCmd.ExecuteScalarAsync(ct))?.Trim() ?? "";
            }
            if (indent.Length == 0)
            {
                await tx.RollbackAsync(ct);
                return Fail("This factory has no indent code, so a bail number cannot be formed.");
            }

            await using (var idxCmd = connection.CreateCommand())
            {
                idxCmd.Transaction = tx;
                idxCmd.CommandText = @"
SELECT ISNULL(MAX(IndexNo), 0) + 1
FROM SmallBagBaillingEntry
WHERE CompanyName = @co AND BuyerOrdNo = @bo AND MarketingOrdNo = @mkt";
                idxCmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                idxCmd.Parameters.Add("@bo", SqlDbType.VarChar, 100).Value = buyerOrder;
                idxCmd.Parameters.Add("@mkt", SqlDbType.VarChar, 100).Value = marketing;
                var next = Convert.ToInt32(await idxCmd.ExecuteScalarAsync(ct));
                if (next < 1) next = 1;
                foreach (var line in lines)
                {
                    if (string.IsNullOrWhiteSpace(line.BailNo))
                    {
                        line.BailNo = $"{indent}-BAIL-{next:00}";
                        next++;
                    }
                    if (line.BailPcs <= 0 || line.BailWt <= 0)
                    {
                        await tx.RollbackAsync(ct);
                        return Fail("Each bail needs pieces and a weight.");
                    }
                }
            }

            double onHand;
            await using (var hand = connection.CreateCommand())
            {
                hand.Transaction = tx;
                hand.CommandText = @"
SELECT ISNULL(SUM(StkInHand), 0) FROM WareHouse
WHERE CompanyName = @co AND WareHouseName = @wh AND ItemCode = @ic";
                hand.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                hand.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = SmallBagGodown;
                hand.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = wip.Code;
                onHand = Convert.ToDouble(await hand.ExecuteScalarAsync(ct));
            }
            if (onHand + 0.001 < qty + wastage)
            {
                await tx.RollbackAsync(ct);
                return Fail($"Small Bags WIP has {onHand:0.###} kg in Small Bag Godown. Bailing and wastage need {qty + wastage:0.###} kg.");
            }
            try
            {
                await GodownStockAsOf.EnsureCanIssueAsync(
                    connection, tx, company, SmallBagGodown, wip.Code, (decimal)(qty + wastage), when, ct, wip.Name);
            }
            catch (InvalidOperationException ex)
            {
                await tx.RollbackAsync(ct);
                return Fail(ex.Message);
            }

            foreach (var line in lines)
            {
                var index = 0;
                var parts = line.BailNo.Split('-');
                if (parts.Length > 0) int.TryParse(parts[^1], out index);
                var avg = line.AvgBagWt > 0 ? line.AvgBagWt : Math.Round(line.BailWt / line.BailPcs, 3);
                await using var insert = connection.CreateCommand();
                insert.Transaction = tx;
                insert.CommandText = @"
INSERT INTO SmallBagBaillingEntry
    (RollIndex, CompanyName, SysDate, MachineNumber, PCS, Weight, PartyName, MarketingOrdNo, BuyerOrdNo,
     BailNo, PalatWt, IndexNo, vShift, Username, AvgBagWt, FGItemCode, FromComapnyName, StoreInwardNo, InvNo)
VALUES
    (@idx, @co, @dt, 1, @pcs, @wt, @party, @mkt, @bo,
     @bail, @plt, @idx, @shift, @user, @avg, @fg, @co, '', '')";
                insert.Parameters.Add("@idx", SqlDbType.Int).Value = index;
                insert.Parameters.Add("@co", SqlDbType.VarChar, 50).Value = company;
                insert.Parameters.Add("@dt", SqlDbType.DateTime).Value = when;
                insert.Parameters.Add("@pcs", SqlDbType.VarChar, 50).Value = Convert.ToInt32(Math.Round(line.BailPcs)).ToString();
                insert.Parameters.Add("@wt", SqlDbType.Float).Value = line.BailWt;
                insert.Parameters.Add("@party", SqlDbType.VarChar, 200).Value = party;
                insert.Parameters.Add("@mkt", SqlDbType.VarChar, 150).Value = marketing;
                insert.Parameters.Add("@bo", SqlDbType.VarChar, 50).Value = buyerOrder;
                insert.Parameters.Add("@bail", SqlDbType.VarChar, 50).Value = line.BailNo.Trim();
                insert.Parameters.Add("@plt", SqlDbType.Float).Value = line.PalletWt;
                insert.Parameters.Add("@shift", SqlDbType.VarChar, 2).Value = shift.Length > 2 ? shift[..2] : shift;
                insert.Parameters.Add("@user", SqlDbType.VarChar, 50).Value = user;
                insert.Parameters.Add("@avg", SqlDbType.Float).Value = avg;
                insert.Parameters.Add("@fg", SqlDbType.VarChar, 50).Value = fg.Code;
                await insert.ExecuteNonQueryAsync(ct);
            }

            await InsertConsumptionAsync(connection, tx, company, when, user, SmallBagWipName, qty, ct);
            await MoveWipOutAsync(connection, tx, company, when, wip, qty, SmallBagPlant, ct);
            await EnsureWarehouseAsync(connection, tx, company, SmallBagGodown, fg.Code, ct);
            await AddWarehouseAsync(connection, tx, company, SmallBagGodown, fg.Code, qty, ct);
            await InsertStoreInAsync(connection, tx, company, when, fg.Code, fg.Name, qty, "Small Bag Plant", SmallBagGodown, ct);
            await InsertJournalAsync(connection, tx, company, when, "Consumption", SmallBagWipName, qty, wip.Code, ct);
            await InsertJournalAsync(connection, tx, company, when, "Production", "Small Bag", qty, "Small Bag", ct);

            if (wastage > 0)
            {
                var waste = await FindWasteItemAsync(connection, tx, company, ct);
                if (waste.Code.Length == 0)
                {
                    await tx.RollbackAsync(ct);
                    return Fail("No wastage item is set for this company.");
                }
                await InsertConsumptionAsync(connection, tx, company, when, user, "Wastage", wastage, ct);
                await MoveWipOutAsync(connection, tx, company, when, wip, wastage, SmallBagPlant, ct);
                await EnsureWarehouseAsync(connection, tx, company, "Wastage Godown", waste.Code, ct);
                await AddWarehouseAsync(connection, tx, company, "Wastage Godown", waste.Code, wastage, ct);
                await InsertStoreInAsync(connection, tx, company, when, waste.Code, waste.Name, wastage, SmallBagPlant, "Wastage Godown", ct);
                await InsertJournalAsync(connection, tx, company, when, "Consumption", SmallBagWipName, wastage, wip.Code, ct);
                await InsertJournalAsync(connection, tx, company, when, "Production", waste.Name, wastage, waste.Code, ct);
            }

            await tx.CommitAsync(ct);
            return new WarehouseTransferExecuteResponse
            {
                Success = true,
                Message = wastage > 0
                    ? $"Small bag bailing posted. {qty:0.###} kg of Small Bags WIP became bags and {wastage:0.###} kg went to Wastage Godown."
                    : "Small bag bailing posted. Small Bags WIP was consumed and the bag was produced.",
                RollsTransferred = lines.Count,
            };
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(ct);
            return Fail(ex.Message);
        }
    }

    static async Task<(string Code, string Name)> FindItemAsync(
        SqlConnection connection, SqlTransaction? tx, string company, string itemName, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        if (tx != null) cmd.Transaction = tx;
        cmd.CommandText = @"
SELECT TOP 1 ItemCode, ItemName FROM Item
WHERE CompanyName = @co AND ItemName = @n AND Todate IS NULL
ORDER BY FromDate DESC";
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@n", SqlDbType.VarChar, 600).Value = itemName;
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return ("", "");
        return (reader.GetString(0).Trim(), reader.GetString(1).Trim());
    }

    static async Task<(string Code, string Name)> FindWasteItemAsync(
        SqlConnection connection, SqlTransaction tx, string company, CancellationToken ct)
    {
        await using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = @"
SELECT TOP 1 i.ItemCode, i.ItemName
FROM PlantMaster p
INNER JOIN Item i ON i.CompanyName = p.companyname AND i.ItemCode = p.wastageItemCode AND i.Todate IS NULL
WHERE p.companyname = @co AND ISNULL(p.wastageItemCode, '') <> ''";
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct))
                return (reader.GetString(0).Trim(), reader.GetString(1).Trim());
        }
        return await FindItemAsync(connection, tx, company, "PP/HD Wastage/Scrap", ct);
    }

    static async Task<(string Code, string Name)> ResolveSmallBagFgAsync(
        SqlConnection connection, SqlTransaction? tx, string company, string marketing, string requested, CancellationToken ct)
    {
        var code = (requested ?? "").Trim();
        if (code.Length == 0 && marketing.Length > 0)
        {
            await using var cmd = connection.CreateCommand();
            if (tx != null) cmd.Transaction = tx;
            cmd.CommandText = @"
SELECT TOP 1 RTRIM(itemcode) FROM Despatch.dbo.MarketingInvItem WITH (NOLOCK)
WHERE ItemNO = @mkt AND ISNULL(itemcode, '') <> ''";
            cmd.Parameters.Add("@mkt", SqlDbType.VarChar, 100).Value = marketing;
            code = Convert.ToString(await cmd.ExecuteScalarAsync(ct))?.Trim() ?? "";
        }
        if (code.Length == 0)
        {
            await using var cmd = connection.CreateCommand();
            if (tx != null) cmd.Transaction = tx;
            cmd.CommandText = @"
SELECT TOP 1 ItemCode FROM Item
WHERE CompanyName = @co AND Todate IS NULL
  AND ItemName LIKE '%Bag%' AND ItemName NOT LIKE '%FIBC%' AND ItemName <> @wip
ORDER BY ItemCode";
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            cmd.Parameters.Add("@wip", SqlDbType.VarChar, 100).Value = SmallBagWipName;
            code = Convert.ToString(await cmd.ExecuteScalarAsync(ct))?.Trim() ?? "";
        }
        if (code.Length == 0) return ("", "");
        await using var nameCmd = connection.CreateCommand();
        if (tx != null) nameCmd.Transaction = tx;
        nameCmd.CommandText = "SELECT TOP 1 ItemName FROM Item WHERE CompanyName = @co AND ItemCode = @ic AND Todate IS NULL";
        nameCmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        nameCmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = code;
        var name = Convert.ToString(await nameCmd.ExecuteScalarAsync(ct))?.Trim() ?? "";
        return name.Length == 0 ? ("", "") : (code, name);
    }

    static async Task InsertConsumptionAsync(
        SqlConnection connection, SqlTransaction tx, string company, DateTime when, string user, string itemName, double qty, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
INSERT INTO ConsumptionMaster (ItemName, Consumption, GroupNo, Date, PlantName, Companyname, Username)
SELECT @item, @q, ISNULL((SELECT MAX(GroupNo) FROM ConsumptionMaster WHERE Companyname = @co), 0) + 1, @dt, @plant, @co, @user";
        cmd.Parameters.Add("@item", SqlDbType.VarChar, 150).Value = itemName;
        cmd.Parameters.Add("@q", SqlDbType.Float).Value = qty;
        cmd.Parameters.Add("@dt", SqlDbType.DateTime).Value = when;
        cmd.Parameters.Add("@plant", SqlDbType.VarChar, 50).Value = SmallBagPlant;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@user", SqlDbType.VarChar, 50).Value = user;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    static async Task MoveWipOutAsync(
        SqlConnection connection, SqlTransaction tx, string company, DateTime when, (string Code, string Name) wip, double qty, string toWarehouse, CancellationToken ct)
    {
        await EnsureWarehouseAsync(connection, tx, company, SmallBagGodown, wip.Code, ct);
        await AddWarehouseAsync(connection, tx, company, SmallBagGodown, wip.Code, -qty, ct);
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
INSERT INTO WarehouseStoreoutwards (itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
VALUES (@ic, @n, @q, 0, @dt, @co, @from, @to)";
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = wip.Code;
        cmd.Parameters.Add("@n", SqlDbType.VarChar, 600).Value = wip.Name;
        cmd.Parameters.Add("@q", SqlDbType.Float).Value = qty;
        cmd.Parameters.Add("@dt", SqlDbType.DateTime).Value = when;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@from", SqlDbType.VarChar, 100).Value = SmallBagGodown;
        cmd.Parameters.Add("@to", SqlDbType.VarChar, 100).Value = toWarehouse;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    static async Task EnsureWarehouseAsync(
        SqlConnection connection, SqlTransaction tx, string company, string godown, string itemCode, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
IF NOT EXISTS (SELECT 1 FROM WareHouse WHERE CompanyName = @co AND WareHouseName = @wh AND ItemCode = @ic)
INSERT INTO WareHouse (ItemCode, ItemName, GroupName, Deptt, Unit, StkInHand, OpeningStock, CompanyName, SubGroupName, WareHouseName)
SELECT ItemCode, ItemName, GroupName, Deptt, Unit, 0, 0, CompanyName, SubGroupName, @wh
FROM Item WHERE CompanyName = @co AND ItemCode = @ic AND Todate IS NULL";
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = godown;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    static async Task AddWarehouseAsync(
        SqlConnection connection, SqlTransaction tx, string company, string godown, string itemCode, double delta, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
UPDATE WareHouse SET StkInHand = ROUND(ISNULL(StkInHand, 0) + @q, 3)
WHERE CompanyName = @co AND WareHouseName = @wh AND ItemCode = @ic
  AND (@q >= 0 OR ROUND(ISNULL(StkInHand, 0) + @q, 3) >= -0.0005)";
        cmd.Parameters.Add("@q", SqlDbType.Float).Value = delta;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = godown;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
        if (await cmd.ExecuteNonQueryAsync(ct) != 1 && delta < 0)
            throw new InvalidOperationException($"{itemCode} in {godown} does not have enough stock for this entry.");
    }

    static async Task InsertStoreInAsync(
        SqlConnection connection, SqlTransaction tx, string company, DateTime when,
        string itemCode, string itemName, double qty, string fromWarehouse, string toWarehouse, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
INSERT INTO WarehouseStoreinwards (Itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
VALUES (@ic, @n, @q, 0, @dt, @co, @from, @to)";
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
        cmd.Parameters.Add("@n", SqlDbType.VarChar, 600).Value = itemName;
        cmd.Parameters.Add("@q", SqlDbType.Float).Value = qty;
        cmd.Parameters.Add("@dt", SqlDbType.DateTime).Value = when;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@from", SqlDbType.VarChar, 100).Value = fromWarehouse;
        cmd.Parameters.Add("@to", SqlDbType.VarChar, 100).Value = toWarehouse;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    static async Task InsertJournalAsync(
        SqlConnection connection, SqlTransaction tx, string company, DateTime when,
        string type, string itemName, double qty, string itemCode, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
INSERT INTO stockJournalProd (sysdate, company_name, type, item_name, qty, rate, amount, unit, itemcode, plantname)
VALUES (@dt, @co, @type, @n, @q, 0, 0, 'Kgs', @ic, @plant)";
        cmd.Parameters.Add("@dt", SqlDbType.DateTime).Value = when;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@type", SqlDbType.VarChar, 50).Value = type;
        cmd.Parameters.Add("@n", SqlDbType.VarChar, 600).Value = itemName;
        cmd.Parameters.Add("@q", SqlDbType.Float).Value = qty;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
        cmd.Parameters.Add("@plant", SqlDbType.VarChar, 50).Value = SmallBagPlant;
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
