-- STOCK-BOOK — deploy this before the stock analysis copy.
-- fn_StockBookAsOn is the item-wise closing in SP_STOCKANALYSIS_RPT_ALL_BOOK.
-- SP_STOCKANALYSIS_BOOK_DTL is the click. Its godown lines add up to that closing.
-- The second result is the rolls under Roll Material and Despatch.
-- A roll is listed only when it is still in that godown.
-- Roll Material keeps a loom roll that still has a loom card or an outside loom card,
-- and a needle-loom roll that still has a needle-loom card or an outside needle-loom card.
-- Despatch keeps a roll sent on or after 1 Dec 2026.
-- A packing-list map alone is not removed: that took rolls still on the book.
-- The screen keeps the mismatch note and still lists every roll under that godown.
-- Older Despatch cards were never added to the book, so they are not listed.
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

    SELECT a.vToGodown AS Place, a.vItemCode AS RollNo, a.vType, CAST(a.fPendingQty AS decimal(18, 3)) AS Kg
    INTO #rolls
    FROM Prod_RMD_InOut a WITH (NOLOCK)
    WHERE a.vCompanyName = @CompanyName
      AND a.FGITEMCODE = @ItemCode
      AND a.vType IN ('Loom', 'NeedleLoom')
      AND a.vStatus = 'Approved'
      AND ROUND(a.fPendingQty, 2) > 0
      AND a.dSysdate < DATEADD(day, 1, @AsOf)
      AND (
            a.vToGodown = 'Roll Material Godown'
            OR (a.vToGodown = 'Despatch Godown' AND a.dSysdate >= '2026-12-01')
            OR a.vToGodown IN (SELECT Place FROM #lines WHERE Place NOT IN ('Roll Material Godown', 'Despatch Godown', 'Store'))
      )
      AND a.iSrNo = (
            SELECT MAX(b.iSrNo)
            FROM Prod_RMD_InOut b WITH (NOLOCK)
            WHERE b.vCompanyName = a.vCompanyName
              AND b.vItemCode = a.vItemCode
              AND b.vType = a.vType
              AND b.dSysdate < DATEADD(day, 1, @AsOf)
      );

    DELETE r
    FROM #rolls r
    WHERE r.Place = 'Roll Material Godown'
      AND r.vType = 'Loom'
      AND NOT EXISTS (
            SELECT 1 FROM MISLOOMProductionEntryNew loom WITH (NOLOCK)
            WHERE loom.CompanyName = @CompanyName AND loom.RollNo = r.RollNo AND loom.FGItemCode = @ItemCode
      )
      AND NOT EXISTS (
            SELECT 1 FROM MISOutsideRollEntry o WITH (NOLOCK)
            WHERE o.CompanyName = @CompanyName AND o.RollNo = r.RollNo AND o.FGItemCode = @ItemCode
      );

    DELETE r
    FROM #rolls r
    WHERE r.Place = 'Roll Material Godown'
      AND r.vType = 'NeedleLoom'
      AND NOT EXISTS (
            SELECT 1 FROM misneedleloomproductionentry needle WITH (NOLOCK)
            WHERE needle.CompanyName = @CompanyName AND needle.RollNo = r.RollNo AND needle.FGITEMCODE = @ItemCode
      )
      AND NOT EXISTS (
            SELECT 1 FROM MISNeedleOutsideRollEntry o WITH (NOLOCK)
            WHERE o.Companyname = @CompanyName AND o.RollNo = r.RollNo AND o.FGITEMCODE = @ItemCode
      );

    UPDATE L
    SET Note = 'Roll cards are ' + CONVERT(varchar(30), C.CardKg) + ' kg and do not equal this godown book.'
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

    SELECT Place, RollNo, Kg
    FROM #rolls
    ORDER BY Place, RollNo;
END
GO
