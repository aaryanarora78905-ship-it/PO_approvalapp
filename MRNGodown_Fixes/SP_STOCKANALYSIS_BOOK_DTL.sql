-- STOCK-BOOK — deploy this before the stock analysis copy.
-- fn_StockBookAsOn is the item-wise closing in SP_STOCKANALYSIS_RPT_ALL_BOOK.
-- SP_STOCKANALYSIS_BOOK_DTL is the click. Its godown lines add up to that closing.
-- The second result is the rolls under each godown. The list follows the roll transfer
-- screen for that item, except Despatch rolls stay until the tax invoice, and FIBC or
-- small-bag transfer is not a roll. Godown kg from WareHouse.StkInHand; Despatch Godown
-- on/after 2026-12-07 uses roll-card kg (invoice-rule transfers). Mismatch note elsewhere.
--
-- A line is one production godown. Store and Store Department are not included.
-- This report is RM, SF and FG production stock.
-- Rolls are returned only where they are still that item:
--   Roll Material: the roll is still there and lamination has not been accepted.
--   Despatch: sent on or before the date, and the packing list is not on a tax invoice
--             dated on or before that date.
-- An accepted lamination stays off the unlaminated item. The laminated item has the weight.
-- Bag godowns are not rolled back onto this item. That weight is FIBC WIP or Small Bags WIP.
-- Wastage Godown is the same: the roll is dead on the old item. The kilograms are PP/HD Wastage/Scrap.
--
-- Does not change any stock table.

