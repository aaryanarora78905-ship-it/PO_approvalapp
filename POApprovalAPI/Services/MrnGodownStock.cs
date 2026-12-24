using System.Data;
using Microsoft.Data.SqlClient;

namespace POApprovalAPI.Services;

internal static class MrnGodownStock
{
    internal const string StoreBook = "Store Department";

    internal static bool IsStoreBook(string? godown)
    {
        var g = (godown ?? "").Trim();
        return g.Length == 0
            || g.Equals(StoreBook, StringComparison.OrdinalIgnoreCase)
            || g.Equals("Store Godown", StringComparison.OrdinalIgnoreCase);
    }

    internal static async Task<string> GetItemUnitAsync(SqlConnection connection, SqlTransaction tx, string company, string itemCode, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT TOP 1 unit FROM item WITH (NOLOCK) WHERE itemcode = @ic AND CompanyName = @co";
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        var o = await cmd.ExecuteScalarAsync(ct);
        return o == null || o == DBNull.Value ? "" : $"{o}".Trim();
    }

    internal static double ConvertQty(string itemUnit, string poUnit, double stock)
    {
        if (poUnit.Equals("MT", StringComparison.OrdinalIgnoreCase)
            && (itemUnit.Equals("KG", StringComparison.OrdinalIgnoreCase) || itemUnit.Equals("KGS", StringComparison.OrdinalIgnoreCase)))
            return stock * 1000;
        return stock;
    }

    internal static async Task ApplyStockDeltaAsync(
        SqlConnection connection,
        SqlTransaction tx,
        string company,
        string itemCode,
        string poUnit,
        string godown,
        double deltaQty,
        CancellationToken ct)
    {
        if (Math.Abs(deltaQty) < 0.0001)
            return;
        var itemUnit = await GetItemUnitAsync(connection, tx, company, itemCode, ct);
        var qty = ConvertQty(itemUnit, poUnit, deltaQty);
        if (IsStoreBook(godown))
            await AdjustItemStkInHandAsync(connection, tx, company, itemCode, qty, ct);
        else
            await AdjustWarehouseStkAsync(connection, tx, company, itemCode, godown, qty, ct);
    }

    private static async Task AdjustItemStkInHandAsync(
        SqlConnection connection,
        SqlTransaction tx,
        string company,
        string itemCode,
        double delta,
        CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
UPDATE item SET stkinhand = ISNULL(stkinhand, 0) + @d
WHERE itemcode = @ic AND Companyname = @co";
        cmd.Parameters.Add("@d", SqlDbType.Float).Value = delta;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task AdjustWarehouseStkAsync(
        SqlConnection connection,
        SqlTransaction tx,
        string company,
        string itemCode,
        string godown,
        double delta,
        CancellationToken ct)
    {
        await using var cmdCount = connection.CreateCommand();
        cmdCount.Transaction = tx;
        cmdCount.CommandText = @"
SELECT COUNT(*) FROM Warehouse WITH (NOLOCK)
WHERE itemcode = @ic AND companyname = @co AND warehousename = @wh";
        cmdCount.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
        cmdCount.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmdCount.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = godown;
        var rec = Convert.ToInt32(await cmdCount.ExecuteScalarAsync(ct));
        if (rec == 0 && delta > 0)
        {
            await using var cmdIns = connection.CreateCommand();
            cmdIns.Transaction = tx;
            cmdIns.CommandText = @"
INSERT INTO warehouse (ItemCode, ItemName, GroupName, Deptt, Minlevel, Maxlevel, ReOrder, Unit, StkInHand,
    TypeVendor, NameVendor, EmailVendor, QtyOrder, MnthlyConsum, Rate, CompanyName, LoginName, Dummy1, OpeningStock, SubGroupName, WareHouseName)
SELECT ItemCode, ItemName, GroupName, Deptt, Minlevel, Maxlevel, ReOrder, Unit, 0, TypeVendor, NameVendor, EmailVendor,
    QtyOrder, MnthlyConsum, Rate, CompanyName, LoginName, Dummy1, OpeningStock, SubGroupName, @wh
FROM item WHERE itemcode = @ic AND companyname = @co";
            cmdIns.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = godown;
            cmdIns.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
            cmdIns.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            await cmdIns.ExecuteNonQueryAsync(ct);
        }

        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
UPDATE warehouse SET StkInHand = ISNULL(StkInHand, 0) + @d
WHERE itemcode = @ic AND CompanyName = @co AND WareHouseName = @wh
  AND (@d >= 0 OR ISNULL(StkInHand, 0) + @d >= -0.0005)";
        cmd.Parameters.Add("@d", SqlDbType.Float).Value = delta;
        cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
        cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
        cmd.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = godown;
        var updated = await cmd.ExecuteNonQueryAsync(ct);
        if (updated != 1 && delta < 0)
            throw new InvalidOperationException($"{itemCode} in {godown} does not have enough stock for this entry.");
    }

    internal static async Task EnsureMrnLineGodownTableAsync(SqlConnection connection, SqlTransaction tx, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
IF OBJECT_ID('dbo.MRNLineGodown') IS NULL
CREATE TABLE dbo.MRNLineGodown (
    SrNo varchar(50) NOT NULL,
    ItemCode varchar(50) NOT NULL,
    IndentSubCode varchar(80) NOT NULL,
    GodownName varchar(100) NOT NULL,
    CONSTRAINT PK_MRNLineGodown PRIMARY KEY (SrNo, ItemCode, IndentSubCode)
)";
        await cmd.ExecuteNonQueryAsync(ct);
    }
}