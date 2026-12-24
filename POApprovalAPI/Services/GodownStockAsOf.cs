using System.Data;
using Microsoft.Data.SqlClient;

namespace POApprovalAPI.Services;

/// <summary>
/// Stock on a godown as of a document date. A later receipt cannot cover an earlier issue:
/// the issue is allowed only when every day from that date through the latest movement
/// still has the kilograms being taken out.
/// </summary>
internal static class GodownStockAsOf
{
    internal static async Task EnsureCanIssueAsync(
        SqlConnection connection,
        SqlTransaction? tx,
        string company,
        string godown,
        string itemCode,
        decimal qty,
        DateTime asOf,
        CancellationToken ct,
        string? itemLabel = null,
        bool loomBobbins = false)
    {
        if (qty <= 0.0005m)
            return;

        var available = await AvailableAsync(connection, tx, company, godown, itemCode, asOf.Date, ct, loomBobbins);
        if (available + 0.001m >= qty)
            return;

        var label = string.IsNullOrWhiteSpace(itemLabel) ? itemCode : itemLabel.Trim();
        throw new InvalidOperationException(
            $"{label} in {godown} has {available:0.###} kg on {asOf:dd MMM yyyy}. This entry needs {qty:0.###} kg. Stock received after that date cannot cover it.");
    }