CREATE OR ALTER FUNCTION dbo.fn_StockBookLines
(
    @CompanyName varchar(150),
    @ItemCode    varchar(50),
    @AsOf        date
)
RETURNS @Lines TABLE
(
    Place varchar(150),
    Kg    decimal(18, 3)
)
AS
BEGIN
    DECLARE @Company varchar(150) = @CompanyName;
    DECLARE @Item varchar(50) = @ItemCode;
    DECLARE @After date = DATEADD(day, 1, ISNULL(@AsOf, CAST(GETDATE() AS date)));

    INSERT @Lines (Place, Kg)
    SELECT WareHouseName, CAST(ISNULL(StkInHand, 0) AS decimal(18, 3))
    FROM WareHouse WITH (NOLOCK)
    WHERE CompanyName = @Company
      AND ItemCode = @Item
      AND WareHouseName NOT IN ('Store', 'Store Department');

    DECLARE @Move TABLE (Place varchar(150), Kg decimal(18, 3));

    -- Later inwards leave the godown. Later outwards return to it.
    INSERT @Move (Place, Kg)
    SELECT CASE WHEN NULLIF(RTRIM(ISNULL(i.towarehouse, '')), '') IS NULL THEN i.fromwarehouse ELSE i.towarehouse END,
        CAST(-SUM(ABS(ISNULL(i.qty, 0))) AS decimal(18, 3))
    FROM WarehouseStoreinwards i WITH (NOLOCK)
    WHERE i.companyname = @Company
      AND i.Itemcode = @Item
      AND CAST(i.sysdate AS date) >= @After
    GROUP BY CASE WHEN NULLIF(RTRIM(ISNULL(i.towarehouse, '')), '') IS NULL THEN i.fromwarehouse ELSE i.towarehouse END;

    INSERT @Move (Place, Kg)
    SELECT o.fromwarehouse, CAST(SUM(ABS(ISNULL(o.qty, 0))) AS decimal(18, 3))
    FROM WarehouseStoreoutwards o WITH (NOLOCK)
    WHERE o.companyname = @Company
      AND o.itemcode = @Item
      AND CAST(o.sysdate AS date) >= @After
      AND NOT (
            UPPER(RTRIM(ISNULL(o.fromwarehouse, ''))) = 'LOOM GODOWN'
            AND UPPER(RTRIM(ISNULL(o.towarehouse, ''))) = 'LOOM'
            AND EXISTS (
                SELECT 1
                FROM Prod_ConsumptionMaster_Bifercation b WITH (NOLOCK)
                WHERE b.vCompanyName = o.companyname
                  AND b.vItemCode = o.itemcode
                  AND UPPER(RTRIM(ISNULL(b.vPlantName, ''))) = 'LOOM'
                  AND CAST(b.dsysDate AS date) = CAST(o.sysdate AS date)
            )
      )
    GROUP BY o.fromwarehouse;

    -- Loom net consumption is on the bifercation row. The wastage outward to Loom is skipped above.
    INSERT @Move (Place, Kg)
    SELECT 'Loom Godown', CAST(SUM(ABS(ISNULL(b.fConsumption, 0))) AS decimal(18, 3))
    FROM Prod_ConsumptionMaster_Bifercation b WITH (NOLOCK)
    WHERE b.vCompanyName = @Company
      AND b.vItemCode = @Item
      AND UPPER(RTRIM(ISNULL(b.vPlantName, ''))) = 'LOOM'
      AND CAST(b.dsysDate AS date) >= @After
    HAVING COUNT(*) > 0;

    -- Loom and needle rolls are added to Roll Material without a store inward.
    INSERT @Move (Place, Kg)
    SELECT 'Roll Material Godown', CAST(-SUM(ABS(ISNULL(e.NetWt, 0))) AS decimal(18, 3))
    FROM MISLOOMProductionEntryNew e WITH (NOLOCK)
    WHERE e.CompanyName = @Company
      AND e.FGItemCode = @Item
      AND ISNULL(e.hodApprove, '') = 'Approved'
      AND CAST(e.Sysdate AS date) >= @After
    HAVING COUNT(*) > 0;

    INSERT @Move (Place, Kg)
    SELECT 'Roll Material Godown', CAST(-SUM(ABS(ISNULL(n.NetWt, 0))) AS decimal(18, 3))
    FROM misneedleloomproductionentry n WITH (NOLOCK)
    WHERE n.CompanyName = @Company
      AND n.FGITEMCODE = @Item
      AND ISNULL(n.HODApprove, '') = 'Approved'
      AND CAST(n.Sysdate AS date) >= @After
    HAVING COUNT(*) > 0;

    INSERT @Move (Place, Kg)
    SELECT 'Lamination Godown', CAST(SUM(UNetWt) AS decimal(18, 3))
    FROM MISLaminationEntry WITH (NOLOCK)
    WHERE Companyname = @Company
      AND FGItemCode = @Item
      AND HodApprove = 'Approved'
      AND CAST(Sysdate AS date) >= @After
    HAVING COUNT(*) > 0;

    INSERT @Move (Place, Kg)
    SELECT 'Lamination Godown', CAST(SUM(-NetWt) AS decimal(18, 3))
    FROM MISLaminationEntry WITH (NOLOCK)
    WHERE Companyname = @Company
      AND FGLAMCode = @Item
      AND HodApprove = 'Approved'
      AND CAST(Sysdate AS date) >= @After
    HAVING COUNT(*) > 0;

    -- A roll hop changes the godown and does not write a store row.
    -- The loom-to-roll hop is the production above, so it is not reversed again.
    INSERT @Move (Place, Kg)
    SELECT r.vFromGodown, CAST(SUM(r.fPendingQty) AS decimal(18, 3))
    FROM prod_rmd_inout r WITH (NOLOCK)
    WHERE r.vCompanyName = @Company
      AND r.FGITEMCODE = @Item
      AND r.vtype IN ('Loom', 'NeedleLoom')
      AND r.vStatus = 'Approved'
      AND CAST(r.dSysdate AS date) >= @After
      AND NULLIF(RTRIM(ISNULL(r.vFromGodown, '')), '') IS NOT NULL
      AND ISNULL(r.vToGodown, '') <> 'Invoiced'
      -- A purchased roll lands on Roll Material from the receipt. That receipt is
      -- already reversed from the warehouse inward, so the receipt hop is not reversed again.
      -- A later hop of that same purchased roll does change the godown and is reversed.
      AND NOT (
            r.vToGodown = 'Roll Material Godown'
            AND UPPER(REPLACE(ISNULL(r.vFromGodown, ''), ' ', '')) IN ('LOOMGODOWN', 'NEEDLELOOMGODOWN', 'NEEDLELOOM')
            AND (
                EXISTS (
                    SELECT 1 FROM MISOutsideRollEntry o WITH (NOLOCK)
                    WHERE o.Companyname = r.vCompanyName AND o.RollNo = r.vItemCode
                      AND CAST(o.Sysdate AS date) = CAST(r.dSysdate AS date)
                )
                OR EXISTS (
                    SELECT 1 FROM MISNeedleOutsideRollEntry o WITH (NOLOCK)
                    WHERE o.Companyname = r.vCompanyName AND o.RollNo = r.vItemCode
                      AND CAST(o.sysdate AS date) = CAST(r.dSysdate AS date)
                )
            )
      )
      AND NOT (
            r.vFromGodown = 'Loom Godown'
            AND r.vToGodown = 'Roll Material Godown'
            AND EXISTS (
                SELECT 1 FROM MISLOOMProductionEntryNew e WITH (NOLOCK)
                WHERE e.CompanyName = r.vCompanyName AND e.RollNo = r.vItemCode
                  AND CAST(e.Sysdate AS date) = CAST(r.dSysdate AS date)
            )
      )
      AND NOT (
            UPPER(REPLACE(ISNULL(r.vFromGodown, ''), ' ', '')) IN ('NEEDLELOOMGODOWN', 'NEEDLELOOM')
            AND r.vToGodown = 'Roll Material Godown'
            AND EXISTS (
                SELECT 1 FROM misneedleloomproductionentry n WITH (NOLOCK)
                WHERE n.CompanyName = r.vCompanyName AND n.RollNo = r.vItemCode
                  AND CAST(n.Sysdate AS date) = CAST(r.dSysdate AS date)
            )
      )
    GROUP BY r.vFromGodown;

    INSERT @Move (Place, Kg)
    SELECT r.vToGodown, CAST(SUM(-r.fPendingQty) AS decimal(18, 3))
    FROM prod_rmd_inout r WITH (NOLOCK)
    WHERE r.vCompanyName = @Company
      AND r.FGITEMCODE = @Item
      AND r.vtype IN ('Loom', 'NeedleLoom')
      AND r.vStatus = 'Approved'
      AND CAST(r.dSysdate AS date) >= @After
      AND NULLIF(RTRIM(ISNULL(r.vFromGodown, '')), '') IS NOT NULL
      AND r.vToGodown NOT IN ('FIBC Bag Godown', 'Small Bag Godown', 'Wastage Godown', 'Invoiced')
      AND ISNULL(r.vFromGodown, '') <> 'Invoiced'
      AND NOT (
            r.vToGodown = 'Roll Material Godown'
            AND UPPER(REPLACE(ISNULL(r.vFromGodown, ''), ' ', '')) IN ('LOOMGODOWN', 'NEEDLELOOMGODOWN', 'NEEDLELOOM')
            AND (
                EXISTS (
                    SELECT 1 FROM MISOutsideRollEntry o WITH (NOLOCK)
                    WHERE o.Companyname = r.vCompanyName AND o.RollNo = r.vItemCode
                      AND CAST(o.Sysdate AS date) = CAST(r.dSysdate AS date)
                )
                OR EXISTS (
                    SELECT 1 FROM MISNeedleOutsideRollEntry o WITH (NOLOCK)
                    WHERE o.Companyname = r.vCompanyName AND o.RollNo = r.vItemCode
                      AND CAST(o.sysdate AS date) = CAST(r.dSysdate AS date)
                )
            )
      )
      AND NOT (
            r.vFromGodown = 'Loom Godown'
            AND r.vToGodown = 'Roll Material Godown'
            AND EXISTS (
                SELECT 1 FROM MISLOOMProductionEntryNew e WITH (NOLOCK)
                WHERE e.CompanyName = r.vCompanyName AND e.RollNo = r.vItemCode
                  AND CAST(e.Sysdate AS date) = CAST(r.dSysdate AS date)
            )
      )
      AND NOT (
            UPPER(REPLACE(ISNULL(r.vFromGodown, ''), ' ', '')) IN ('NEEDLELOOMGODOWN', 'NEEDLELOOM')
            AND r.vToGodown = 'Roll Material Godown'
            AND EXISTS (
                SELECT 1 FROM misneedleloomproductionentry n WITH (NOLOCK)
                WHERE n.CompanyName = r.vCompanyName AND n.RollNo = r.vItemCode
                  AND CAST(n.Sysdate AS date) = CAST(r.dSysdate AS date)
            )
      )
    GROUP BY r.vToGodown;

    INSERT @Move (Place, Kg)
    SELECT ISNULL(NULLIF(RTRIM(c.warehouse), ''), 'Cutting Godown'), CAST(SUM(ABS(ISNULL(c.Netwt, 0))) AS decimal(18, 3))
    FROM CuttingEntry c WITH (NOLOCK)
    WHERE c.companyname = @Company
      AND c.FgItemcode = @Item
      AND CAST(c.sysdate AS date) >= @After
    GROUP BY ISNULL(NULLIF(RTRIM(c.warehouse), ''), 'Cutting Godown');

    INSERT @Move (Place, Kg)
    SELECT ISNULL(NULLIF(RTRIM(c.warehouse), ''), 'Cutting Godown'), CAST(-SUM(ABS(ISNULL(c.FinNetwt, 0))) AS decimal(18, 3))
    FROM CuttingEntry c WITH (NOLOCK)
    WHERE c.companyname = @Company
      AND c.FgCutitemcode = @Item
      AND CAST(c.sysdate AS date) >= @After
    GROUP BY ISNULL(NULLIF(RTRIM(c.warehouse), ''), 'Cutting Godown');

    INSERT @Move (Place, Kg)
    SELECT ISNULL(NULLIF(RTRIM(c.warehouse), ''), 'Cutting Godown'), CAST(-SUM(ABS(ISNULL(c.WastageInKG, 0))) AS decimal(18, 3))
    FROM CuttingEntry c WITH (NOLOCK)
    WHERE c.companyname = @Company
      AND @Item = 'WIP00031'
      AND CAST(c.sysdate AS date) >= @After
    GROUP BY ISNULL(NULLIF(RTRIM(c.warehouse), ''), 'Cutting Godown');

    INSERT @Lines (Place, Kg)
    SELECT Place, SUM(Kg)
    FROM @Move
    WHERE NULLIF(RTRIM(ISNULL(Place, '')), '') IS NOT NULL
      AND UPPER(RTRIM(Place)) NOT IN ('STORE', 'STORE DEPARTMENT')
    GROUP BY Place;

    DECLARE @Sum TABLE (Place varchar(150), Kg decimal(18, 3));
    INSERT @Sum (Place, Kg)
    SELECT Place, SUM(Kg)
    FROM @Lines
    GROUP BY Place
    HAVING ABS(SUM(Kg)) > 0.001;

    DELETE FROM @Lines;
    INSERT @Lines (Place, Kg)
    SELECT Place, Kg FROM @Sum;

    RETURN;
