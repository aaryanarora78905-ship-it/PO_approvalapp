using System.Data;
using Microsoft.Data.SqlClient;
using POApprovalAPI.Models;

namespace POApprovalAPI.Services;

/// <summary>
/// Item warehouse-to-warehouse (InvoiceRule_SA_Fixes / MRNGodown_Fixes frmWareHousetoWareHouseTransfer_New1).
/// </summary>
public class ItemWarehouseTransferService
{
    private const int TimeoutSeconds = 180;
    private static readonly HashSet<string> BlockedFabricCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        "WIP00005", "WIP00006", "WIP00007", "WIP00008",
        "WIP00023", "WIP00024", "WIP00025", "WIP00026",
        "WIP00032", "WIP00033", "WIP00034",
        "WIPTEST01", "WIPTEST02",
    };

    private readonly DatabaseService _database;
    private readonly WarehouseTransferService _godowns;

    public ItemWarehouseTransferService(DatabaseService database, WarehouseTransferService godowns)
    {
        _database = database;
        _godowns = godowns;
    }

    public Task<IReadOnlyList<string>> GetGodownsAsync(string companyName, CancellationToken ct = default)
        => _godowns.GetGodownsAsync(companyName, ct);

    public async Task<ItemWarehouseTransferListResponse> ListItemsAsync(
        ItemWarehouseTransferListRequest request,
        CancellationToken ct = default)
    {
        var company = (request.CompanyName ?? "").Trim();
        var from = (request.FromGodown ?? "").Trim();
        if (company.Length == 0 || from.Length == 0)
            throw new ArgumentException("Company and from godown are required.");
        var asOf = (request.AsOfDate ?? DateTime.Today).Date;
        var page = Math.Max(0, request.Page);
        var size = Math.Clamp(request.PageSize, 1, 200);
        var q = (request.Query ?? "").Trim();
        var pattern = q.Length > 0 ? "%" + q + "%" : null;

        await using var connection = _database.CreateConnection();
        await using var cmd = connection.CreateCommand();
        cmd.CommandTimeout = TimeoutSeconds;
        cmd.CommandText = @"
SELECT ItemCode, ItemName, GroupName, StockInHand
FROM (
    SELECT w.Itemcode AS ItemCode, w.ItemName, w.GroupName,
           ROUND(w.stkinhand, 2) AS StockInHand,
           ROW_NUMBER() OVER (ORDER BY w.Itemname, w.Itemcode) AS rn
    FROM warehouse w WITH (NOLOCK)
    INNER JOIN item i WITH (NOLOCK) ON i.itemcode = w.itemcode AND i.companyname = w.companyname
    WHERE w.companyname = @co AND w.warehousename = @wh
      AND ((@asOf BETWEEN i.FROMDATE AND i.TODATE) OR (i.FROMDATE <= @asOf AND i.TODATE IS NULL))
      AND (@pos = 0 OR ROUND(w.stkinhand, 2) >= 1)
      AND (@pat IS NULL OR w.Itemcode LIKE @pat OR w.ItemName LIKE @pat OR w.GroupName LIKE @pat)
) x
WHERE rn > @skip AND rn <= @skip + @take
ORDER BY rn";
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = from;
        cmd.Parameters.Add("@asOf", SqlDbType.Date).Value = asOf;
        cmd.Parameters.Add("@pos", SqlDbType.Bit).Value = request.OnlyPositiveStock;
        cmd.Parameters.Add("@pat", SqlDbType.VarChar, 80).Value = (object?)pattern ?? DBNull.Value;
        cmd.Parameters.Add("@skip", SqlDbType.Int).Value = page * size;
        cmd.Parameters.Add("@take", SqlDbType.Int).Value = size;

        var rows = new List<ItemWarehouseTransferRow>();
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                var code = reader.GetString(0).Trim();
                rows.Add(new ItemWarehouseTransferRow
                {
                    ItemCode = code,
                    ItemName = reader.IsDBNull(1) ? "" : reader.GetString(1).Trim(),
                    GroupName = reader.IsDBNull(2) ? "" : reader.GetString(2).Trim(),
                    StockInHand = reader.IsDBNull(3) ? 0 : Convert.ToDecimal(reader.GetValue(3)),
                    TransferBlocked = BlockedFabricCodes.Contains(code),
                });
            }
        }

        if (!LoomWip.Enabled)
            rows.RemoveAll(r => LoomWip.IsLoomWipRow(r.ItemName, r.ItemCode));

        return new ItemWarehouseTransferListResponse
        {
            Rows = rows,
            Page = page,
            PageSize = size,
            HasMore = rows.Count >= size,
        };
    }

    public async Task<ItemWarehouseTransferExecuteResponse> ExecuteAsync(
        ItemWarehouseTransferExecuteRequest request,
        CancellationToken ct = default)
    {
        var company = (request.CompanyName ?? "").Trim();
        var from = (request.FromGodown ?? "").Trim();
        var to = (request.ToGodown ?? "").Trim();
        if (!request.ConfirmWrite)
            return Fail("Set confirmWrite to post this transfer.");
        if (company.Length == 0 || from.Length == 0 || to.Length == 0)
            return Fail("Company, from godown, and to godown are required.");
        if (from.Equals(to, StringComparison.OrdinalIgnoreCase))
            return Fail("From and to godown must differ.");

        var lines = request.Lines.Where(l => l.Qty > 0 && !string.IsNullOrWhiteSpace(l.ItemCode)).ToList();
        if (lines.Count == 0)
            return Fail("Add at least one line with quantity.");

        if (to.Equals("Despatch Godown", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(request.DespatchPartyName))
                return Fail("Despatch requires party name.");
            if (string.IsNullOrWhiteSpace(request.DespatchInvNo))
                return Fail("Despatch requires invoice number.");
            if (string.IsNullOrWhiteSpace(request.DespatchPurpose))
                return Fail("Despatch requires purpose.");
        }

        foreach (var line in lines)
        {
            if (BlockedFabricCodes.Contains(line.ItemCode.Trim()))
                return Fail($"Item {line.ItemCode} must use roll transfer, not item warehouse transfer.");
        }

        var transferDate = request.TransferDate.Date;
        if (transferDate > DateTime.Today)
            return Fail("Transfer date cannot be in the future.");

        await using var connection = _database.CreateConnection();
        if (!await WarehouseTransferServiceIsDateOpen(connection, company, transferDate, ct))
            return Fail("Production entry is frozen for this date.");

        var resolved = new List<(string Code, string Name, decimal Qty, string Remarks)>();
        foreach (var line in lines)
        {
            var code = line.ItemCode.Trim();
            var qty = line.Qty;
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = @"
SELECT w.ItemName, ROUND(w.stkinhand, 2)
FROM warehouse w WITH (NOLOCK)
WHERE w.companyname = @co AND w.warehousename = @wh AND w.itemcode = @ic";
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            cmd.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = from;
            cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = code;
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                return Fail($"Item {code} is not in {from}.");
            var name = r.GetString(0).Trim();
            var stk = Convert.ToDecimal(r.GetValue(1));
            if (stk - qty < -0.01m)
                return Fail($"{name} has insufficient stock in {from} ({stk} kg).");
            resolved.Add((code, name, qty, (line.Remarks ?? ".").Trim()));
        }

        if (LoomWip.Enabled
            && from.Equals(LoomWip.Godown, StringComparison.OrdinalIgnoreCase)
            && resolved.Any(r => r.Name.Equals(LoomWip.ItemName, StringComparison.OrdinalIgnoreCase)))
            return Fail("Loom WIP stays in Loom Godown. Loom and needle consume it there.");

        var packingList = "";
        var isDespatch = to.Equals("Despatch Godown", StringComparison.OrdinalIgnoreCase);
        var internalReq = request.InternalReq ?? "";

        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        try
        {
            var groupId = await ScalarIntAsync(connection, tx, "SELECT ISNULL(MAX(GroupId), 0) + 1 FROM WarehousetoWareHouse WITH (TABLOCKX)", ct);
            if (isDespatch)
                packingList = await WarehouseTransferPackingList.GenerateAsync(connection, company, ct, tx);

            var posted = 0;
            foreach (var (code, name, qty, remarks) in resolved)
            {
                var transId = await ScalarIntAsync(connection, tx, "SELECT ISNULL(MAX(transid), 0) + 1 FROM WarehousetoWareHouse WITH (TABLOCKX)", ct);
                await using (var ins = connection.CreateCommand())
                {
                    ins.Transaction = tx;
                    ins.CommandText = @"
INSERT INTO WarehousetoWareHouse (CompanyName, FromWareHouse, ToWareHouse, ItemCode, ItemName, Qty, Remarks, GroupId, transid, sysdate, InternalReq)
VALUES (@co, @from, @to, @ic, @in, @qty, @rm, @gid, @tid, @dt, @ir)";
                    ins.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                    ins.Parameters.Add("@from", SqlDbType.VarChar, 100).Value = from;
                    ins.Parameters.Add("@to", SqlDbType.VarChar, 100).Value = to;
                    ins.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = code;
                    ins.Parameters.Add("@in", SqlDbType.VarChar, 200).Value = name;
                    ins.Parameters.Add("@qty", SqlDbType.Float).Value = (double)qty;
                    ins.Parameters.Add("@rm", SqlDbType.VarChar, 200).Value = remarks;
                    ins.Parameters.Add("@gid", SqlDbType.Int).Value = groupId;
                    ins.Parameters.Add("@tid", SqlDbType.Int).Value = transId;
                    ins.Parameters.Add("@dt", SqlDbType.Date).Value = transferDate;
                    ins.Parameters.Add("@ir", SqlDbType.VarChar, 50).Value = internalReq;
                    await ins.ExecuteNonQueryAsync(ct);
                }

                await EnsureWarehouseRowAsync(connection, tx, company, to, code, ct);
                await GodownStockAsOf.EnsureCanIssueAsync(connection, tx, company, from, code, qty, transferDate, ct, name);
                await ApplyStockDeltaAsync(connection, tx, company, from, code, -(double)qty, ct);
                if (isDespatch)
                    await ApplyStockDeltaAsync(connection, tx, company, "Despatch Godown", code, (double)qty, ct);
                else
                    await ApplyStockDeltaAsync(connection, tx, company, to, code, (double)qty, ct);

                await InsertStoreOutwardsAsync(connection, tx, company, from, to, code, name, (double)qty, transferDate, ct);
                await InsertStoreInwardsAsync(connection, tx, company, from, to, code, name, (double)qty, transferDate, ct);

                if (isDespatch)
                {
                    await using var tap = connection.CreateCommand();
                    tap.Transaction = tx;
                    tap.CommandText = @"
INSERT INTO TapepackingEntry (ItemCode, ItemName, Weight, PCS, Sysdate, InvoiceNo, Remarks, CompanyName, GroupID, PartyName, Purpose, PACKINGLISTNO)
VALUES (@ic, @in, @w, 0, @dt, @inv, @rm, @co, @gid, @party, @pur, @pkt)";
                    tap.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = code;
                    tap.Parameters.Add("@in", SqlDbType.VarChar, 200).Value = name;
                    tap.Parameters.Add("@w", SqlDbType.Float).Value = (double)qty;
                    tap.Parameters.Add("@dt", SqlDbType.Date).Value = transferDate;
                    tap.Parameters.Add("@inv", SqlDbType.VarChar, 80).Value = request.DespatchInvNo ?? "";
                    tap.Parameters.Add("@rm", SqlDbType.VarChar, 300).Value = request.DespatchRemarks ?? "";
                    tap.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
                    tap.Parameters.Add("@gid", SqlDbType.Int).Value = groupId;
                    tap.Parameters.Add("@party", SqlDbType.VarChar, 200).Value = request.DespatchPartyName ?? "";
                    tap.Parameters.Add("@pur", SqlDbType.VarChar, 100).Value = request.DespatchPurpose ?? "";
                    tap.Parameters.Add("@pkt", SqlDbType.VarChar, 80).Value = packingList;
                    await tap.ExecuteNonQueryAsync(ct);
                }

                posted++;
            }

            var toLoom = LoomWip.Enabled
                && from.Equals("Bobbin Godown", StringComparison.OrdinalIgnoreCase)
                && to.Equals(LoomWip.Godown, StringComparison.OrdinalIgnoreCase);
            if (toLoom)
                await LoomWip.ConvertLooseTapeAsync(connection, tx, company, transferDate, ct);

            await tx.CommitAsync(ct);
            return new ItemWarehouseTransferExecuteResponse
            {
                Success = true,
                Message = toLoom
                    ? "Item warehouse transfer posted. Tape in Loom Godown is now Loom WIP."
                    : "Item warehouse transfer posted.",
                LinesPosted = posted,
                PackingListNo = isDespatch ? packingList : null,
                GroupId = groupId,
            };
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(ct);
            return Fail(ex.Message);
        }
    }

    private static ItemWarehouseTransferExecuteResponse Fail(string message)
        => new() { Success = false, Message = message };

    private static async Task<bool> WarehouseTransferServiceIsDateOpen(
        SqlConnection connection, string company, DateTime date, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = @"
SELECT COUNT(*) FROM MaterialProcessing..freezeProdEntry WITH (NOLOCK)
WHERE @d <= (SELECT DATEADD(dd, -2, MAX(sysdate)) FROM freezeProdEntry WITH (NOLOCK) WHERE companyname = @co)
  AND CompanyName = @co";
        cmd.Parameters.Add("@d", SqlDbType.Date).Value = date;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        var c = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        return c == 0;
    }

    private static async Task<int> ScalarIntAsync(SqlConnection connection, SqlTransaction tx, string sql, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        var o = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(o ?? 0);
    }

    private static async Task EnsureWarehouseRowAsync(
        SqlConnection connection, SqlTransaction tx, string company, string warehouse, string itemCode, CancellationToken ct)
    {
        var n = await CountWarehouseAsync(connection, tx, company, warehouse, itemCode, ct);
        if (n > 0) return;
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
INSERT INTO warehouse (ItemCode, ItemName, GroupName, Deptt, Minlevel, Maxlevel, ReOrder, Unit, StkInHand, TypeVendor,
    NameVendor, EmailVendor, QtyOrder, MnthlyConsum, Rate, CompanyName, LoginName, Dummy1, OpeningStock, SubGroupName, WareHouseName, DtlSubGroupName)
SELECT ItemCode, ItemName, GroupName, Deptt, Minlevel, Maxlevel, ReOrder, Unit, 0, TypeVendor, NameVendor, EmailVendor,
    QtyOrder, MnthlyConsum, Rate, CompanyName, LoginName, Dummy1, OpeningStock, SubGroupName, @wh, ISNULL(DtlSubGroupName, '')
FROM item WHERE itemcode = @ic AND companyname = @co";
        cmd.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = warehouse;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<int> CountWarehouseAsync(
        SqlConnection connection, SqlTransaction? tx, string company, string warehouse, string itemCode, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        if (tx != null) cmd.Transaction = tx;
        cmd.CommandText = @"
SELECT COUNT(*) FROM warehouse WITH (NOLOCK)
WHERE companyname = @co AND warehousename = @wh AND itemcode = @ic";
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = warehouse;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    private static async Task ApplyStockDeltaAsync(
        SqlConnection connection, SqlTransaction tx, string company, string warehouse, string itemCode, double delta, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
UPDATE warehouse SET stkinhand = ROUND(ISNULL(stkinhand, 0) + @d, 2)
WHERE companyname = @co AND warehousename = @wh AND itemcode = @ic
  AND (@d >= 0 OR ROUND(ISNULL(stkinhand, 0) + @d, 2) >= -0.0005)";
        cmd.Parameters.Add("@d", SqlDbType.Float).Value = delta;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = warehouse;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
        if (await cmd.ExecuteNonQueryAsync(ct) != 1 && delta < 0)
            throw new InvalidOperationException($"{itemCode} in {warehouse} does not have enough stock for this transfer.");
    }

    private static async Task InsertStoreOutwardsAsync(
        SqlConnection connection, SqlTransaction tx, string company, string from, string to,
        string itemCode, string itemName, double qty, DateTime sysdate, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
INSERT INTO warehousestoreoutwards (itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
VALUES (@ic, @in, @qty, dbo.GET_PROD_RATE_EBIDTA(@co, @dt, @ic, @from), @dt, @co, @from, @to)";
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
        cmd.Parameters.Add("@in", SqlDbType.VarChar, 200).Value = itemName;
        cmd.Parameters.Add("@qty", SqlDbType.Float).Value = qty;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@dt", SqlDbType.Date).Value = sysdate;
        cmd.Parameters.Add("@from", SqlDbType.VarChar, 100).Value = from;
        cmd.Parameters.Add("@to", SqlDbType.VarChar, 100).Value = to;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task InsertStoreInwardsAsync(
        SqlConnection connection, SqlTransaction tx, string company, string from, string to,
        string itemCode, string itemName, double qty, DateTime sysdate, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
INSERT INTO WarehouseStoreinwards (Itemcode, itemname, qty, rate, sysdate, companyname, fromwarehouse, towarehouse)
VALUES (@ic, @in, @qty, 0, @dt, @co, @from, @to)";
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
        cmd.Parameters.Add("@in", SqlDbType.VarChar, 200).Value = itemName;
        cmd.Parameters.Add("@qty", SqlDbType.Float).Value = qty;
        cmd.Parameters.Add("@dt", SqlDbType.Date).Value = sysdate;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@from", SqlDbType.VarChar, 100).Value = from;
        cmd.Parameters.Add("@to", SqlDbType.VarChar, 100).Value = to;
        await cmd.ExecuteNonQueryAsync(ct);
    }
}

internal static class WarehouseTransferPackingList
{
    public static Task<string> GenerateAsync(SqlConnection connection, string company, CancellationToken ct, SqlTransaction? tx = null)
        => GeneratePackingListNoInternal(connection, company, ct, tx);

    private static async Task<string> GeneratePackingListNoInternal(
        SqlConnection connection, string company, CancellationToken ct, SqlTransaction? tx)
    {
        var invPrefix = "";
        await using (var cmd = connection.CreateCommand())
        {
            if (tx != null) cmd.Transaction = tx;
            cmd.CommandText = "SELECT dispatchcode FROM Despatch.dbo.factoryinfo WHERE name = @co";
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            var o = await cmd.ExecuteScalarAsync(ct);
            invPrefix = o == null || o == DBNull.Value ? "" : $"{o}".Trim();
        }
        if (company.Equals("HCP Plastene Bulkpack Ltd", StringComparison.OrdinalIgnoreCase))
            invPrefix = "GPL";
        if (company.Equals("HCP Plastene Bulkpack Ltd (Unit - II)", StringComparison.OrdinalIgnoreCase))
            invPrefix = "GPL2";

        var sql = $@"
SELECT MAX(ISNULL(Invno, 0)) FROM (
    SELECT CAST(MAX(ISNULL(CAST(REPLACE(PACKINGLISTNO, '{invPrefix}/PKT/', '') AS INT), 0)) AS INT) AS Invno
    FROM MISRollforDespatch WITH (NOLOCK) WHERE Companyname = @co
    UNION ALL
    SELECT CAST(MAX(ISNULL(CAST(REPLACE(PACKINGLISTNO, '{invPrefix}/PKT/', '') AS INT), 0)) AS INT)
    FROM Tapepackingentry WITH (NOLOCK) WHERE Companyname = @co
    UNION ALL
    SELECT CAST(MAX(ISNULL(CAST(REPLACE(PACKINGLISTNO, '{invPrefix}/PKT/', '') AS INT), 0)) AS INT)
    FROM FIBCDespatch WITH (NOLOCK) WHERE Companyname = @co
    UNION ALL
    SELECT CAST(MAX(ISNULL(CAST(REPLACE(PACKINGLISTNO, '{invPrefix}/PKT/', '') AS INT), 0)) AS INT)
    FROM SmallBagBailForDespatch WITH (NOLOCK) WHERE Companyname = @co
) f";
        await using var cmdMax = connection.CreateCommand();
        if (tx != null) cmdMax.Transaction = tx;
        cmdMax.CommandText = sql;
        cmdMax.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        var series = Convert.ToInt32(await cmdMax.ExecuteScalarAsync(ct) ?? 0) + 1;
        return invPrefix + "/PKT/" + series;
    }
}