    internal static async Task<decimal> AvailableAsync(
        SqlConnection connection,
        SqlTransaction? tx,
        string company,
        string godown,
        string itemCode,
        DateTime asOf,
        CancellationToken ct,
        bool loomBobbins = false)
    {
        var current = await ScalarDecimal(connection, tx, """
            SELECT CAST(ROUND(ISNULL(SUM(StkInHand), 0), 3) AS decimal(18,3))
            FROM WareHouse
            WHERE CompanyName = @co AND WareHouseName = @wh AND ItemCode = @ic
            """, ct, ("@co", company), ("@wh", godown), ("@ic", itemCode));

        var later = new List<(DateTime Date, decimal Signed)>();
        await using (var cmd = new SqlCommand("""
            SELECT MoveDate, CAST(SUM(SignedQty) AS decimal(18,3))
            FROM (
                SELECT CAST(i.sysdate AS date) AS MoveDate,
                       CAST(ISNULL(i.qty, 0) AS decimal(18,3)) AS SignedQty
                FROM WarehouseStoreinwards i
                WHERE i.companyname = @co
                  AND i.itemcode = @ic
                  AND CAST(i.sysdate AS date) > @asof
                  AND UPPER(RTRIM(CASE
                        WHEN NULLIF(RTRIM(ISNULL(i.towarehouse, '')), '') IS NULL THEN ISNULL(i.fromwarehouse, '')
                        ELSE i.towarehouse
                      END)) = UPPER(RTRIM(@wh))

                UNION ALL

                SELECT CAST(o.sysdate AS date),
                       -CAST(ABS(ISNULL(o.qty, 0)) AS decimal(18,3))
                FROM WarehouseStoreoutwards o
                WHERE o.companyname = @co
                  AND o.itemcode = @ic
                  AND CAST(o.sysdate AS date) > @asof
                  AND UPPER(RTRIM(ISNULL(o.fromwarehouse, ''))) = UPPER(RTRIM(@wh))
                  AND (@loom = 0 OR UPPER(RTRIM(ISNULL(o.towarehouse, ''))) <> 'LOOM')

                UNION ALL

                SELECT CAST(b.dsysDate AS date),
                       -CAST(ABS(ISNULL(b.fConsumption, 0)) AS decimal(18,3))
                FROM Prod_ConsumptionMaster_Bifercation b
                WHERE @loom = 1
                  AND b.vCompanyName = @co
                  AND b.vItemCode = @ic
                  AND UPPER(RTRIM(ISNULL(b.vPlantName, ''))) = 'LOOM'
                  AND CAST(b.dsysDate AS date) > @asof

                UNION ALL

                SELECT CAST(r.dSysdate AS date),
                       CAST(CASE
                            WHEN UPPER(RTRIM(ISNULL(r.vToGodown, ''))) = UPPER(RTRIM(@wh)) THEN ABS(ISNULL(r.fPendingQty, 0))
                            ELSE 0
                       END AS decimal(18,3))
                       - CAST(CASE
                            WHEN UPPER(RTRIM(ISNULL(r.vFromGodown, ''))) = UPPER(RTRIM(@wh)) THEN ABS(ISNULL(r.fPendingQty, 0))
                            ELSE 0
                       END AS decimal(18,3))
                FROM Prod_RMD_InOut r
                WHERE r.vCompanyName = @co
                  AND r.FGITEMCODE = @ic
                  AND r.vType IN ('Loom', 'NeedleLoom')
                  AND r.vStatus = 'Approved'
                  AND CAST(r.dSysdate AS date) > @asof
                  AND NULLIF(RTRIM(ISNULL(r.vFromGodown, '')), '') IS NOT NULL
                  AND UPPER(RTRIM(ISNULL(r.vToGodown, ''))) <> 'INVOICED'
                  AND UPPER(RTRIM(ISNULL(r.vFromGodown, ''))) <> 'INVOICED'
                  AND NOT (
                        r.vToGodown = 'Roll Material Godown'
                        AND UPPER(REPLACE(ISNULL(r.vFromGodown, ''), ' ', '')) IN ('LOOMGODOWN', 'NEEDLELOOMGODOWN', 'NEEDLELOOM')
                        AND (
                            EXISTS (
                                SELECT 1 FROM MISLOOMProductionEntryNew e
                                WHERE e.CompanyName = r.vCompanyName AND e.RollNo = r.vItemCode
                                  AND CAST(e.Sysdate AS date) = CAST(r.dSysdate AS date)
                            )
                            OR EXISTS (
                                SELECT 1 FROM misneedleloomproductionentry n
                                WHERE n.CompanyName = r.vCompanyName AND n.RollNo = r.vItemCode
                                  AND CAST(n.Sysdate AS date) = CAST(r.dSysdate AS date)
                            )
                            OR EXISTS (
                                SELECT 1 FROM MISOutsideRollEntry o
                                WHERE o.Companyname = r.vCompanyName AND o.RollNo = r.vItemCode
                                  AND CAST(o.Sysdate AS date) = CAST(r.dSysdate AS date)
                            )
                            OR EXISTS (
                                SELECT 1 FROM MISNeedleOutsideRollEntry o
                                WHERE o.Companyname = r.vCompanyName AND o.RollNo = r.vItemCode
                                  AND CAST(o.sysdate AS date) = CAST(r.dSysdate AS date)
                            )
                        )
                  )

                UNION ALL

                SELECT CAST(e.Sysdate AS date), CAST(ABS(ISNULL(e.NetWt, 0)) AS decimal(18,3))
                FROM MISLOOMProductionEntryNew e
                WHERE UPPER(RTRIM(@wh)) = 'ROLL MATERIAL GODOWN'
                  AND e.CompanyName = @co
                  AND e.FGItemCode = @ic
                  AND ISNULL(e.hodApprove, '') = 'Approved'
                  AND CAST(e.Sysdate AS date) > @asof

                UNION ALL

                SELECT CAST(n.Sysdate AS date), CAST(ABS(ISNULL(n.NetWt, 0)) AS decimal(18,3))
                FROM misneedleloomproductionentry n
                WHERE UPPER(RTRIM(@wh)) = 'ROLL MATERIAL GODOWN'
                  AND n.CompanyName = @co
                  AND n.FGITEMCODE = @ic
                  AND ISNULL(n.HODApprove, '') = 'Approved'
                  AND CAST(n.Sysdate AS date) > @asof

                UNION ALL

                SELECT CAST(l.Sysdate AS date), CAST(-ABS(ISNULL(l.UNetWt, 0)) AS decimal(18,3))
                FROM MISLaminationEntry l
                WHERE UPPER(RTRIM(@wh)) = 'LAMINATION GODOWN'
                  AND l.Companyname = @co
                  AND l.FGItemCode = @ic
                  AND l.HodApprove = 'Approved'
                  AND CAST(l.Sysdate AS date) > @asof

                UNION ALL

                SELECT CAST(l.Sysdate AS date), CAST(ABS(ISNULL(l.NetWt, 0)) AS decimal(18,3))
                FROM MISLaminationEntry l
                WHERE UPPER(RTRIM(@wh)) = 'LAMINATION GODOWN'
                  AND l.Companyname = @co
                  AND l.FGLAMCode = @ic
                  AND l.HodApprove = 'Approved'
                  AND CAST(l.Sysdate AS date) > @asof

                UNION ALL

                SELECT CAST(c.sysdate AS date), CAST(-ABS(ISNULL(c.Netwt, 0)) AS decimal(18,3))
                FROM CuttingEntry c
                WHERE c.companyname = @co
                  AND c.FgItemcode = @ic
                  AND CAST(c.sysdate AS date) > @asof
                  AND UPPER(RTRIM(ISNULL(NULLIF(RTRIM(c.warehouse), ''), 'Cutting Godown'))) = UPPER(RTRIM(@wh))

                UNION ALL

                SELECT CAST(c.sysdate AS date), CAST(ABS(ISNULL(c.FinNetwt, 0)) AS decimal(18,3))
                FROM CuttingEntry c
                WHERE c.companyname = @co
                  AND c.FgCutitemcode = @ic
                  AND CAST(c.sysdate AS date) > @asof
                  AND UPPER(RTRIM(ISNULL(NULLIF(RTRIM(c.warehouse), ''), 'Cutting Godown'))) = UPPER(RTRIM(@wh))
            ) m
            GROUP BY MoveDate
            ORDER BY MoveDate
            """, connection, tx))
        {
            cmd.Parameters.Add("@co", SqlDbType.VarChar, 150).Value = company;
            cmd.Parameters.Add("@ic", SqlDbType.VarChar, 50).Value = itemCode;
            cmd.Parameters.Add("@wh", SqlDbType.VarChar, 100).Value = godown;
            cmd.Parameters.Add("@asof", SqlDbType.Date).Value = asOf.Date;
            cmd.Parameters.Add("@loom", SqlDbType.Bit).Value = loomBobbins;
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                later.Add((reader.GetDateTime(0).Date, reader.GetDecimal(1)));
        }

        var laterNet = later.Sum(m => m.Signed);
        var balance = current - laterNet;
        var min = balance;
        foreach (var move in later)
        {
            laterNet -= move.Signed;
            balance = current - laterNet;
            if (balance < min)
                min = balance;
        }

        return min;
    }

    private static async Task<decimal> ScalarDecimal(
        SqlConnection connection,
        SqlTransaction? tx,
        string sql,
        CancellationToken ct,
        params (string Name, object Value)[] parameters)
    {
        await using var cmd = new SqlCommand(sql, connection, tx);
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value);
        var found = await cmd.ExecuteScalarAsync(ct);
        return found == null || found == DBNull.Value ? 0 : Convert.ToDecimal(found);
    }
}
