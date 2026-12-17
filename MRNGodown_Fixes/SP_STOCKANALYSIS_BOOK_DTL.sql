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
    DECLARE @Today date = CAST(GETDATE() AS date);
    DECLARE @Company varchar(150) = @CompanyName;
    DECLARE @Item varchar(50) = @ItemCode;

    INSERT @Lines (Place, Kg)
    SELECT WareHouseName, CAST(ISNULL(StkInHand, 0) AS decimal(18, 3))
    FROM WareHouse WITH (NOLOCK)
    WHERE CompanyName = @Company
      AND ItemCode = @Item
      AND WareHouseName NOT IN ('Store', 'Store Department')
      AND ABS(ISNULL(StkInHand, 0)) > 0.001;

    IF @AsOf IS NULL OR @AsOf >= @Today
        RETURN;

    DECLARE @Move TABLE (Place varchar(150), Kg decimal(18, 3));

    INSERT @Move (Place, Kg)
    SELECT vFromGodown, CAST(SUM(fPendingQty) AS decimal(18, 3))
    FROM prod_rmd_inout WITH (NOLOCK)
    WHERE vCompanyName = @Company
      AND FGITEMCODE = @Item
      AND vtype IN ('Loom', 'NeedleLoom')
      AND vStatus = 'Approved'
      AND dSysdate >= DATEADD(day, 1, @AsOf)
      AND vToGodown NOT IN ('FIBC Bag Godown', 'Small Bag Godown')
    GROUP BY vFromGodown;

    INSERT @Move (Place, Kg)
    SELECT vToGodown, CAST(SUM(-fPendingQty) AS decimal(18, 3))
    FROM prod_rmd_inout WITH (NOLOCK)
    WHERE vCompanyName = @Company
      AND FGITEMCODE = @Item
      AND vtype IN ('Loom', 'NeedleLoom')
      AND vStatus = 'Approved'
      AND dSysdate >= DATEADD(day, 1, @AsOf)
      AND vToGodown NOT IN ('FIBC Bag Godown', 'Small Bag Godown')
    GROUP BY vToGodown;

    INSERT @Move (Place, Kg)
    SELECT vFromGodown, CAST(SUM(fPendingQty) AS decimal(18, 3))
    FROM prod_rmd_inout WITH (NOLOCK)
    WHERE vCompanyName = @Company
      AND FGITEMCODE = @Item
      AND vtype IN ('Loom', 'NeedleLoom')
      AND vStatus = 'Approved'
      AND dSysdate >= DATEADD(day, 1, @AsOf)
      AND vToGodown IN ('FIBC Bag Godown', 'Small Bag Godown')
    GROUP BY vFromGodown;

    INSERT @Move (Place, Kg)
    SELECT 'Lamination Godown', CAST(SUM(UNetWt) AS decimal(18, 3))
    FROM MISLaminationEntry WITH (NOLOCK)
    WHERE Companyname = @Company
      AND FGItemCode = @Item
      AND HodApprove = 'Approved'
      AND Sysdate >= DATEADD(day, 1, @AsOf);

    INSERT @Move (Place, Kg)
    SELECT 'Lamination Godown', CAST(SUM(-NetWt) AS decimal(18, 3))
    FROM MISLaminationEntry WITH (NOLOCK)
    WHERE Companyname = @Company
      AND FGLAMCode = @Item
      AND HodApprove = 'Approved'
      AND Sysdate >= DATEADD(day, 1, @AsOf);

    INSERT @Lines (Place, Kg)
    SELECT Place, SUM(Kg)
    FROM @Move
    WHERE Place IS NOT NULL
    GROUP BY Place;

    DELETE L
    FROM @Lines L
    JOIN (
        SELECT Place
        FROM @Lines
        GROUP BY Place
        HAVING ABS(SUM(Kg)) <= 0.001
    ) Z ON Z.Place = L.Place;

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

    SELECT vItemCode COLLATE DATABASE_DEFAULT AS vItemCode
    INTO #LoomGone
    FROM prod_rmd_inout WITH (NOLOCK)
    WHERE vToGodown IN ('Despatch Godown', 'Stock Adjustment Entry', 'Cutting Godown', 'FIBC Bag Godown', 'Small Bag Godown')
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
          AND v.Godown NOT IN ('FIBC Bag Godown', 'Small Bag Godown')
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
          AND cte.vToGodown NOT IN ('FIBC Bag Godown', 'Small Bag Godown')
          AND NOT EXISTS (
                SELECT 1 FROM prod_rmd_inout x WITH (NOLOCK)
                WHERE x.vItemCode = cte.RollNo AND x.vCompanyName = @CompanyName
                  AND x.vType = 'NeedleLoom'
                  AND x.vToGodown IN ('Despatch Godown', 'Stock Adjustment Entry')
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
                INNER JOIN Despatch.dbo.MappPackingList mp WITH (NOLOCK)
                    ON mp.CompanyName = r.Companyname COLLATE DATABASE_DEFAULT
                   AND mp.PackingListNo = r.PACKINGLISTNO COLLATE DATABASE_DEFAULT
                INNER JOIN Despatch.dbo.Packinglist pk WITH (NOLOCK)
                    ON pk.CompanyName = mp.CompanyName COLLATE DATABASE_DEFAULT
                   AND pk.Invoice_no = mp.InvNo COLLATE DATABASE_DEFAULT
                WHERE r.Companyname = a.vCompanyName AND r.RollNO = a.vItemCode
                  AND pk.Invoice_dt IS NOT NULL
                  AND pk.Invoice_dt < @AsOfEnd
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
          AND a.vToGodown NOT IN ('FIBC Bag Godown', 'Small Bag Godown')
          AND (
                a.vToGodown = 'Despatch Godown'
                OR (a.vType = 'Loom' AND NOT EXISTS (SELECT 1 FROM #LoomGone g WHERE g.vItemCode = REPLACE(a.vItemCode, 'CUT', '')))
                OR (a.vType = 'NeedleLoom' AND NOT EXISTS (
                        SELECT 1 FROM prod_rmd_inout x WITH (NOLOCK)
                        WHERE x.vItemCode = a.vItemCode AND x.vCompanyName = a.vCompanyName
                          AND x.vType = 'NeedleLoom'
                          AND x.vToGodown IN ('Despatch Godown', 'Stock Adjustment Entry')
                    ))
          )
          AND (
                a.vToGodown <> 'Despatch Godown'
                OR (a.dSysdate >= '2026-12-01' AND NOT EXISTS (
                        SELECT 1
                        FROM MISRollforDespatch r WITH (NOLOCK)
                        INNER JOIN Despatch.dbo.MappPackingList mp WITH (NOLOCK)
                            ON mp.CompanyName = r.Companyname COLLATE DATABASE_DEFAULT
                           AND mp.PackingListNo = r.PACKINGLISTNO COLLATE DATABASE_DEFAULT
                        INNER JOIN Despatch.dbo.Packinglist pk WITH (NOLOCK)
                            ON pk.CompanyName = mp.CompanyName COLLATE DATABASE_DEFAULT
                           AND pk.Invoice_no = mp.InvNo COLLATE DATABASE_DEFAULT
                        WHERE r.Companyname = a.vCompanyName AND r.RollNO = a.vItemCode
                          AND pk.Invoice_dt IS NOT NULL
                          AND pk.Invoice_dt < @AsOfEnd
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
          );
    END

    DECLARE @DespatchRollBook date = '2026-12-07';

    IF @AsOf >= @DespatchRollBook
    BEGIN
        UPDATE L
        SET Kg = C.CardKg, Note = ''
        FROM #lines L
        INNER JOIN (
            SELECT Place, CAST(SUM(Kg) AS decimal(18, 3)) AS CardKg
            FROM #rolls
            WHERE Place = 'Despatch Godown'
            GROUP BY Place
        ) C ON C.Place = L.Place
        WHERE L.Place = 'Despatch Godown';
    END

    UPDATE L
    SET Note = 'Roll cards are ' + CONVERT(varchar(30), C.CardKg) + ' kg and do not equal this godown book.'
    FROM #lines L
    INNER JOIN (
        SELECT Place, CAST(SUM(Kg) AS decimal(18, 3)) AS CardKg
        FROM #rolls
        GROUP BY Place
    ) C ON C.Place = L.Place
    WHERE ABS(C.CardKg - L.Kg) > 0.05
      AND NOT (L.Place = 'Despatch Godown' AND @AsOf >= @DespatchRollBook);

    SELECT Place, Kg, Note
    FROM (
        SELECT Place, Kg, Note, 0 AS SortKey
        FROM #lines
        UNION ALL
        SELECT 'Total', CAST(ISNULL(SUM(Kg), 0) AS decimal(18, 3)), '', 1
        FROM #lines
    ) Lines
    ORDER BY SortKey, Place;

    SELECT Place, RollNo, Kg
    FROM #rolls
    ORDER BY Place, RollNo;
END
GO