END
GO

CREATE OR ALTER FUNCTION dbo.fn_StockBookAsOn
(
    @CompanyName varchar(150),
    @ItemCode    varchar(50),
    @AsOf        date
)
RETURNS decimal(18, 3)
AS
BEGIN
    DECLARE @Kg decimal(18, 3);

    SELECT @Kg = SUM(Kg)
    FROM dbo.fn_StockBookLines(@CompanyName, @ItemCode, @AsOf);

    RETURN ISNULL(@Kg, 0);
END
GO

CREATE OR ALTER PROCEDURE dbo.SP_STOCKANALYSIS_BOOK_DTL
    @CompanyName varchar(150),
    @ItemCode    varchar(50),
    @AsOf        date
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Place, CAST(SUM(Kg) AS decimal(18, 3)) AS Kg, CAST('' AS varchar(300)) AS Note
    INTO #lines
    FROM dbo.fn_StockBookLines(@CompanyName, @ItemCode, @AsOf)
    GROUP BY Place;

    -- Aditya, 17 Dec 2026. Same roll rules as the K.P. roll mail and the transfer screen.
    DECLARE @Today date = CAST(GETDATE() AS date);
    DECLARE @AsOfEnd date = DATEADD(day, 1, @AsOf);

    CREATE TABLE #rolls (
        Place varchar(150) COLLATE DATABASE_DEFAULT,
        RollNo varchar(80) COLLATE DATABASE_DEFAULT,
        vType varchar(20) COLLATE DATABASE_DEFAULT,
        Kg decimal(18, 3)
    );

    -- A packing list is sold once it is mapped to a document, as the Despatch stock move treats it.
    -- Export invoices date it from Packinglist, domestic invoices from DomesticInvoice (InvType holds
    -- the full number). Challans and other mappings carry no date, so they count from the mapping.
    SELECT DISTINCT mp.CompanyName COLLATE DATABASE_DEFAULT AS CompanyName,
        mp.PackingListNo COLLATE DATABASE_DEFAULT AS PackingListNo
    INTO #soldLists
    FROM Despatch.dbo.MappPackingList mp WITH (NOLOCK)
    OUTER APPLY (
        SELECT MIN(pk.Invoice_dt) AS Dt FROM Despatch.dbo.Packinglist pk WITH (NOLOCK)
        WHERE pk.CompanyName = mp.CompanyName AND pk.Invoice_no = mp.InvNo AND pk.Invoice_dt IS NOT NULL
    ) ex
    OUTER APPLY (
        SELECT MIN(di.InvDate) AS Dt FROM Despatch.dbo.DomesticInvoice di WITH (NOLOCK)
        WHERE di.CompanyName = mp.CompanyName AND di.InvType = mp.InvNo
    ) dom
    WHERE mp.CompanyName = @CompanyName
      AND (ISNULL(ex.Dt, dom.Dt) IS NULL OR ISNULL(ex.Dt, dom.Dt) < @AsOfEnd);

    SELECT vItemCode COLLATE DATABASE_DEFAULT AS vItemCode
    INTO #LoomGone
    FROM prod_rmd_inout WITH (NOLOCK)
    WHERE vToGodown IN ('Despatch Godown', 'Stock Adjustment Entry', 'Cutting Godown', 'FIBC Bag Godown', 'Small Bag Godown', 'Wastage Godown')
      AND vtype = 'Loom'
    GROUP BY vItemCode;
    CREATE CLUSTERED INDEX ix_LoomGone ON #LoomGone (vItemCode);

    IF @AsOf >= @Today
    BEGIN
        INSERT INTO #rolls (Place, RollNo, vType, Kg)
        SELECT v.Godown, v.RollNo, 'Loom', CAST(ROUND(v.fPendingQty, 3) AS decimal(18, 3))
        FROM (
            SELECT ISNULL(CuttingRollNo, RollNo) AS RollNo, fPendingQty,
                CASE WHEN vToGodown IS NULL THEN Location ELSE vToGodown END AS Godown
            FROM vw_Prod_BeforeRMD WITH (NOLOCK)
            WHERE Companyname = @CompanyName
              AND FGItemCode = @ItemCode
              AND status = 'Loom'
              AND ISNULL(vStatus, 'Approved') = 'Approved'
              AND ROUND(fPendingQty, 2) > 0
        ) v
        WHERE ISNULL(v.Godown, '') <> ''
          AND v.Godown NOT IN ('FIBC Bag Godown', 'Small Bag Godown', 'Wastage Godown')
          AND NOT EXISTS (SELECT 1 FROM #LoomGone g WHERE g.vItemCode = REPLACE(v.RollNo, 'CUT', ''));

        INSERT INTO #rolls (Place, RollNo, vType, Kg)
        SELECT cte.vToGodown, cte.RollNo, 'NeedleLoom', CAST(ROUND(cte.fPendingQty, 3) AS decimal(18, 3))
        FROM (
            SELECT temp.RollNo,
                (ISNULL(temp.NetWt, rmd.fPendingQty) - ISNULL(c.CutInKG, 0)) AS fPendingQty,
                ISNULL(rmd.vToGodown, temp.Location) AS vToGodown, temp.FGItemcode
            FROM (
                SELECT RollNo, NetWt, 'NeedleLoom' AS status, 'Needle Loom Godown' AS Location, 'IN' AS Category,
                    MarketingOrdNo AS MarketingOrderno, fgitemcode AS FGItemcode
                FROM misneedleloomproductionentry WITH (NOLOCK)
                WHERE Companyname = @CompanyName AND fgitemcode = @ItemCode
                UNION ALL
                SELECT RollNo, NetWt, 'NeedleLoom', 'Needle Loom Godown', 'OUT', MarkatingInvNo, FGITEMCODE
                FROM MISNeedleOutsideRollEntry WITH (NOLOCK)
                WHERE Companyname = @CompanyName AND FGITEMCODE = @ItemCode
            ) temp
            LEFT JOIN (
                SELECT vItemCode, vToGodown, fPendingQty, vType, vCategory, (vItemCode + vType) AS VRolls
                FROM (
                    SELECT INTOT.vItemCode, INTOT.vToGodown, INTOT.fPendingQty, INTOT.vType, INTOT.vCategory
                    FROM Prod_RMD_InOut INTOT WITH (NOLOCK)
                    INNER JOIN (
                        SELECT MAX(iSrNo) AS MaxIsrNo
                        FROM Prod_RMD_InOut WITH (NOLOCK)
                        WHERE vType = 'NeedleLoom' AND vCompanyName = @CompanyName
                        GROUP BY vItemCode, vType, vCompanyName, vCategory
                    ) mx ON mx.MaxIsrNo = INTOT.iSrNo
                    WHERE INTOT.vType = 'NeedleLoom' AND INTOT.vCompanyName = @CompanyName
                ) a
            ) rmd ON temp.RollNo = rmd.vItemCode
                AND rmd.vType = temp.status
                AND (rmd.vCategory = '' OR rmd.vCategory = temp.Category)
                AND temp.RollNo + temp.status = rmd.VRolls
            LEFT JOIN (
                SELECT RollNo, PONO AS CUTPONO, SUM(ISNULL(FinNetwt, 0) + ISNULL(wastageinkg, 0)) AS CutInKG
                FROM CuttingEntry WITH (NOLOCK)
                WHERE RollType = 'Needleloom' AND CompanyName = @CompanyName
                GROUP BY RollNo, PONO
            ) c ON c.RollNo = temp.RollNo AND temp.status = 'NeedleLoom' AND temp.MarketingOrderno = c.CUTPONO
        ) cte
        INNER JOIN item i WITH (NOLOCK) ON cte.FGItemcode = i.ItemCode AND i.CompanyName = @CompanyName
        WHERE cte.fPendingQty > 0
          AND ISNULL(cte.vToGodown, '') <> ''
          AND cte.vToGodown NOT IN ('FIBC Bag Godown', 'Small Bag Godown', 'Wastage Godown')
          AND NOT EXISTS (
                SELECT 1 FROM prod_rmd_inout x WITH (NOLOCK)
                WHERE x.vItemCode = cte.RollNo AND x.vCompanyName = @CompanyName
                  AND x.vType = 'NeedleLoom'
                  AND x.vToGodown IN ('Despatch Godown', 'Stock Adjustment Entry', 'Wastage Godown')
          );

        INSERT INTO #rolls (Place, RollNo, vType, Kg)
        SELECT 'Despatch Godown', a.vItemCode, a.vType, CAST(a.fPendingQty AS decimal(18, 3))
        FROM Prod_RMD_InOut a WITH (NOLOCK)
        INNER JOIN (
            SELECT vItemCode, MAX(iSrNo) AS iSrNo
            FROM Prod_RMD_InOut WITH (NOLOCK)
            WHERE vStatus = 'Approved' AND vCompanyName = @CompanyName AND FGITEMCODE = @ItemCode
            GROUP BY vItemCode
        ) m ON m.iSrNo = a.iSrNo
        WHERE a.vToGodown = 'Despatch Godown'
          AND a.fPendingQty > 0.001
          AND a.dSysdate >= '2026-12-01'
          AND a.vType IN ('Loom', 'NeedleLoom')
          AND NOT EXISTS (
                SELECT 1
                FROM MISRollforDespatch r WITH (NOLOCK)
                INNER JOIN #soldLists s
                    ON s.CompanyName = r.Companyname COLLATE DATABASE_DEFAULT
                   AND s.PackingListNo = r.PACKINGLISTNO COLLATE DATABASE_DEFAULT
                WHERE r.Companyname = a.vCompanyName AND r.RollNO = a.vItemCode
          );
    END
    ELSE
    BEGIN
        INSERT INTO #rolls (Place, RollNo, vType, Kg)
        SELECT a.vToGodown, a.vItemCode, a.vType, CAST(a.fPendingQty AS decimal(18, 3))
        FROM Prod_RMD_InOut a WITH (NOLOCK)
        INNER JOIN item i WITH (NOLOCK) ON i.ItemCode = a.FGITEMCODE AND i.CompanyName = a.vCompanyName
        WHERE a.vCompanyName = @CompanyName
          AND a.FGITEMCODE = @ItemCode
          AND a.vType IN ('Loom', 'NeedleLoom')
          AND a.vStatus = 'Approved'
          AND ROUND(a.fPendingQty, 2) > 0
          AND a.dSysdate < @AsOfEnd
          AND a.vToGodown NOT IN ('FIBC Bag Godown', 'Small Bag Godown', 'Wastage Godown', 'Invoiced', 'Stock Adjustment Entry')
          AND NOT EXISTS (
                SELECT 1 FROM MISLaminationEntry l WITH (NOLOCK)
                WHERE l.Companyname = a.vCompanyName
                  AND l.URollNo = a.vItemCode
                  AND l.HodApprove = 'Approved'
                  AND CAST(l.Sysdate AS date) < @AsOfEnd
          )
          AND (
                a.vToGodown <> 'Despatch Godown'
                OR (a.dSysdate >= '2026-12-01' AND NOT EXISTS (
                        SELECT 1
                        FROM MISRollforDespatch r WITH (NOLOCK)
                        INNER JOIN #soldLists s
                            ON s.CompanyName = r.Companyname COLLATE DATABASE_DEFAULT
                           AND s.PackingListNo = r.PACKINGLISTNO COLLATE DATABASE_DEFAULT
                        WHERE r.Companyname = a.vCompanyName AND r.RollNO = a.vItemCode
                    ))
          )
          AND a.iSrNo = (
                SELECT MAX(b.iSrNo)
                FROM Prod_RMD_InOut b WITH (NOLOCK)
                WHERE b.vCompanyName = a.vCompanyName
                  AND b.vItemCode = a.vItemCode
                  AND b.vType = a.vType
                  AND b.dSysdate < @AsOfEnd
          )
          AND (
                a.vToGodown IN (SELECT Place FROM #lines WHERE Place NOT IN ('Store'))
                OR a.vToGodown = 'Roll Material Godown'
                OR a.vToGodown = 'Despatch Godown'
                OR a.vToGodown = 'Lamination Godown'
          );

        -- A laminated roll is born on the lamination entry. A later hop moves it.
        INSERT INTO #rolls (Place, RollNo, vType, Kg)
        SELECT ISNULL(h.vToGodown, 'Lamination Godown'), l.RollNo, 'Loom', CAST(l.NetWt AS decimal(18, 3))
        FROM MISLaminationEntry l WITH (NOLOCK)
        OUTER APPLY (
            SELECT TOP 1 b.vToGodown
            FROM Prod_RMD_InOut b WITH (NOLOCK)
            WHERE b.vCompanyName = l.Companyname
              AND b.vItemCode = l.RollNo
              AND b.vType = 'Loom'
              AND b.vStatus = 'Approved'
              AND b.dSysdate < @AsOfEnd
            ORDER BY b.iSrNo DESC
        ) h
        WHERE l.Companyname = @CompanyName
          AND l.FGLAMCode = @ItemCode
          AND l.HodApprove = 'Approved'
          AND CAST(l.Sysdate AS date) < @AsOfEnd
          AND ISNULL(l.NetWt, 0) > 0
          AND ISNULL(h.vToGodown, 'Lamination Godown') NOT IN ('FIBC Bag Godown', 'Small Bag Godown', 'Wastage Godown', 'Invoiced', 'Stock Adjustment Entry')
          AND NOT EXISTS (SELECT 1 FROM #rolls r WHERE r.RollNo = l.RollNo)
          AND (
                ISNULL(h.vToGodown, 'Lamination Godown') <> 'Despatch Godown'
                OR NOT EXISTS (
                    SELECT 1
                    FROM MISRollforDespatch r WITH (NOLOCK)
                    INNER JOIN #soldLists s
                        ON s.CompanyName = r.Companyname COLLATE DATABASE_DEFAULT
                       AND s.PackingListNo = r.PACKINGLISTNO COLLATE DATABASE_DEFAULT
                    WHERE r.Companyname = l.Companyname AND r.RollNO = l.RollNo
                )
          );

        -- Needle production writes the roll. The hop is added when the roll later moves.
        INSERT INTO #rolls (Place, RollNo, vType, Kg)
        SELECT 'Roll Material Godown', n.RollNo, 'NeedleLoom', CAST(n.NetWt AS decimal(18, 3))
        FROM misneedleloomproductionentry n WITH (NOLOCK)
        WHERE n.CompanyName = @CompanyName
          AND n.FGITEMCODE = @ItemCode
          AND ISNULL(n.HODApprove, '') = 'Approved'
          AND CAST(n.Sysdate AS date) < @AsOfEnd
          AND ISNULL(n.NetWt, 0) > 0
          AND NOT EXISTS (
                SELECT 1 FROM Prod_RMD_InOut b WITH (NOLOCK)
                WHERE b.vCompanyName = n.CompanyName AND b.vItemCode = n.RollNo AND b.vType = 'NeedleLoom'
                  AND b.dSysdate < @AsOfEnd
          )
          AND NOT EXISTS (SELECT 1 FROM #rolls r WHERE r.RollNo = n.RollNo);
    END

    -- FIBC bags are bails, not rolls. A bail sits in FIBC Bag Godown until its despatch,
    -- then in Despatch Godown until the packing list is mapped to an invoice or challan.
    SELECT b.BailNo, b.BuyerOrdNo, CAST(ISNULL(b.BailPcs, 0) AS int) AS Pcs,
        CAST(ISNULL(b.BailWt, 0) AS decimal(18, 3)) AS Kg
    INTO #bails
    FROM FIBCBailingEntry b WITH (NOLOCK)
    WHERE b.CompanyName = @CompanyName
      AND b.FGItemCode = @ItemCode
      AND b.SysDate < @AsOfEnd
      AND ISNULL(b.BailWt, 0) > 0;

    INSERT INTO #rolls (Place, RollNo, vType, Kg)
    SELECT 'FIBC Bag Godown', b.BailNo + ' - ' + CONVERT(varchar(12), b.Pcs) + ' pcs', 'Bail', b.Kg
    FROM #bails b
    WHERE NOT EXISTS (
        SELECT 1 FROM FIBCDespatch d WITH (NOLOCK)
        WHERE d.CompanyName = @CompanyName AND d.BailNo = b.BailNo
          AND ISNULL(d.PONO, '') = ISNULL(b.BuyerOrdNo, '')
          AND d.sysdate < @AsOfEnd
    );

    INSERT INTO #rolls (Place, RollNo, vType, Kg)
    SELECT 'Despatch Godown', d.BailNo + ' - ' + CONVERT(varchar(12), CAST(ISNULL(d.Qty, b.Pcs) AS int)) + ' pcs', 'Bail',
        CAST(ISNULL(d.Wt, b.Kg) AS decimal(18, 3))
    FROM #bails b
    INNER JOIN FIBCDespatch d WITH (NOLOCK)
        ON d.CompanyName = @CompanyName AND d.BailNo = b.BailNo
       AND ISNULL(d.PONO, '') = ISNULL(b.BuyerOrdNo, '')
       AND d.sysdate < @AsOfEnd
    WHERE NOT EXISTS (
        SELECT 1 FROM #soldLists s
        WHERE s.CompanyName = d.CompanyName COLLATE DATABASE_DEFAULT
          AND s.PackingListNo = d.PACKINGLISTNO COLLATE DATABASE_DEFAULT
    );

    DECLARE @ReturnJw decimal(18, 3) = (
        SELECT CAST(SUM(f.Qty) AS decimal(18, 3))
        FROM Despatch.dbo.vw_SubChallanListMulti f WITH (NOLOCK)
        WHERE f.ProcessorName = @CompanyName
          AND f.Itemcode = @ItemCode
          AND CAST(f.Date AS date) <= @AsOf
          AND (ISNULL(f.iscancel, 'no') = 'no' OR ISNULL(f.iscancel, '') = '')
    );

    UPDATE L
    SET Note = CASE
        WHEN ISNULL(@ReturnJw, 0) > 0.05 AND ABS((L.Kg - C.CardKg) - @ReturnJw) <= 0.05
            THEN 'Return JW (Others) ' + CONVERT(varchar(30), @ReturnJw) + ' kg sits on the subsidiary challan, not on a roll. Roll cards are ' + CONVERT(varchar(30), C.CardKg) + ' kg.'
        WHEN ISNULL(@ReturnJw, 0) > 0.05
            THEN 'Return JW (Others) ' + CONVERT(varchar(30), @ReturnJw) + ' kg sits on the subsidiary challan, not on a roll. Roll cards are ' + CONVERT(varchar(30), C.CardKg) + ' kg and do not equal this godown book.'
        ELSE 'Roll cards are ' + CONVERT(varchar(30), C.CardKg) + ' kg and do not equal this godown book.'
    END
    FROM #lines L
    INNER JOIN (
        SELECT Place, CAST(SUM(Kg) AS decimal(18, 3)) AS CardKg
        FROM #rolls
        GROUP BY Place
    ) C ON C.Place = L.Place
    WHERE ABS(C.CardKg - L.Kg) > 0.05;

    SELECT Place, Kg, Note
    FROM (
        SELECT Place, Kg, Note, 0 AS SortKey
        FROM #lines
        UNION ALL
        SELECT 'Total', CAST(ISNULL(SUM(Kg), 0) AS decimal(18, 3)), '', 1
        FROM #lines
    ) Lines
    ORDER BY SortKey, Place;

    SELECT ISNULL(Place, ''), ISNULL(RollNo, ''), Kg
    FROM #rolls
    WHERE NULLIF(RTRIM(ISNULL(Place, '')), '') IS NOT NULL
      AND NULLIF(RTRIM(ISNULL(RollNo, '')), '') IS NOT NULL
    ORDER BY Place, RollNo;
END
GO
