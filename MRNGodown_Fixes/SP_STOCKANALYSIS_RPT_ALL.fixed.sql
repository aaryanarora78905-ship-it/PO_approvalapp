-- Warehouse ledger for dbo.SP_STOCKANALYSIS_RPT_ALL_BOOK.
-- Opening is the warehouse at the end of the day before Date From.
-- Closing is the warehouse at the end of Date To.
-- A document dated after today has already changed WareHouse.StkInHand, so those
-- later movements are rolled back too. Period columns still stop at Date To.
-- Opening JW (Others) is the balance before Date From, including a job-in receipt
-- that is already in the godown. Those kilograms stay out of Op.Factory Owned.
-- Purchase, production, consumption, sales and adjustments
-- are the kilograms written to WarehouseStoreinwards / WarehouseStoreoutwards.
-- Loom WIP, FIBC WIP and Small Bags WIP are the same material under a new item
-- code. Those kilograms are Warehouse Transfer In and Warehouse Transfer Out.
-- A move between two of this company's godowns is only a location change, so it
-- is left out of Warehouse Inwards and Br Transfer Sent.
-- except SF WIP item codes (Deptt SF, ItemCode LIKE WIP%): those use roll
-- transfers, lamination, outside-roll purchase and the domestic invoice sale.
-- A move to or from Invoiced is that sale, not a godown transfer. A roll leaving
-- the loom for Roll Material is an inward and an outward, not production.
-- Approved loom and needle entry rows are the production. Their bobbins are the
-- consumption. A purchased outside roll is not a transfer out of the loom.
-- A subsidiary return from Job Worker onto a godown is a warehouse inward,
-- so those kilograms are not left over as opening stock.
-- Today's WareHouse.StkInHand (Store and Store Department excluded) is the anchor,
-- so any From/To uses the same rows. dbo.SP_STOCKANALYSIS_RPT_ALL is not changed.
-- The form reads the second result set.

CREATE OR ALTER PROCEDURE [dbo].[SP_STOCKANALYSIS_RPT_ALL_BOOK]
(
	@companyname StringArray READONLY,
	@DATEFROM DATE,
	@DATEto DATE,
	@RptType int = 0,
	@intOp int = 0,
	-- Aditya, 15 Dec 2026. 1 = return only the grid, so the 10:00 mail job can read it.
	-- The stock screen does not pass this, so it still receives both result sets.
	@SkipReady bit = 0,
	-- A number cell asks for the lines behind that column. The grid call leaves these empty.
	@CellItem varchar(50) = NULL,
	@CellColumn varchar(40) = NULL
) AS
BEGIN
	SET NOCOUNT ON;

	DECLARE @ParaDATEFROM date = @DATEFROM;
	DECLARE @ParaDATEto date = @DATEto;
	DECLARE @qtyPar int = 3;

	IF @ParaDATEto < @ParaDATEFROM
		SET @ParaDATEto = @ParaDATEFROM;

	CREATE TABLE #Co (
		CompanyName varchar(150) COLLATE DATABASE_DEFAULT PRIMARY KEY
	);
	INSERT INTO #Co (CompanyName)
	SELECT DISTINCT StringValue
	FROM @companyname
	WHERE StringValue IS NOT NULL AND LTRIM(RTRIM(StringValue)) <> '';

	CREATE TABLE #Now (
		CompanyName varchar(150) COLLATE DATABASE_DEFAULT,
		ItemCode varchar(50) COLLATE DATABASE_DEFAULT,
		NowKg decimal(18,3),
		PRIMARY KEY (CompanyName, ItemCode)
	);
	INSERT INTO #Now (CompanyName, ItemCode, NowKg)
	SELECT w.CompanyName, w.ItemCode, CAST(SUM(ISNULL(w.StkInHand, 0)) AS decimal(18,3))
	FROM WareHouse w WITH (NOLOCK)
	INNER JOIN #Co c ON c.CompanyName = w.CompanyName
	WHERE UPPER(RTRIM(w.WareHouseName)) NOT IN ('STORE', 'STORE DEPARTMENT')
	GROUP BY w.CompanyName, w.ItemCode;

	CREATE TABLE #Mv (
		CompanyName varchar(150) COLLATE DATABASE_DEFAULT,
		ItemCode varchar(50) COLLATE DATABASE_DEFAULT,
		MoveDate date,
		MoveType varchar(50) COLLATE DATABASE_DEFAULT,
		Qty decimal(18,3),
		Dir int,
		Godown varchar(220) COLLATE DATABASE_DEFAULT NOT NULL DEFAULT ''
	);

	-- Pair each job-in receipt line with one warehouse inward of the same item, date and kg.
	-- Two equal receipts on the same day stay separate, so a purchase is not treated as job-in.
	CREATE TABLE #JobInWh (
		TransId int NOT NULL PRIMARY KEY
	);
	;WITH wh AS (
		SELECT i.transid, i.companyname, i.Itemcode, CAST(i.sysdate AS date) AS MoveDate,
			CAST(ROUND(ABS(ISNULL(i.qty, 0)), 3) AS decimal(18,3)) AS Qty,
			ROW_NUMBER() OVER (
				PARTITION BY i.companyname, i.Itemcode, CAST(i.sysdate AS date), CAST(ROUND(ABS(ISNULL(i.qty, 0)), 3) AS decimal(18,3))
				ORDER BY i.transid) AS Rn
		FROM WarehouseStoreinwards i WITH (NOLOCK)
		INNER JOIN #Co c ON c.CompanyName = i.companyname
		WHERE i.sysdate >= @ParaDATEFROM
		  AND ABS(ISNULL(i.qty, 0)) > 0
		  AND UPPER(RTRIM(CASE WHEN NULLIF(RTRIM(ISNULL(i.towarehouse, '')), '') IS NULL THEN ISNULL(i.fromwarehouse, '') ELSE i.towarehouse END))
				NOT IN ('STORE', 'STORE DEPARTMENT')
		  AND NOT (
				ISNULL(i.fromwarehouse, '') LIKE '%Godown%'
				AND ISNULL(i.towarehouse, '') LIKE '%Godown%'
				AND ISNULL(i.fromwarehouse, '') NOT LIKE '%Wastage%'
				AND ISNULL(i.towarehouse, '') NOT LIKE '%Wastage%'
		  )
	),
	jb AS (
		SELECT s.companyname, s.ItemCode, CAST(s.SysDate AS date) AS MoveDate,
			CAST(ROUND(ABS(ISNULL(s.AcceptedQty, 0)), 3) AS decimal(18,3)) AS Qty,
			ROW_NUMBER() OVER (
				PARTITION BY s.companyname, s.ItemCode, CAST(s.SysDate AS date), CAST(ROUND(ABS(ISNULL(s.AcceptedQty, 0)), 3) AS decimal(18,3))
				ORDER BY s.SrNo) AS Rn
		FROM storeinwards s WITH (NOLOCK)
		INNER JOIN storeinwardspayment p WITH (NOLOCK)
			ON p.CompanyName = s.companyname AND p.SrNo = s.SrNo
		INNER JOIN #Co c ON c.CompanyName = s.companyname
		WHERE s.SysDate >= @ParaDATEFROM
		  AND p.Categoryseries IN ('JBIN-SE', 'JBIN-OT')
		  AND ISNULL(p.Cancel, '') <> 'Cancelled'
	)
	INSERT INTO #JobInWh (TransId)
	SELECT wh.transid
	FROM wh
	INNER JOIN jb
		ON jb.companyname = wh.companyname
	   AND jb.ItemCode = wh.Itemcode
	   AND jb.MoveDate = wh.MoveDate
	   AND ABS(jb.Qty - wh.Qty) < 0.05
	   AND jb.Rn = wh.Rn;

	-- Kilograms added onto a counted godown.
	INSERT INTO #Mv (CompanyName, ItemCode, MoveDate, MoveType, Qty, Dir, Godown)
	SELECT i.companyname, i.Itemcode, CAST(i.sysdate AS date),
		CASE
			WHEN EXISTS (SELECT 1 FROM #JobInWh j WHERE j.TransId = i.transid) THEN 'JobInBalance'
			WHEN UPPER(RTRIM(ISNULL(i.itemname, ''))) IN ('LOOM WIP', 'FIBC WIP', 'SMALL BAGS WIP')
				AND ISNULL(i.fromwarehouse, '') LIKE '%Plant%'
				THEN 'Warehouse Transfer In'
			WHEN CASE WHEN NULLIF(RTRIM(ISNULL(i.towarehouse, '')), '') IS NULL THEN ISNULL(i.fromwarehouse, '') ELSE i.towarehouse END LIKE '%Wastage%'
				THEN 'Total Production Own+JW'
			WHEN ISNULL(i.fromwarehouse, '') LIKE '%Plant%'
				AND CASE WHEN NULLIF(RTRIM(ISNULL(i.towarehouse, '')), '') IS NULL THEN ISNULL(i.fromwarehouse, '') ELSE i.towarehouse END LIKE '%Godown%'
				THEN 'Total Production Own+JW'
			WHEN ISNULL(i.fromwarehouse, '') LIKE '%Raw Material%'
				AND NULLIF(RTRIM(ISNULL(i.towarehouse, '')), '') IS NULL
				THEN 'Purchase'
			WHEN NULLIF(RTRIM(ISNULL(i.fromwarehouse, '')), '') IS NULL
				AND ISNULL(i.towarehouse, '') LIKE '%Godown%'
				AND ISNULL(i.towarehouse, '') NOT LIKE '%Wastage%'
				THEN 'Purchase'
			ELSE 'Warehouse Inwards'
		END,
		CAST(ABS(ISNULL(i.qty, 0)) AS decimal(18,3)),
		1,
		CASE
			WHEN NULLIF(RTRIM(ISNULL(i.fromwarehouse, '')), '') IS NOT NULL
			 AND NULLIF(RTRIM(ISNULL(i.towarehouse, '')), '') IS NOT NULL
			 AND RTRIM(i.fromwarehouse) <> RTRIM(i.towarehouse)
				THEN RTRIM(i.fromwarehouse) + ' to ' + RTRIM(i.towarehouse)
			WHEN NULLIF(RTRIM(ISNULL(i.towarehouse, '')), '') IS NOT NULL THEN RTRIM(i.towarehouse)
			ELSE ISNULL(RTRIM(i.fromwarehouse), '')
		END
	FROM WarehouseStoreinwards i WITH (NOLOCK)
	INNER JOIN #Co c ON c.CompanyName = i.companyname
	WHERE i.sysdate >= @ParaDATEFROM
	  AND ABS(ISNULL(i.qty, 0)) > 0
	  AND UPPER(RTRIM(CASE WHEN NULLIF(RTRIM(ISNULL(i.towarehouse, '')), '') IS NULL THEN ISNULL(i.fromwarehouse, '') ELSE i.towarehouse END))
			NOT IN ('STORE', 'STORE DEPARTMENT')
	  AND NOT (
			ISNULL(i.fromwarehouse, '') LIKE '%Godown%'
			AND ISNULL(i.towarehouse, '') LIKE '%Godown%'
			AND ISNULL(i.fromwarehouse, '') NOT LIKE '%Wastage%'
			AND ISNULL(i.towarehouse, '') NOT LIKE '%Wastage%'
	  );

	-- Kilograms taken off a counted godown.
	INSERT INTO #Mv (CompanyName, ItemCode, MoveDate, MoveType, Qty, Dir, Godown)
	SELECT o.companyname, o.itemcode, CAST(o.sysdate AS date),
		CASE
			WHEN ISNULL(o.fromwarehouse, '') LIKE '%Stock Adjustment%'
				OR ISNULL(o.towarehouse, '') LIKE '%Stock Adjustment%'
				THEN 'Stock Adjustment Entry'
			WHEN UPPER(RTRIM(ISNULL(o.fromwarehouse, ''))) IN ('GENERAL GODOWN', 'DESPATCH GODOWN')
				THEN 'Sales'
			WHEN UPPER(RTRIM(ISNULL(o.fromwarehouse, ''))) = 'LOOM GODOWN'
				AND UPPER(RTRIM(ISNULL(o.towarehouse, ''))) = 'LOOM'
				AND UPPER(RTRIM(ISNULL(o.itemname, ''))) <> 'LOOM WIP'
				THEN 'Warehouse Transfer Out'
			WHEN ISNULL(o.fromwarehouse, '') LIKE '%Loom%'
				AND (NULLIF(RTRIM(ISNULL(o.towarehouse, '')), '') IS NULL OR ISNULL(o.towarehouse, '') NOT LIKE '%Godown%')
				THEN 'Total Consumption Own+JW'
			WHEN ISNULL(o.towarehouse, '') LIKE '%Wastage%'
				THEN 'Stock Adjustment Entry'
			WHEN ISNULL(o.towarehouse, '') = 'Job Worker'
				THEN 'JobOutBalance'
			WHEN ISNULL(o.towarehouse, '') = 'Bailing'
				THEN 'Total Consumption Own+JW'
			WHEN UPPER(RTRIM(ISNULL(o.towarehouse, ''))) = 'CONSUMPTION OF JW'
				THEN 'Consumption of JW'
			WHEN ISNULL(o.towarehouse, '') LIKE '%Plant%'
				OR UPPER(RTRIM(ISNULL(o.towarehouse, ''))) = 'LAMINATION'
				THEN 'Total Consumption Own+JW'
			ELSE 'Br Transfer Sent'
		END,
		CAST(ABS(ISNULL(o.qty, 0)) AS decimal(18,3)),
		-1,
		CASE
			WHEN UPPER(RTRIM(ISNULL(o.fromwarehouse, ''))) = 'LOOM GODOWN'
				AND UPPER(RTRIM(ISNULL(o.towarehouse, ''))) = 'LOOM'
				AND UPPER(RTRIM(ISNULL(o.itemname, ''))) <> 'LOOM WIP'
				THEN RTRIM(o.fromwarehouse) + ' to Loom WIP'
			WHEN NULLIF(RTRIM(ISNULL(o.fromwarehouse, '')), '') IS NOT NULL
			 AND NULLIF(RTRIM(ISNULL(o.towarehouse, '')), '') IS NOT NULL
			 AND RTRIM(o.fromwarehouse) <> RTRIM(o.towarehouse)
				THEN RTRIM(o.fromwarehouse) + ' to ' + RTRIM(o.towarehouse)
			WHEN NULLIF(RTRIM(ISNULL(o.fromwarehouse, '')), '') IS NOT NULL THEN RTRIM(o.fromwarehouse)
			ELSE ISNULL(RTRIM(o.towarehouse), '')
		END
	FROM WarehouseStoreoutwards o WITH (NOLOCK)
	INNER JOIN #Co c ON c.CompanyName = o.companyname
	WHERE o.sysdate >= @ParaDATEFROM
	  AND ABS(ISNULL(o.qty, 0)) > 0
	AND UPPER(RTRIM(ISNULL(o.fromwarehouse, ''))) NOT IN ('STORE', 'STORE DEPARTMENT')
	  AND NOT (
			ISNULL(o.fromwarehouse, '') LIKE '%Godown%'
			AND ISNULL(o.towarehouse, '') LIKE '%Godown%'
			AND ISNULL(o.fromwarehouse, '') NOT LIKE '%Wastage%'
			AND ISNULL(o.towarehouse, '') NOT LIKE '%Wastage%'
	  );

	CREATE TABLE #WipSf (
		CompanyName varchar(150) COLLATE DATABASE_DEFAULT,
		ItemCode varchar(50) COLLATE DATABASE_DEFAULT,
		PRIMARY KEY (CompanyName, ItemCode)
	);
	INSERT INTO #WipSf (CompanyName, ItemCode)
	SELECT DISTINCT i.CompanyName, i.ItemCode
	FROM Item i WITH (NOLOCK)
	INNER JOIN #Co c ON c.CompanyName = i.CompanyName
	WHERE i.Deptt = 'SF' AND i.ItemCode LIKE 'WIP%'
	  AND ISNULL(i.GroupName, '') NOT LIKE '%Wastage%';

	DELETE m
	FROM #Mv m
	INNER JOIN #WipSf w ON w.CompanyName = m.CompanyName AND w.ItemCode = m.ItemCode;

	-- A subsidiary return adds the fabric onto the godown from Job Worker.
	-- That inward is not a roll, so keep it. Otherwise today's stock has no
	-- December movement and the kilograms are shown as opening.
	INSERT INTO #Mv (CompanyName, ItemCode, MoveDate, MoveType, Qty, Dir, Godown)
	SELECT i.companyname, i.Itemcode, CAST(i.sysdate AS date), 'Warehouse Inwards',
		CAST(ABS(ISNULL(i.qty, 0)) AS decimal(18,3)), 1,
		CASE
			WHEN NULLIF(RTRIM(ISNULL(i.towarehouse, '')), '') IS NOT NULL THEN RTRIM(i.fromwarehouse) + ' to ' + RTRIM(i.towarehouse)
			ELSE ISNULL(RTRIM(i.fromwarehouse), '')
		END
	FROM WarehouseStoreinwards i WITH (NOLOCK)
	INNER JOIN #WipSf w ON w.CompanyName = i.companyname AND w.ItemCode = i.Itemcode
	WHERE i.sysdate >= @ParaDATEFROM
	  AND ABS(ISNULL(i.qty, 0)) > 0
	  AND UPPER(RTRIM(ISNULL(i.fromwarehouse, ''))) = 'JOB WORKER'
	  AND UPPER(RTRIM(ISNULL(i.towarehouse, ''))) NOT IN ('STORE', 'STORE DEPARTMENT');

	-- Job out of a fabric item writes a store outward and does not move the roll.
	INSERT INTO #Mv (CompanyName, ItemCode, MoveDate, MoveType, Qty, Dir, Godown)
	SELECT o.companyname, o.itemcode, CAST(o.sysdate AS date), 'JobOutBalance',
		CAST(ABS(ISNULL(o.qty, 0)) AS decimal(18,3)), -1,
		CASE
			WHEN NULLIF(RTRIM(ISNULL(o.fromwarehouse, '')), '') IS NOT NULL THEN RTRIM(o.fromwarehouse) + ' to Job Worker'
			ELSE 'Job Worker'
		END
	FROM WarehouseStoreoutwards o WITH (NOLOCK)
	INNER JOIN #WipSf w ON w.CompanyName = o.companyname AND w.ItemCode = o.itemcode
	WHERE o.sysdate >= @ParaDATEFROM
	  AND ABS(ISNULL(o.qty, 0)) > 0
	  AND UPPER(RTRIM(ISNULL(o.towarehouse, ''))) = 'JOB WORKER';

	-- A fabric job-in that did not write an outside-roll card still has to move the closing.
	INSERT INTO #Mv (CompanyName, ItemCode, MoveDate, MoveType, Qty, Dir, Godown)
	SELECT i.companyname, i.Itemcode, CAST(i.sysdate AS date), 'JobInBalance',
		CAST(ABS(ISNULL(i.qty, 0)) AS decimal(18,3)), 1,
		CASE
			WHEN NULLIF(RTRIM(ISNULL(i.towarehouse, '')), '') IS NOT NULL THEN RTRIM(i.towarehouse)
			ELSE ISNULL(RTRIM(i.fromwarehouse), '')
		END
	FROM WarehouseStoreinwards i WITH (NOLOCK)
	INNER JOIN #WipSf w ON w.CompanyName = i.companyname AND w.ItemCode = i.Itemcode
	INNER JOIN #JobInWh j ON j.TransId = i.transid
	WHERE i.sysdate >= @ParaDATEFROM
	  AND ABS(ISNULL(i.qty, 0)) > 0
	  AND NOT EXISTS (
			SELECT 1 FROM MISOutsideRollEntry o WITH (NOLOCK)
			WHERE o.Companyname = i.companyname AND o.FGItemCode = i.Itemcode
			  AND CAST(o.Sysdate AS date) = CAST(i.sysdate AS date)
	  )
	  AND NOT EXISTS (
			SELECT 1 FROM MISNeedleOutsideRollEntry o WITH (NOLOCK)
			WHERE o.Companyname = i.companyname AND o.FGITEMCODE = i.Itemcode
			  AND CAST(o.sysdate AS date) = CAST(i.sysdate AS date)
	  );

	INSERT INTO #Mv (CompanyName, ItemCode, MoveDate, MoveType, Qty, Dir, Godown)
	SELECT c.companyname, c.FgItemcode, CAST(c.sysdate AS date), 'Total Consumption Own+JW',
		CAST(ABS(ISNULL(c.Netwt, 0)) AS decimal(18,3)), -1,
		ISNULL(RTRIM(c.warehouse), '')
	FROM CuttingEntry c WITH (NOLOCK)
	INNER JOIN #Co co ON co.CompanyName = c.companyname
	WHERE c.sysdate >= @ParaDATEFROM
	  AND ABS(ISNULL(c.Netwt, 0)) > 0
	  AND ISNULL(c.FgItemcode, '') <> '';

	INSERT INTO #Mv (CompanyName, ItemCode, MoveDate, MoveType, Qty, Dir, Godown)
	SELECT c.companyname, c.FgCutitemcode, CAST(c.sysdate AS date), 'Total Production Own+JW',
		CAST(ABS(ISNULL(c.FinNetwt, 0)) AS decimal(18,3)), 1,
		ISNULL(RTRIM(c.warehouse), '')
	FROM CuttingEntry c WITH (NOLOCK)
	INNER JOIN #Co co ON co.CompanyName = c.companyname
	WHERE c.sysdate >= @ParaDATEFROM
	  AND ABS(ISNULL(c.FinNetwt, 0)) > 0
	  AND ISNULL(c.FgCutitemcode, '') <> '';

	-- One scan of the transfer view, then classify into #Mv.
	CREATE TABLE #RollXfer (
		CompanyName varchar(150) COLLATE DATABASE_DEFAULT,
		ItemCode varchar(50) COLLATE DATABASE_DEFAULT,
		MoveDate date,
		Qty decimal(18,3),
		FromGodown varchar(150) COLLATE DATABASE_DEFAULT,
		ToGodown varchar(150) COLLATE DATABASE_DEFAULT,
		FromNorm varchar(80) COLLATE DATABASE_DEFAULT,
		IsOutsidePurchase bit NOT NULL
	);

	INSERT INTO #RollXfer (CompanyName, ItemCode, MoveDate, Qty, FromGodown, ToGodown, FromNorm, IsOutsidePurchase)
	SELECT v.Companyname, io.FGITEMCODE, CAST(v.TransferDate AS date),
		CAST(ABS(ISNULL(v.NetWt, 0)) AS decimal(18,3)),
		ISNULL(v.vFromGodown, ''), ISNULL(v.vToGodown, ''),
		UPPER(REPLACE(ISNULL(v.vFromGodown, ''), ' ', '')),
		CASE WHEN o.RollNo IS NULL THEN 0 ELSE 1 END
	FROM Vw_prod_LoomTransaferDatewise v WITH (NOLOCK)
	INNER JOIN #Co c ON c.CompanyName = v.Companyname
	INNER JOIN Prod_RMD_InOut io WITH (NOLOCK) ON io.iSrNo = v.ISRNO
	INNER JOIN #WipSf w ON w.CompanyName = v.Companyname AND w.ItemCode = io.FGITEMCODE
	LEFT JOIN (
		SELECT Companyname, RollNo, CAST(Sysdate AS date) AS MoveDate
		FROM MISOutsideRollEntry WITH (NOLOCK)
		WHERE Sysdate >= @ParaDATEFROM
		GROUP BY Companyname, RollNo, CAST(Sysdate AS date)
	) o ON o.Companyname = v.Companyname AND o.RollNo = v.RollNo AND o.MoveDate = CAST(v.TransferDate AS date)
	WHERE v.TransferDate >= @ParaDATEFROM
	  AND ABS(ISNULL(v.NetWt, 0)) > 0;

	-- Invoiced is the domestic invoice, not a godown. Those hops are sales below.
	INSERT INTO #Mv (CompanyName, ItemCode, MoveDate, MoveType, Qty, Dir, Godown)
	SELECT CompanyName, ItemCode, MoveDate, 'Br Transfer Sent', Qty, -1,
		CASE
			WHEN NULLIF(RTRIM(FromGodown), '') IS NOT NULL AND NULLIF(RTRIM(ToGodown), '') IS NOT NULL
				THEN RTRIM(FromGodown) + ' to ' + RTRIM(ToGodown)
			WHEN NULLIF(RTRIM(FromGodown), '') IS NOT NULL THEN RTRIM(FromGodown)
			ELSE ISNULL(RTRIM(ToGodown), '')
		END
	FROM #RollXfer
	WHERE NULLIF(RTRIM(FromGodown), '') IS NOT NULL
	  AND UPPER(RTRIM(FromGodown)) NOT IN ('STORE', 'STORE DEPARTMENT', 'INVOICED')
	  AND UPPER(RTRIM(ToGodown)) NOT IN ('INVOICED', 'WASTAGE GODOWN', 'FIBC BAG GODOWN', 'SMALL BAG GODOWN')
	  AND NOT (FromNorm = 'LOOMGODOWN' AND ToGodown = 'Roll Material Godown')
	  AND NOT (FromNorm IN ('NEEDLELOOMGODOWN', 'NEEDLELOOM') AND ToGodown = 'Roll Material Godown')
	  AND IsOutsidePurchase = 0;

	INSERT INTO #Mv (CompanyName, ItemCode, MoveDate, MoveType, Qty, Dir, Godown)
	SELECT CompanyName, ItemCode, MoveDate, 'Warehouse Inwards', Qty, 1,
		CASE
			WHEN NULLIF(RTRIM(FromGodown), '') IS NOT NULL AND NULLIF(RTRIM(ToGodown), '') IS NOT NULL
				THEN RTRIM(FromGodown) + ' to ' + RTRIM(ToGodown)
			WHEN NULLIF(RTRIM(ToGodown), '') IS NOT NULL THEN RTRIM(ToGodown)
			ELSE ISNULL(RTRIM(FromGodown), '')
		END
	FROM #RollXfer
	WHERE NULLIF(RTRIM(ToGodown), '') IS NOT NULL
	  AND UPPER(RTRIM(ISNULL(NULLIF(RTRIM(ToGodown), ''), FromGodown))) NOT IN ('STORE', 'STORE DEPARTMENT', 'INVOICED', 'WASTAGE GODOWN', 'FIBC BAG GODOWN', 'SMALL BAG GODOWN')
	  AND UPPER(RTRIM(FromGodown)) <> 'INVOICED'
	  AND UPPER(RTRIM(ToGodown)) NOT IN ('WASTAGE GODOWN', 'FIBC BAG GODOWN', 'SMALL BAG GODOWN')
	  AND NOT (ToGodown = 'Roll Material Godown' AND FromNorm IN ('LOOMGODOWN', 'NEEDLELOOMGODOWN') AND IsOutsidePurchase = 1)
	  AND NOT (ToGodown = 'Roll Material Godown' AND FromNorm = 'LOOMGODOWN')
	  AND NOT (ToGodown = 'Roll Material Godown' AND FromNorm IN ('NEEDLELOOMGODOWN', 'NEEDLELOOM'))
	  AND NOT (ToGodown = 'Roll Material Godown' AND NULLIF(RTRIM(FromGodown), '') IS NULL);

	-- Loom and needle production are the entry rows. A later godown hop is only a transfer.
	-- A purchased roll is a purchase, not a transfer out of the loom.
	INSERT INTO #Mv (CompanyName, ItemCode, MoveDate, MoveType, Qty, Dir, Godown)
	SELECT e.CompanyName, e.FGItemCode, CAST(e.Sysdate AS date), 'Total Production Own+JW',
		CAST(ABS(ISNULL(e.NetWt, 0)) AS decimal(18,3)), 1,
		'Loom Godown'
	FROM MISLOOMProductionEntryNew e WITH (NOLOCK)
	INNER JOIN #Co c ON c.CompanyName = e.CompanyName
	WHERE e.Sysdate >= @ParaDATEFROM
	  AND ISNULL(e.hodApprove, '') = 'Approved'
	  AND ABS(ISNULL(e.NetWt, 0)) > 0
	  AND ISNULL(e.FGItemCode, '') <> '';

	INSERT INTO #Mv (CompanyName, ItemCode, MoveDate, MoveType, Qty, Dir, Godown)
	SELECT e.CompanyName, e.WarpBobbin, CAST(e.Sysdate AS date), 'Total Consumption Own+JW',
		CAST(ABS(ISNULL(e.WarpQty, 0)) AS decimal(18,3)), -1,
		ISNULL(NULLIF(RTRIM(warpWh.Godown), ''), 'Loom Godown')
	FROM MISLOOMProductionEntryNew e WITH (NOLOCK)
	INNER JOIN #Co c ON c.CompanyName = e.CompanyName
	OUTER APPLY (
		SELECT TOP 1
			CASE
				WHEN NULLIF(RTRIM(ISNULL(o.fromwarehouse, '')), '') IS NOT NULL
				 AND NULLIF(RTRIM(ISNULL(o.towarehouse, '')), '') IS NOT NULL
					THEN RTRIM(o.fromwarehouse) + ' to ' + RTRIM(o.towarehouse)
				ELSE ISNULL(RTRIM(o.fromwarehouse), '')
			END AS Godown
		FROM WarehouseStoreoutwards o WITH (NOLOCK)
		WHERE o.companyname = e.CompanyName AND o.itemcode = e.WarpBobbin
		  AND CAST(o.sysdate AS date) = CAST(e.Sysdate AS date)
		  AND ABS(ISNULL(o.qty, 0)) > 0
		ORDER BY o.transid
	) warpWh
	WHERE e.Sysdate >= @ParaDATEFROM
	  AND ISNULL(e.hodApprove, '') = 'Approved'
	  AND ABS(ISNULL(e.WarpQty, 0)) > 0
	  AND ISNULL(e.WarpBobbin, '') <> ''
	UNION ALL
	SELECT e.CompanyName, e.weftBobbin, CAST(e.Sysdate AS date), 'Total Consumption Own+JW',
		CAST(ABS(ISNULL(e.WeftQty, 0)) AS decimal(18,3)), -1,
		ISNULL(NULLIF(RTRIM(weftWh.Godown), ''), 'Loom Godown')
	FROM MISLOOMProductionEntryNew e WITH (NOLOCK)
	INNER JOIN #Co c ON c.CompanyName = e.CompanyName
	OUTER APPLY (
		SELECT TOP 1
			CASE
				WHEN NULLIF(RTRIM(ISNULL(o.fromwarehouse, '')), '') IS NOT NULL
				 AND NULLIF(RTRIM(ISNULL(o.towarehouse, '')), '') IS NOT NULL
					THEN RTRIM(o.fromwarehouse) + ' to ' + RTRIM(o.towarehouse)
				ELSE ISNULL(RTRIM(o.fromwarehouse), '')
			END AS Godown
		FROM WarehouseStoreoutwards o WITH (NOLOCK)
		WHERE o.companyname = e.CompanyName AND o.itemcode = e.weftBobbin
		  AND CAST(o.sysdate AS date) = CAST(e.Sysdate AS date)
		  AND ABS(ISNULL(o.qty, 0)) > 0
		ORDER BY o.transid
	) weftWh
	WHERE e.Sysdate >= @ParaDATEFROM
	  AND ISNULL(e.hodApprove, '') = 'Approved'
	  AND ABS(ISNULL(e.WeftQty, 0)) > 0
	  AND ISNULL(e.weftBobbin, '') <> '';

	INSERT INTO #Mv (CompanyName, ItemCode, MoveDate, MoveType, Qty, Dir, Godown)
	SELECT n.CompanyName, n.FGITEMCODE, CAST(n.Sysdate AS date), 'Total Production Own+JW',
		CAST(ABS(ISNULL(n.NetWt, 0)) AS decimal(18,3)), 1,
		'NeedleLoom Godown'
	FROM misneedleloomproductionentry n WITH (NOLOCK)
	INNER JOIN #Co c ON c.CompanyName = n.CompanyName
	WHERE n.Sysdate >= @ParaDATEFROM
	  AND ISNULL(n.HODApprove, '') = 'Approved'
	  AND ABS(ISNULL(n.NetWt, 0)) > 0
	  AND ISNULL(n.FGITEMCODE, '') <> '';

	-- A roll sent to the bag godown is still the same material, listed as FIBC WIP or Small Bags WIP.
	INSERT INTO #Mv (CompanyName, ItemCode, MoveDate, MoveType, Qty, Dir, Godown)
	SELECT CompanyName, ItemCode, MoveDate, 'Warehouse Transfer Out', Qty, -1,
		CASE
			WHEN NULLIF(RTRIM(FromGodown), '') IS NOT NULL AND NULLIF(RTRIM(ToGodown), '') IS NOT NULL
				THEN RTRIM(FromGodown) + ' to ' + RTRIM(ToGodown)
			WHEN NULLIF(RTRIM(FromGodown), '') IS NOT NULL THEN RTRIM(FromGodown)
			ELSE ISNULL(RTRIM(ToGodown), '')
		END
	FROM #RollXfer
	WHERE ToGodown IN ('FIBC Bag Godown', 'Small Bag Godown');

	INSERT INTO #Mv (CompanyName, ItemCode, MoveDate, MoveType, Qty, Dir, Godown)
	SELECT CompanyName, ItemCode, MoveDate, 'Total Consumption Own+JW', Qty, -1,
		CASE
			WHEN NULLIF(RTRIM(FromGodown), '') IS NOT NULL AND NULLIF(RTRIM(ToGodown), '') IS NOT NULL
				THEN RTRIM(FromGodown) + ' to ' + RTRIM(ToGodown)
			WHEN NULLIF(RTRIM(FromGodown), '') IS NOT NULL THEN RTRIM(FromGodown)
			ELSE ISNULL(RTRIM(ToGodown), '')
		END
	FROM #RollXfer
	WHERE ToGodown = 'Wastage Godown';

	INSERT INTO #Mv (CompanyName, ItemCode, MoveDate, MoveType, Qty, Dir, Godown)
	SELECT l.Companyname, l.FGItemCode, CAST(l.Sysdate AS date), 'Total Consumption Own+JW',
		CAST(ABS(ISNULL(l.UNetWt, 0)) AS decimal(18,3)), -1,
		'Lamination Godown'
	FROM MISLaminationEntry l WITH (NOLOCK)
	INNER JOIN #WipSf w ON w.CompanyName = l.Companyname AND w.ItemCode = l.FGItemCode
	WHERE l.Sysdate >= @ParaDATEFROM
	  AND l.HodApprove = 'Approved'
	  AND ABS(ISNULL(l.UNetWt, 0)) > 0;

	INSERT INTO #Mv (CompanyName, ItemCode, MoveDate, MoveType, Qty, Dir, Godown)
	SELECT l.Companyname, l.FGLAMCode, CAST(l.Sysdate AS date), 'Total Production Own+JW',
		CAST(ABS(ISNULL(l.NetWt, 0)) AS decimal(18,3)), 1,
		'Lamination Godown'
	FROM MISLaminationEntry l WITH (NOLOCK)
	INNER JOIN #WipSf w ON w.CompanyName = l.Companyname AND w.ItemCode = l.FGLAMCode
	WHERE l.Sysdate >= @ParaDATEFROM
	  AND l.HodApprove = 'Approved'
	  AND ABS(ISNULL(l.NetWt, 0)) > 0;

	INSERT INTO #Mv (CompanyName, ItemCode, MoveDate, MoveType, Qty, Dir, Godown)
	SELECT o.Companyname, o.FGItemCode, CAST(o.Sysdate AS date), 'Purchase',
		CAST(ABS(ISNULL(o.NetWt, 0)) AS decimal(18,3)), 1,
		ISNULL(NULLIF(RTRIM(wh.Godown), ''), '')
	FROM MISOutsideRollEntry o WITH (NOLOCK)
	INNER JOIN #WipSf w ON w.CompanyName = o.Companyname AND w.ItemCode = o.FGItemCode
	OUTER APPLY (
		SELECT TOP 1
			CASE
				WHEN NULLIF(RTRIM(ISNULL(i.towarehouse, '')), '') IS NOT NULL THEN RTRIM(i.towarehouse)
				ELSE ISNULL(RTRIM(i.fromwarehouse), '')
			END AS Godown
		FROM WarehouseStoreinwards i WITH (NOLOCK)
		WHERE i.companyname = o.Companyname AND i.Itemcode = o.FGItemCode
		  AND CAST(i.sysdate AS date) = CAST(o.Sysdate AS date)
		  AND ABS(ISNULL(i.qty, 0)) > 0
		ORDER BY i.transid
	) wh
	WHERE o.Sysdate >= @ParaDATEFROM
	  AND ABS(ISNULL(o.NetWt, 0)) > 0
	UNION ALL
	SELECT o.Companyname, o.FGITEMCODE, CAST(o.sysdate AS date), 'Purchase',
		CAST(ABS(ISNULL(o.NetWt, 0)) AS decimal(18,3)), 1,
		ISNULL(NULLIF(RTRIM(wh.Godown), ''), '')
	FROM MISNeedleOutsideRollEntry o WITH (NOLOCK)
	INNER JOIN #WipSf w ON w.CompanyName = o.Companyname AND w.ItemCode = o.FGITEMCODE
	OUTER APPLY (
		SELECT TOP 1
			CASE
				WHEN NULLIF(RTRIM(ISNULL(i.towarehouse, '')), '') IS NOT NULL THEN RTRIM(i.towarehouse)
				ELSE ISNULL(RTRIM(i.fromwarehouse), '')
			END AS Godown
		FROM WarehouseStoreinwards i WITH (NOLOCK)
		WHERE i.companyname = o.Companyname AND i.Itemcode = o.FGITEMCODE
		  AND CAST(i.sysdate AS date) = CAST(o.sysdate AS date)
		  AND ABS(ISNULL(i.qty, 0)) > 0
		ORDER BY i.transid
	) wh
	WHERE o.sysdate >= @ParaDATEFROM
	  AND ABS(ISNULL(o.NetWt, 0)) > 0;

	-- Mapped roll kilograms leave stock on the domestic invoice date. The printed
	-- GST number is DomesticInvoice.InvType. A packing-list document is used only
	-- when that invoice row is absent, so the same kilograms are not sold twice.
	INSERT INTO #Mv (CompanyName, ItemCode, MoveDate, MoveType, Qty, Dir, Godown)
	SELECT r.Companyname, r.FGItemCode, CAST(x.SaleDate AS date), 'Sales',
		CAST(ABS(ISNULL(r.NetWt, 0)) AS decimal(18,3)), -1,
		ISNULL(NULLIF(RTRIM(saleWh.Godown), ''), '')
	FROM MISRollforDespatch r WITH (NOLOCK)
	INNER JOIN Despatch.dbo.MappPackingList m WITH (NOLOCK)
		ON m.CompanyName = r.Companyname COLLATE DATABASE_DEFAULT
	   AND m.PackingListNo = r.PACKINGLISTNO COLLATE DATABASE_DEFAULT
	CROSS APPLY (
		SELECT TOP 1 s.SaleDate
		FROM (
			SELECT d.InvDate AS SaleDate, 1 AS Pri
			FROM Despatch.dbo.DomesticInvoice d WITH (NOLOCK)
			WHERE d.CompanyName = m.CompanyName COLLATE DATABASE_DEFAULT
			  AND d.Suffix = m.Yr COLLATE DATABASE_DEFAULT
			  AND d.InvType = m.InvNo COLLATE DATABASE_DEFAULT
			UNION ALL
			SELECT p.Invoice_dt, 2
			FROM Despatch.dbo.Packinglist p WITH (NOLOCK)
			WHERE p.CompanyName = m.CompanyName COLLATE DATABASE_DEFAULT
			  AND p.Invoice_no = m.InvNo COLLATE DATABASE_DEFAULT
		) s
		WHERE s.SaleDate IS NOT NULL
		ORDER BY s.Pri
	) x
	INNER JOIN #WipSf w ON w.CompanyName = r.Companyname AND w.ItemCode = r.FGItemCode
	OUTER APPLY (
		SELECT TOP 1 RTRIM(v.vFromGodown) AS Godown
		FROM Vw_prod_LoomTransaferDatewise v WITH (NOLOCK)
		WHERE v.Companyname = r.Companyname
		  AND v.RollNo = r.RollNO
		  AND UPPER(RTRIM(ISNULL(v.vToGodown, ''))) = 'INVOICED'
		  AND NULLIF(RTRIM(ISNULL(v.vFromGodown, '')), '') IS NOT NULL
		ORDER BY v.TransferDate DESC
	) saleWh
	WHERE x.SaleDate >= @ParaDATEFROM
	  AND ABS(ISNULL(r.NetWt, 0)) > 0;

	CREATE TABLE #Bal (
		CompanyName varchar(150) COLLATE DATABASE_DEFAULT,
		ItemCode varchar(50) COLLATE DATABASE_DEFAULT,
		ItemName varchar(500) COLLATE DATABASE_DEFAULT,
		MainGroup varchar(50) COLLATE DATABASE_DEFAULT,
		SubGroupName varchar(50) COLLATE DATABASE_DEFAULT,
		Sort int,
		OpenKg decimal(18,3),
		CloseKg decimal(18,3),
		PRIMARY KEY (CompanyName, ItemCode)
	);

	INSERT INTO #Bal (CompanyName, ItemCode, ItemName, MainGroup, SubGroupName, Sort, OpenKg, CloseKg)
	SELECT x.CompanyName, x.ItemCode,
		ISNULL(i.ItemName, ISNULL(w.ItemName, x.ItemCode)),
		ISNULL(i.Deptt, w.Deptt),
		CASE WHEN ISNULL(NULLIF(RTRIM(ISNULL(i.SubGroupName, '')), ''), '') = ''
			THEN ISNULL(NULLIF(RTRIM(ISNULL(w.SubGroupName, '')), ''), ISNULL(i.GroupName, ''))
			ELSE i.SubGroupName END,
		CASE ISNULL(i.Deptt, w.Deptt) WHEN 'RM' THEN 1 WHEN 'SF' THEN 2 WHEN 'FG' THEN 3 ELSE 4 END,
		x.NowKg - x.AllSigned,
		x.NowKg - x.AfterTo
	FROM (
		SELECT CompanyName, ItemCode,
			SUM(NowKg) AS NowKg,
			SUM(AllSigned) AS AllSigned,
			SUM(AfterTo) AS AfterTo
		FROM (
			SELECT CompanyName, ItemCode, NowKg,
				CAST(0 AS decimal(18,3)) AS AllSigned,
				CAST(0 AS decimal(18,3)) AS AfterTo
			FROM #Now
			UNION ALL
			SELECT CompanyName, ItemCode, CAST(0 AS decimal(18,3)),
				SUM(Qty * Dir),
				SUM(CASE WHEN MoveDate > @ParaDATEto THEN Qty * Dir ELSE 0 END)
			FROM #Mv
			GROUP BY CompanyName, ItemCode
		) u
		GROUP BY CompanyName, ItemCode
	) x
	LEFT JOIN Item i WITH (NOLOCK) ON i.CompanyName = x.CompanyName AND i.ItemCode = x.ItemCode
	OUTER APPLY (
		SELECT TOP 1 wh.ItemName, wh.Deptt, wh.SubGroupName, wh.GroupName
		FROM WareHouse wh WITH (NOLOCK)
		WHERE wh.CompanyName = x.CompanyName AND wh.ItemCode = x.ItemCode
		  AND UPPER(RTRIM(wh.WareHouseName)) NOT IN ('STORE', 'STORE DEPARTMENT')
	) w
	WHERE ISNULL(i.Deptt, w.Deptt) IN ('RM', 'SF', 'FG', 'RM Consumables');

	CREATE TABLE #Agg (
		CompanyName varchar(150) COLLATE DATABASE_DEFAULT,
		ItemCode varchar(50) COLLATE DATABASE_DEFAULT,
		Purchase decimal(18,3),
		WhIn decimal(18,3),
		Sales decimal(18,3),
		BrSent decimal(18,3),
		Prod decimal(18,3),
		Cons decimal(18,3),
		Adj decimal(18,3),
		XferIn decimal(18,3) NOT NULL DEFAULT 0,
		XferOut decimal(18,3) NOT NULL DEFAULT 0,
		BranchIn decimal(18,3) NOT NULL DEFAULT 0,
		RecdOwn decimal(18,3) NOT NULL DEFAULT 0,
		RecdOth decimal(18,3) NOT NULL DEFAULT 0,
		SentOwn decimal(18,3) NOT NULL DEFAULT 0,
		RetOth decimal(18,3) NOT NULL DEFAULT 0,
		ProdAt decimal(18,3) NOT NULL DEFAULT 0,
		ConsAt decimal(18,3) NOT NULL DEFAULT 0,
		Pord decimal(18,3) NOT NULL DEFAULT 0,
		ConsOf decimal(18,3) NOT NULL DEFAULT 0,
		OpOth decimal(18,3) NOT NULL DEFAULT 0,
		OpOwn decimal(18,3) NOT NULL DEFAULT 0,
		PRIMARY KEY (CompanyName, ItemCode)
	);
	INSERT INTO #Agg (CompanyName, ItemCode, Purchase, WhIn, Sales, BrSent, Prod, Cons, Adj, XferIn, XferOut)
	SELECT CompanyName, ItemCode,
		SUM(CASE WHEN MoveType = 'Purchase' THEN Qty ELSE 0 END),
		SUM(CASE WHEN MoveType = 'Warehouse Inwards' THEN Qty ELSE 0 END),
		SUM(CASE WHEN MoveType = 'Sales' THEN Qty ELSE 0 END),
		SUM(CASE WHEN MoveType = 'Br Transfer Sent' THEN Qty ELSE 0 END),
		SUM(CASE WHEN MoveType = 'Total Production Own+JW' THEN Qty ELSE 0 END),
		SUM(CASE WHEN MoveType = 'Total Consumption Own+JW' THEN Qty ELSE 0 END),
		SUM(CASE WHEN MoveType = 'Stock Adjustment Entry' THEN Qty ELSE 0 END),
		SUM(CASE WHEN MoveType = 'Warehouse Transfer In' THEN Qty ELSE 0 END),
		SUM(CASE WHEN MoveType = 'Warehouse Transfer Out' THEN Qty ELSE 0 END)
	FROM #Mv
	WHERE MoveDate >= @ParaDATEFROM AND MoveDate <= @ParaDATEto
	GROUP BY CompanyName, ItemCode;

	-- Job work and branch transfers for the range. These columns are not added into the godown opening or closing.
	CREATE TABLE #Doc (
		CompanyName varchar(150) COLLATE DATABASE_DEFAULT,
		ItemCode varchar(50) COLLATE DATABASE_DEFAULT,
		MoveDate date,
		Kind varchar(20) COLLATE DATABASE_DEFAULT,
		Qty decimal(18,3),
		Godown varchar(220) COLLATE DATABASE_DEFAULT NOT NULL DEFAULT ''
	);

	INSERT INTO #Doc (CompanyName, ItemCode, MoveDate, Kind, Qty, Godown)
	SELECT CompanyName, ItemCode, CAST(sysdate AS date), Kind, CAST(SUM(Qty) AS decimal(18,3)), Godown
	FROM (
		SELECT Vw_StoreInwards.CompanyName, Vw_StoreInwards.ItemCode, Vw_StoreInwards.sysdate,
			CASE WHEN Vw_StoreInwards.FirmGSTIn = Vw_StoreInwards.VendorGST THEN 'BranchIn'
				WHEN Vw_StoreInwards.Categoryseries = 'JBIN-SE' THEN 'RecdOwn'
				WHEN Vw_StoreInwards.Categoryseries = 'JBIN-OT' THEN 'RecdOth'
				ELSE '' END AS Kind,
			CASE WHEN Vw_StoreInwards.unit <> 'KGS' THEN ISNULL(Vw_StoreInwards.netwt, 0) ELSE ISNULL(Vw_StoreInwards.acceptedqty, 0) END AS Qty,
			ISNULL(RTRIM(p.GodownName), '') AS Godown
		FROM Vw_StoreInwards WITH (NOLOCK)
		INNER JOIN #Co c ON c.CompanyName = Vw_StoreInwards.CompanyName
		LEFT JOIN storeinwardspayment p WITH (NOLOCK)
			ON p.CompanyName = Vw_StoreInwards.CompanyName AND p.SrNo = Vw_StoreInwards.SrNo
		WHERE Vw_StoreInwards.Cancel <> 'Cancelled'
		  AND Vw_StoreInwards.itemDeptt IN ('RM', 'SF', 'FG', 'RM Consumables')
		  AND Vw_StoreInwards.sysdate >= @ParaDATEFROM AND Vw_StoreInwards.sysdate < DATEADD(day, 1, @ParaDATEto)
		  AND (Vw_StoreInwards.FirmGSTIn = Vw_StoreInwards.VendorGST OR Vw_StoreInwards.Categoryseries IN ('JBIN-SE', 'JBIN-OT'))
	) s
	WHERE Kind <> ''
	GROUP BY CompanyName, ItemCode, CAST(sysdate AS date), Kind, Godown;

	INSERT INTO #Doc (CompanyName, ItemCode, MoveDate, Kind, Qty, Godown)
	SELECT PurchaseVoucherItem.CompanyName, PurchaseVoucherItem.ItemCode, CAST(PurchaseVoucher.SysDate AS date),
		CASE WHEN F.NewGSTNo = L.NewGSTNo THEN 'BranchIn'
			WHEN PurchaseVoucher.VoucherType = 'Job Invoice' THEN 'RecdOwn'
			ELSE '' END,
		CAST(SUM(CASE WHEN PurchaseVoucherItem.Per <> 'KGS' THEN ISNULL(PurchaseVoucherItem.netwt, 0) ELSE ISNULL(PurchaseVoucherItem.ActualQty, 0) END) AS decimal(18,3)),
		ISNULL(RTRIM(pay.GodownName), '')
	FROM PurchaseVoucherItem WITH (NOLOCK)
	INNER JOIN Item WITH (NOLOCK) ON Item.CompanyName = PurchaseVoucherItem.CompanyName AND Item.ItemCode = PurchaseVoucherItem.ItemCode
	INNER JOIN PurchaseVoucher WITH (NOLOCK) ON PurchaseVoucher.StoreInwardNo = PurchaseVoucherItem.StoreInwardNo AND PurchaseVoucher.CompanyName = PurchaseVoucherItem.CompanyName
	INNER JOIN LedgerMaster L WITH (NOLOCK) ON L.CompanyName = PurchaseVoucherItem.CompanyName AND L.LedgerName = PurchaseVoucher.SupplierName
	INNER JOIN FactoryInfo F WITH (NOLOCK) ON F.Name = PurchaseVoucher.CompanyName AND F.SrNo = PurchaseVoucher.companyId
	INNER JOIN #Co c ON c.CompanyName = PurchaseVoucher.CompanyName
	LEFT JOIN storeinwardspayment pay WITH (NOLOCK)
		ON pay.CompanyName = PurchaseVoucher.CompanyName AND pay.SrNo = PurchaseVoucher.StoreInwardNo
	WHERE PurchaseVoucher.SysDate >= @ParaDATEFROM AND PurchaseVoucher.SysDate < DATEADD(day, 1, @ParaDATEto)
	  AND Item.Deptt IN ('RM', 'SF', 'FG', 'RM Consumables')
	  AND (F.NewGSTNo = L.NewGSTNo OR PurchaseVoucher.VoucherType = 'Job Invoice')
	  AND NOT EXISTS (
		SELECT 1 FROM Vw_StoreInwards v WITH (NOLOCK)
		WHERE v.Cancel <> 'Cancelled' AND v.SrNo = PurchaseVoucher.StoreInwardNo)
	GROUP BY PurchaseVoucherItem.CompanyName, PurchaseVoucherItem.ItemCode, CAST(PurchaseVoucher.SysDate AS date),
		CASE WHEN F.NewGSTNo = L.NewGSTNo THEN 'BranchIn'
			WHEN PurchaseVoucher.VoucherType = 'Job Invoice' THEN 'RecdOwn'
			ELSE '' END,
		ISNULL(RTRIM(pay.GodownName), '');

	INSERT INTO #Doc (CompanyName, ItemCode, MoveDate, Kind, Qty, Godown)
	SELECT I.CompanyName, I.ItemCode, CAST(S.InvDate AS date), 'BranchOut', CAST(SUM(I.Netwt) AS decimal(18,3)),
		ISNULL(RTRIM(brWh.Godown), '')
	FROM SalesVoucher S WITH (NOLOCK)
	INNER JOIN SalesVoucherItem I WITH (NOLOCK) ON S.companyId = I.companyId AND S.CompanyName = I.CompanyName AND S.InvNo = I.InvNo AND S.InvDate = I.InvDate AND S.InvYear = I.InvYear
	INNER JOIN LedgerMaster L WITH (NOLOCK) ON L.CompanyName = S.CompanyName AND L.LedgerName = S.BuyerName
	INNER JOIN Item C WITH (NOLOCK) ON C.CompanyName = I.CompanyName AND C.ItemCode = I.ItemCode
	INNER JOIN FactoryInfo F WITH (NOLOCK) ON F.Name = S.CompanyName AND F.SrNo = S.companyId
	INNER JOIN #Co t ON t.CompanyName = S.CompanyName
	OUTER APPLY (
		SELECT TOP 1
			CASE
				WHEN NULLIF(RTRIM(ISNULL(o.fromwarehouse, '')), '') IS NOT NULL
				 AND NULLIF(RTRIM(ISNULL(o.towarehouse, '')), '') IS NOT NULL
					THEN RTRIM(o.fromwarehouse) + ' to ' + RTRIM(o.towarehouse)
				ELSE ISNULL(RTRIM(o.fromwarehouse), '')
			END AS Godown
		FROM WarehouseStoreoutwards o WITH (NOLOCK)
		WHERE o.companyname = I.CompanyName AND o.itemcode = I.ItemCode
		  AND CAST(o.sysdate AS date) = CAST(S.InvDate AS date)
		  AND ABS(ISNULL(o.qty, 0)) > 0
		ORDER BY o.transid
	) brWh
	WHERE S.InvDate >= @ParaDATEFROM AND S.InvDate < DATEADD(day, 1, @ParaDATEto)
	  AND C.Deptt IN ('RM', 'SF', 'FG', 'RM Consumables')
	  AND S.VoucherType <> 'Job Invoice'
	  AND F.NewGSTNo = L.NewGSTNo
	GROUP BY I.CompanyName, I.ItemCode, CAST(S.InvDate AS date), ISNULL(RTRIM(brWh.Godown), '');

	INSERT INTO #Doc (CompanyName, ItemCode, MoveDate, Kind, Qty, Godown)
	SELECT w.companyname, w.ItemCode, CAST(w.sysdate AS date),
		CASE WHEN w.NewGSTNo = w.factoryGSTNo THEN 'BranchOut' ELSE 'SentOwn' END,
		CAST(SUM(w.ItemQty) AS decimal(18,3)),
		ISNULL(RTRIM(sentWh.Godown), '')
	FROM Despatch.dbo.vw_challan5a w WITH (NOLOCK)
	INNER JOIN #Co t ON t.CompanyName = w.companyname
	OUTER APPLY (
		SELECT TOP 1
			CASE
				WHEN NULLIF(RTRIM(ISNULL(o.fromwarehouse, '')), '') IS NOT NULL
				 AND NULLIF(RTRIM(ISNULL(o.towarehouse, '')), '') IS NOT NULL
					THEN RTRIM(o.fromwarehouse) + ' to ' + RTRIM(o.towarehouse)
				ELSE ISNULL(RTRIM(o.fromwarehouse), '')
			END AS Godown
		FROM WarehouseStoreoutwards o WITH (NOLOCK)
		WHERE o.companyname = w.companyname AND o.itemcode = w.ItemCode
		  AND CAST(o.sysdate AS date) = CAST(w.sysdate AS date)
		  AND ABS(ISNULL(o.qty, 0)) > 0
		  AND (
				UPPER(RTRIM(ISNULL(o.towarehouse, ''))) = 'JOB WORKER'
				OR w.NewGSTNo = w.factoryGSTNo
		  )
		ORDER BY o.transid
	) sentWh
	WHERE CAST(w.sysdate AS date) >= @ParaDATEFROM AND CAST(w.sysdate AS date) <= @ParaDATEto
	  AND w.Deptt IN ('RM', 'SF', 'FG', 'RM Consumables')
	  AND (w.iscancel IS NULL OR w.iscancel = '')
	GROUP BY w.companyname, w.ItemCode, CAST(w.sysdate AS date),
		CASE WHEN w.NewGSTNo = w.factoryGSTNo THEN 'BranchOut' ELSE 'SentOwn' END,
		ISNULL(RTRIM(sentWh.Godown), '');

	INSERT INTO #Doc (CompanyName, ItemCode, MoveDate, Kind, Qty, Godown)
	SELECT f.ProcessorName, f.ItemCode, CAST(f.Date AS date), 'RetOth', CAST(SUM(f.Qty) AS decimal(18,3)),
		ISNULL(RTRIM(retWh.Godown), '')
	FROM Despatch.dbo.vw_SubChallanListMulti f WITH (NOLOCK)
	INNER JOIN #Co t ON t.CompanyName = f.ProcessorName
	INNER JOIN Despatch.dbo.vw_subsidiaryChallanItem VS WITH (NOLOCK)
		ON VS.MainChallanNo = f.MainChallanNo AND VS.MainChallanDate = f.MainChallanDate AND VS.SubsidiaryBuyer = f.SubsidiaryBuyer
	OUTER APPLY (
		SELECT TOP 1
			CASE
				WHEN NULLIF(RTRIM(ISNULL(i.towarehouse, '')), '') IS NOT NULL THEN 'Job Worker to ' + RTRIM(i.towarehouse)
				ELSE ISNULL(RTRIM(i.fromwarehouse), '')
			END AS Godown
		FROM WarehouseStoreinwards i WITH (NOLOCK)
		WHERE i.companyname = f.ProcessorName AND i.Itemcode = f.ItemCode
		  AND CAST(i.sysdate AS date) = CAST(f.Date AS date)
		  AND UPPER(RTRIM(ISNULL(i.fromwarehouse, ''))) = 'JOB WORKER'
		  AND ABS(ISNULL(i.qty, 0)) > 0
		ORDER BY i.transid
	) retWh
	WHERE CAST(f.Date AS date) >= @ParaDATEFROM AND CAST(f.Date AS date) <= @ParaDATEto
	  AND f.Deptt IN ('RM', 'SF', 'FG', 'RM Consumables')
	  AND (ISNULL(f.iscancel, 'no') = 'no' OR ISNULL(f.iscancel, '') = '')
	GROUP BY f.ProcessorName, f.ItemCode, CAST(f.Date AS date), ISNULL(RTRIM(retWh.Godown), '');

	INSERT INTO #Doc (CompanyName, ItemCode, MoveDate, Kind, Qty, Godown)
	SELECT a.companyname, a.ItemCode, CAST(a.sysdate AS date), 'ProdAt', CAST(SUM(a.AcceptedQty) AS decimal(18,3)),
		ISNULL(NULLIF(RTRIM(prodWh.Godown), ''), ISNULL(RTRIM(p.GodownName), ''))
	FROM Challan5AInward a WITH (NOLOCK)
	INNER JOIN Item i WITH (NOLOCK) ON i.ItemCode = a.Itemcode AND i.CompanyName = a.companyname
	INNER JOIN #Co t ON t.CompanyName = a.companyname
	LEFT JOIN storeinwardspayment p WITH (NOLOCK)
		ON p.CompanyName = a.companyname AND p.SrNo = a.InwardNo
	OUTER APPLY (
		SELECT TOP 1 RTRIM(w.towarehouse) AS Godown
		FROM WarehouseStoreinwards w WITH (NOLOCK)
		WHERE w.companyname = a.companyname AND w.Itemcode = a.Itemcode
		  AND CAST(w.sysdate AS date) = CAST(a.sysdate AS date)
		  AND ABS(ISNULL(w.qty, 0)) > 0
		  AND NULLIF(RTRIM(ISNULL(w.towarehouse, '')), '') IS NOT NULL
		  AND (
				NULLIF(RTRIM(ISNULL(w.fromwarehouse, '')), '') IS NULL
				OR UPPER(RTRIM(w.fromwarehouse)) = 'JOB WORKER'
		  )
		ORDER BY w.transid
	) prodWh
	WHERE CAST(a.sysdate AS date) >= @ParaDATEFROM AND CAST(a.sysdate AS date) <= @ParaDATEto
	  AND i.Deptt IN ('RM', 'SF', 'FG', 'RM Consumables')
	GROUP BY a.companyname, a.ItemCode, CAST(a.sysdate AS date),
		ISNULL(NULLIF(RTRIM(prodWh.Godown), ''), ISNULL(RTRIM(p.GodownName), ''));

	INSERT INTO #Doc (CompanyName, ItemCode, MoveDate, Kind, Qty, Godown)
	SELECT Challan5AInward.companyname, ChallanItem.Itemcode, CAST(Challan5AInward.sysdate AS date), 'ConsAt',
		CAST(SUM(Challan5AInward.AcceptedQty) AS decimal(18,3)),
		ISNULL(NULLIF(RTRIM(consWh.Godown), ''), 'Job Worker')
	FROM Challan5AInward WITH (NOLOCK)
	INNER JOIN Despatch.dbo.Vw_Challan5A ChallanItem WITH (NOLOCK)
		ON Challan5AInward.ChallanSubCode = ChallanItem.ChallanNo + '/' + CAST(ChallanItem.SubCode AS varchar(2))
	INNER JOIN Item WITH (NOLOCK) ON Item.ItemCode = ChallanItem.ItemCode AND Item.CompanyName = Challan5AInward.companyname
	INNER JOIN #Co t ON t.CompanyName = Challan5AInward.companyname
	OUTER APPLY (
		SELECT TOP 1
			CASE
				WHEN NULLIF(RTRIM(ISNULL(o.fromwarehouse, '')), '') IS NOT NULL
				 AND NULLIF(RTRIM(ISNULL(o.towarehouse, '')), '') IS NOT NULL
					THEN RTRIM(o.fromwarehouse) + ' to ' + RTRIM(o.towarehouse)
				ELSE ISNULL(RTRIM(o.fromwarehouse), '')
			END AS Godown
		FROM WarehouseStoreoutwards o WITH (NOLOCK)
		WHERE o.companyname = Challan5AInward.companyname AND o.itemcode = ChallanItem.Itemcode
		  AND UPPER(RTRIM(ISNULL(o.towarehouse, ''))) = 'JOB WORKER'
		  AND ABS(ISNULL(o.qty, 0)) > 0
		  AND CAST(o.sysdate AS date) <= CAST(Challan5AInward.sysdate AS date)
		ORDER BY o.sysdate DESC, o.transid DESC
	) consWh
	WHERE CAST(Challan5AInward.sysdate AS date) >= @ParaDATEFROM AND CAST(Challan5AInward.sysdate AS date) <= @ParaDATEto
	  AND Item.Deptt IN ('RM', 'SF', 'FG', 'RM Consumables')
	GROUP BY Challan5AInward.companyname, ChallanItem.Itemcode, CAST(Challan5AInward.sysdate AS date),
		ISNULL(NULLIF(RTRIM(consWh.Godown), ''), 'Job Worker');

	-- A finished return is a different item from the job-in. Production of JW offsets
	-- the return so Cl.Factory JW (Others) stays at the kilograms still theirs.
	-- The same item coming back is a return only, and it is not production.
	INSERT INTO #Doc (CompanyName, ItemCode, MoveDate, Kind, Qty, Godown)
	SELECT V.ProcessorName, V.ItemCode, CAST(V.Date AS date), 'Pord', CAST(SUM(V.Qty) AS decimal(18,3)),
		ISNULL(RTRIM(pordWh.Godown), '')
	FROM Despatch.dbo.vw_SubChallanListMulti V WITH (NOLOCK)
	INNER JOIN #Co t ON t.CompanyName = V.ProcessorName
	OUTER APPLY (
		SELECT TOP 1
			CASE
				WHEN NULLIF(RTRIM(ISNULL(i.towarehouse, '')), '') IS NOT NULL THEN 'Job Worker to ' + RTRIM(i.towarehouse)
				ELSE ISNULL(RTRIM(i.fromwarehouse), '')
			END AS Godown
		FROM WarehouseStoreinwards i WITH (NOLOCK)
		WHERE i.companyname = V.ProcessorName AND i.Itemcode = V.ItemCode
		  AND CAST(i.sysdate AS date) = CAST(V.Date AS date)
		  AND UPPER(RTRIM(ISNULL(i.fromwarehouse, ''))) = 'JOB WORKER'
		  AND ABS(ISNULL(i.qty, 0)) > 0
		ORDER BY i.transid
	) pordWh
	WHERE CAST(V.Date AS date) >= @ParaDATEFROM AND CAST(V.Date AS date) <= @ParaDATEto
	  AND (ISNULL(V.iscancel, 'no') = 'no' OR ISNULL(V.iscancel, '') = '')
	  AND NOT EXISTS (
			SELECT 1
			FROM storeinwardspayment p WITH (NOLOCK)
			INNER JOIN storeinwards s WITH (NOLOCK)
				ON s.companyname = p.CompanyName AND s.SrNo = p.SrNo
			WHERE p.CompanyName = V.ProcessorName
			  AND p.ChallanNo = V.MainChallanNo
			  AND p.Categoryseries = 'JBIN-OT'
			  AND ISNULL(p.Cancel, '') <> 'Cancelled'
			  AND s.ItemCode = V.ItemCode
	  )
	  AND (
			EXISTS (
				SELECT 1
				FROM storeinwardspayment p WITH (NOLOCK)
				INNER JOIN storeinwards s WITH (NOLOCK)
					ON s.companyname = p.CompanyName AND s.SrNo = p.SrNo
				WHERE p.CompanyName = V.ProcessorName
				  AND p.ChallanNo = V.MainChallanNo
				  AND p.Categoryseries = 'JBIN-OT'
				  AND ISNULL(p.Cancel, '') <> 'Cancelled'
				  AND s.ItemCode <> V.ItemCode
			)
			OR V.Deptt IN ('SF', 'FG', 'RM Consumables')
	  )
	GROUP BY V.ProcessorName, V.ItemCode, CAST(V.Date AS date), ISNULL(RTRIM(pordWh.Godown), '');

	INSERT INTO #Doc (CompanyName, ItemCode, MoveDate, Kind, Qty, Godown)
	SELECT V.ProcessorName, O.ItemCode, CAST(V.Date AS date), 'ConsOf', CAST(SUM(V.Qty) AS decimal(18,3)),
		ISNULL(RTRIM(consOfWh.Godown), '')
	FROM Despatch.dbo.vw_SubChallanListMulti V WITH (NOLOCK)
	INNER JOIN Despatch.dbo.vw_subsidiaryChallanItem O WITH (NOLOCK)
		ON O.ProcessorName = V.ProcessorName AND O.MainChallanDate = V.MainChallanDate AND O.MainChallanNo = V.MainChallanNo
		AND V.commodityname = O.commodityname
	INNER JOIN #Co t ON t.CompanyName = V.ProcessorName
	OUTER APPLY (
		SELECT TOP 1
			CASE
				WHEN NULLIF(RTRIM(ISNULL(o.fromwarehouse, '')), '') IS NOT NULL THEN RTRIM(o.fromwarehouse) + ' to Consumption of JW'
				ELSE 'Consumption of JW'
			END AS Godown
		FROM WarehouseStoreoutwards o WITH (NOLOCK)
		WHERE o.companyname = V.ProcessorName AND o.itemcode = O.ItemCode
		  AND CAST(o.sysdate AS date) = CAST(V.Date AS date)
		  AND UPPER(RTRIM(ISNULL(o.towarehouse, ''))) = 'CONSUMPTION OF JW'
		  AND ABS(ISNULL(o.qty, 0)) > 0
		ORDER BY o.transid
	) consOfWh
	WHERE CAST(V.Date AS date) >= @ParaDATEFROM AND CAST(V.Date AS date) <= @ParaDATEto
	  AND O.SubGroupName <> V.SubGroupName
	  AND O.Deptt IN ('RM', 'SF', 'FG', 'RM Consumables')
	  AND ISNULL(O.isfreeze, 0) = 0
	  AND EXISTS (
		SELECT 1 FROM Despatch.dbo.vw_subsidiaryChallanItem L WITH (NOLOCK)
		WHERE L.ProcessorName = V.ProcessorName AND L.MainChallanDate = V.MainChallanDate AND L.MainChallanNo = V.MainChallanNo
		  AND L.Itemcode <> V.Itemcode)
	GROUP BY V.ProcessorName, O.ItemCode, CAST(V.Date AS date), ISNULL(RTRIM(consOfWh.Godown), '');

	-- A job-others return consumes the incoming raw material. Those kilograms are
	-- Consumption of JW, so they stay out of Total Consumption Own+JW.
	INSERT INTO #Doc (CompanyName, ItemCode, MoveDate, Kind, Qty, Godown)
	SELECT o.companyname, o.itemcode, CAST(o.sysdate AS date), 'ConsOf', CAST(SUM(ABS(ISNULL(o.qty, 0))) AS decimal(18,3)),
		CASE
			WHEN NULLIF(RTRIM(ISNULL(o.fromwarehouse, '')), '') IS NOT NULL THEN RTRIM(o.fromwarehouse) + ' to Consumption of JW'
			ELSE 'Consumption of JW'
		END
	FROM WarehouseStoreoutwards o WITH (NOLOCK)
	INNER JOIN #Co c ON c.CompanyName = o.companyname
	WHERE o.sysdate >= @ParaDATEFROM AND o.sysdate < DATEADD(day, 1, @ParaDATEto)
	  AND UPPER(RTRIM(ISNULL(o.towarehouse, ''))) = 'CONSUMPTION OF JW'
	  AND ABS(ISNULL(o.qty, 0)) > 0
	GROUP BY o.companyname, o.itemcode, CAST(o.sysdate AS date),
		CASE
			WHEN NULLIF(RTRIM(ISNULL(o.fromwarehouse, '')), '') IS NOT NULL THEN RTRIM(o.fromwarehouse) + ' to Consumption of JW'
			ELSE 'Consumption of JW'
		END;

	DECLARE @TempCompany varchar(max);
	SELECT @TempCompany = STUFF((
		SELECT ',' + CompanyName FROM #Co ORDER BY CompanyName FOR XML PATH(''), TYPE).value('.', 'nvarchar(max)'), 1, 1, '');

	CREATE TABLE #JwOp (
		CompanyName varchar(150) COLLATE DATABASE_DEFAULT,
		ItemCode varchar(50) COLLATE DATABASE_DEFAULT,
		OpOwn decimal(18,3),
		OpOth decimal(18,3)
	);
	IF @TempCompany IS NOT NULL
	BEGIN
		INSERT INTO #JwOp (CompanyName, ItemCode, OpOwn, OpOth)
		SELECT j.CompanyName, j.itemcode, CAST(SUM(ISNULL(j.BalanceQty, 0)) AS decimal(18,3)), 0
		FROM Despatch.dbo.fn_JobWork_Own_op(@ParaDATEFROM, @TempCompany) j
		INNER JOIN #Co c ON c.CompanyName = j.CompanyName
		GROUP BY j.CompanyName, j.itemcode;

		IF EXISTS (SELECT 1 FROM #Co WHERE CompanyName = 'HCP Plastene Bulkpack Ltd')
			INSERT INTO #JwOp (CompanyName, ItemCode, OpOwn, OpOth)
			SELECT CompanyName, itemcode, 0, CAST(SUM(ISNULL(Qty, 0)) AS decimal(18,3))
			FROM Despatch.dbo.fn_JobWork_Other(@ParaDATEFROM, @ParaDATEFROM, 'HCP Plastene Bulkpack Ltd')
			WHERE CompanyName = 'HCP Plastene Bulkpack Ltd'
			GROUP BY CompanyName, itemcode;

		INSERT INTO #JwOp (CompanyName, ItemCode, OpOwn, OpOth)
		SELECT j.CompanyName, j.itemcode, 0, CAST(SUM(ISNULL(j.Qty, 0)) AS decimal(18,3))
		FROM Despatch.dbo.fn_JobWork_Other_thanHCP(@ParaDATEFROM, @ParaDATEFROM, @TempCompany) j
		INNER JOIN #Co c ON c.CompanyName = j.CompanyName
		WHERE j.CompanyName <> 'HCP Plastene Bulkpack Ltd'
		GROUP BY j.CompanyName, j.itemcode;

		-- The opening function reads subsidiary challans. A JBIN-OT receipt is already
		-- in WareHouse, and the period column reads that receipt. Carry it into opening
		-- when the same item and date are not already on a subsidiary challan.
		-- Dates after today stay in this balance when Date From is after those dates.
		INSERT INTO #JwOp (CompanyName, ItemCode, OpOwn, OpOth)
		SELECT v.CompanyName, v.ItemCode, 0,
			CAST(SUM(CASE WHEN v.unit <> 'KGS' THEN ISNULL(v.netwt, 0) ELSE ISNULL(v.acceptedqty, 0) END) AS decimal(18,3))
		FROM Vw_StoreInwards v WITH (NOLOCK)
		INNER JOIN #Co c ON c.CompanyName = v.CompanyName
		WHERE v.Cancel <> 'Cancelled'
		  AND v.Categoryseries = 'JBIN-OT'
		  AND v.itemDeptt IN ('RM', 'SF', 'FG', 'RM Consumables')
		  AND v.sysdate < @ParaDATEFROM
		  AND NOT EXISTS (
				SELECT 1
				FROM Despatch.dbo.vw_subsidiaryChallanItem s WITH (NOLOCK)
				WHERE s.ProcessorName = v.CompanyName
				  AND s.Itemcode = v.ItemCode
				  AND CAST(s.MainChallanDate AS date) = CAST(v.sysdate AS date)
				  AND ISNULL(s.isfreeze, 0) = 0
		  )
		GROUP BY v.CompanyName, v.ItemCode;

		-- Consumption of JW written on the godown before Date From also belongs in
		-- the opening JW balance. The opening function does not read that outward.
		INSERT INTO #JwOp (CompanyName, ItemCode, OpOwn, OpOth)
		SELECT o.companyname, o.itemcode, 0, CAST(-SUM(ABS(ISNULL(o.qty, 0))) AS decimal(18,3))
		FROM WarehouseStoreoutwards o WITH (NOLOCK)
		INNER JOIN #Co c ON c.CompanyName = o.companyname
		WHERE o.sysdate < @ParaDATEFROM
		  AND UPPER(RTRIM(ISNULL(o.towarehouse, ''))) = 'CONSUMPTION OF JW'
		  AND ABS(ISNULL(o.qty, 0)) > 0
		GROUP BY o.companyname, o.itemcode;

		-- The opening function counts a subsidiary order from the main challan date.
		-- Those kilograms are in the factory only from the return date.
		INSERT INTO #JwOp (CompanyName, ItemCode, OpOwn, OpOth)
		SELECT s.ProcessorName, s.Itemcode, 0, CAST(-SUM(ISNULL(s.OrderQty, 0)) AS decimal(18,3))
		FROM Despatch.dbo.vw_subsidiaryChallanItem s WITH (NOLOCK)
		INNER JOIN #Co c ON c.CompanyName = s.ProcessorName
		WHERE CAST(s.MainChallanDate AS date) < @ParaDATEFROM
		  AND ISNULL(s.isfreeze, 0) = 0
		  AND NOT EXISTS (
				SELECT 1
				FROM Despatch.dbo.vw_SubChallanListMulti r WITH (NOLOCK)
				WHERE r.ProcessorName = s.ProcessorName
				  AND r.MainChallanNo = s.MainChallanNo
				  AND CAST(r.MainChallanDate AS date) = CAST(s.MainChallanDate AS date)
				  AND r.ItemCode = s.Itemcode
				  AND CAST(r.Date AS date) < @ParaDATEFROM
				  AND (ISNULL(r.iscancel, 'no') = 'no' OR ISNULL(r.iscancel, '') = '')
		  )
		GROUP BY s.ProcessorName, s.Itemcode;
	END

	INSERT INTO #Agg (CompanyName, ItemCode, Purchase, WhIn, Sales, BrSent, Prod, Cons, Adj)
	SELECT d.CompanyName, d.ItemCode, 0, 0, 0, 0, 0, 0, 0
	FROM (
		SELECT CompanyName, ItemCode FROM #Doc
		UNION
		SELECT CompanyName, ItemCode FROM #JwOp
	) d
	WHERE NOT EXISTS (SELECT 1 FROM #Agg a WHERE a.CompanyName = d.CompanyName AND a.ItemCode = d.ItemCode)
	GROUP BY d.CompanyName, d.ItemCode;

	UPDATE a
	SET RecdOwn = ISNULL(d.RecdOwn, 0),
		RecdOth = ISNULL(d.RecdOth, 0),
		SentOwn = ISNULL(d.SentOwn, 0),
		RetOth = ISNULL(d.RetOth, 0),
		ProdAt = ISNULL(d.ProdAt, 0),
		ConsAt = ISNULL(d.ConsAt, 0),
		Pord = ISNULL(d.Pord, 0),
		ConsOf = ISNULL(d.ConsOf, 0)
	FROM #Agg a
	INNER JOIN (
		SELECT CompanyName, ItemCode,
			SUM(CASE WHEN Kind = 'RecdOwn' THEN Qty ELSE 0 END) RecdOwn,
			SUM(CASE WHEN Kind = 'RecdOth' THEN Qty ELSE 0 END) RecdOth,
			SUM(CASE WHEN Kind = 'SentOwn' THEN Qty ELSE 0 END) SentOwn,
			SUM(CASE WHEN Kind = 'RetOth' THEN Qty ELSE 0 END) RetOth,
			SUM(CASE WHEN Kind = 'ProdAt' THEN Qty ELSE 0 END) ProdAt,
			SUM(CASE WHEN Kind = 'ConsAt' THEN Qty ELSE 0 END) ConsAt,
			SUM(CASE WHEN Kind = 'Pord' THEN Qty ELSE 0 END) Pord,
			SUM(CASE WHEN Kind = 'ConsOf' THEN Qty ELSE 0 END) ConsOf
		FROM #Doc
		GROUP BY CompanyName, ItemCode
	) d ON d.CompanyName = a.CompanyName AND d.ItemCode = a.ItemCode;

	UPDATE a
	SET OpOwn = ISNULL(j.OpOwn, 0),
		OpOth = ISNULL(j.OpOth, 0)
	FROM #Agg a
	INNER JOIN (
		SELECT CompanyName, ItemCode, SUM(OpOwn) OpOwn, SUM(OpOth) OpOth
		FROM #JwOp
		GROUP BY CompanyName, ItemCode
	) j ON j.CompanyName = a.CompanyName AND j.ItemCode = a.ItemCode;

	-- Branch receipts leave Purchase, then Warehouse Inwards. Branch sends leave Sales and join Br Transfer Sent.
	SELECT a.CompanyName, a.ItemCode,
		CASE WHEN a.Purchase < 0 THEN 0 WHEN a.Purchase < ISNULL(b.BranchIn, 0) THEN a.Purchase ELSE ISNULL(b.BranchIn, 0) END AS TakeP,
		CASE WHEN a.Sales < 0 THEN 0 WHEN a.Sales < ISNULL(b.BranchOut, 0) THEN a.Sales ELSE ISNULL(b.BranchOut, 0) END AS TakeS,
		CASE WHEN a.WhIn < 0 THEN 0 ELSE a.WhIn END AS WhPos,
		ISNULL(b.BranchIn, 0) AS DocIn
	INTO #Move
	FROM #Agg a
	INNER JOIN (
		SELECT CompanyName, ItemCode,
			SUM(CASE WHEN Kind = 'BranchIn' THEN Qty ELSE 0 END) AS BranchIn,
			SUM(CASE WHEN Kind = 'BranchOut' THEN Qty ELSE 0 END) AS BranchOut
		FROM #Doc
		GROUP BY CompanyName, ItemCode
	) b ON b.CompanyName = a.CompanyName AND b.ItemCode = a.ItemCode
	WHERE ISNULL(b.BranchIn, 0) > 0 OR ISNULL(b.BranchOut, 0) > 0;

	UPDATE a
	SET Purchase = a.Purchase - m.TakeP,
		WhIn = a.WhIn - CASE WHEN (m.DocIn - m.TakeP) < m.WhPos THEN (m.DocIn - m.TakeP) ELSE m.WhPos END,
		Sales = a.Sales - m.TakeS,
		BranchIn = m.TakeP + CASE WHEN (m.DocIn - m.TakeP) < m.WhPos THEN (m.DocIn - m.TakeP) ELSE m.WhPos END,
		BrSent = a.BrSent + m.TakeS
	FROM #Agg a
	INNER JOIN #Move m ON m.CompanyName = a.CompanyName AND m.ItemCode = a.ItemCode;

	IF NULLIF(RTRIM(@CellColumn), '') IS NOT NULL
	BEGIN
		DECLARE @Want varchar(40) = RTRIM(@CellColumn);
		DECLARE @OnlyItem varchar(50) = NULLIF(RTRIM(@CellItem), '');

		IF @Want IN ('Purchase', 'Warehouse Inwards', 'Warehouse Transfer In', 'Sales', 'Br Transfer Sent', 'Warehouse Transfer Out', 'Total Production Own+JW', 'Total Consumption Own+JW', 'Stock Adjustment Entry', 'Net Production Own', 'Net Consumption Own')
		BEGIN
			DECLARE @Move varchar(40) = CASE
				WHEN @Want IN ('Total Production Own+JW', 'Net Production Own') THEN 'Total Production Own+JW'
				WHEN @Want IN ('Total Consumption Own+JW', 'Net Consumption Own') THEN 'Total Consumption Own+JW'
				ELSE @Want END;
			SELECT m.ItemCode, m.MoveDate AS [Date], m.MoveType AS Label, CAST(SUM(m.Qty) AS decimal(18,3)) AS Kg, m.Godown
			FROM #Mv m
			WHERE m.MoveDate >= @ParaDATEFROM AND m.MoveDate <= @ParaDATEto
			  AND m.MoveType = @Move
			  AND (@OnlyItem IS NULL OR m.ItemCode = @OnlyItem)
			GROUP BY m.ItemCode, m.MoveDate, m.MoveType, m.Godown
			ORDER BY m.MoveDate, m.ItemCode, m.Godown;
			RETURN;
		END

		DECLARE @Kind varchar(20) = CASE @Want
			WHEN 'Branch Tfr Recd' THEN 'BranchIn'
			WHEN 'Recd from JW (Own)' THEN 'RecdOwn'
			WHEN 'Recd For JW (Others)' THEN 'RecdOth'
			WHEN 'Sent for JW (Own)' THEN 'SentOwn'
			WHEN 'Return JW(Others)' THEN 'RetOth'
			WHEN 'Production at JW' THEN 'ProdAt'
			WHEN 'Consumption At JW' THEN 'ConsAt'
			WHEN 'Production Of JW' THEN 'Pord'
			WHEN 'Consumption Of JW' THEN 'ConsOf'
			ELSE '' END;

		SELECT d.ItemCode, d.MoveDate AS [Date], d.Kind AS Label, CAST(SUM(d.Qty) AS decimal(18,3)) AS Kg, d.Godown
		FROM #Doc d
		WHERE @Kind <> ''
		  AND d.Kind = @Kind
		  AND d.MoveDate >= @ParaDATEFROM AND d.MoveDate <= @ParaDATEto
		  AND (@OnlyItem IS NULL OR d.ItemCode = @OnlyItem)
		GROUP BY d.ItemCode, d.MoveDate, d.Kind, d.Godown
		ORDER BY d.MoveDate, d.ItemCode, d.Godown;
		RETURN;
	END

	INSERT INTO #Bal (CompanyName, ItemCode, ItemName, MainGroup, SubGroupName, Sort, OpenKg, CloseKg)
	SELECT a.CompanyName, a.ItemCode,
		ISNULL(i.ItemName, a.ItemCode),
		ISNULL(i.Deptt, ''),
		ISNULL(NULLIF(RTRIM(ISNULL(i.SubGroupName, '')), ''), ISNULL(i.GroupName, '')),
		CASE i.Deptt WHEN 'RM' THEN 1 WHEN 'SF' THEN 2 WHEN 'FG' THEN 3 ELSE 4 END,
		0, 0
	FROM #Agg a
	LEFT JOIN Item i WITH (NOLOCK) ON i.CompanyName = a.CompanyName AND i.ItemCode = a.ItemCode
	WHERE NOT EXISTS (SELECT 1 FROM #Bal b WHERE b.CompanyName = a.CompanyName AND b.ItemCode = a.ItemCode)
	  AND ISNULL(i.Deptt, '') IN ('RM', 'SF', 'FG', 'RM Consumables');

	-- Every item code for the selected company stays on the grid, including a zero balance.
	INSERT INTO #Bal (CompanyName, ItemCode, ItemName, MainGroup, SubGroupName, Sort, OpenKg, CloseKg)
	SELECT i.CompanyName, i.ItemCode, ISNULL(i.ItemName, i.ItemCode), i.Deptt,
		ISNULL(NULLIF(RTRIM(ISNULL(i.SubGroupName, '')), ''), ISNULL(i.GroupName, '')),
		CASE i.Deptt WHEN 'RM' THEN 1 WHEN 'SF' THEN 2 WHEN 'FG' THEN 3 ELSE 4 END,
		0, 0
	FROM Item i WITH (NOLOCK)
	INNER JOIN #Co c ON c.CompanyName = i.CompanyName
	WHERE i.Deptt IN ('RM', 'SF', 'FG', 'RM Consumables')
	  AND NOT EXISTS (SELECT 1 FROM #Bal b WHERE b.CompanyName = i.CompanyName AND b.ItemCode = i.ItemCode);

	-- First result set is unused. The form binds the second.
	-- Aditya, 15 Dec 2026. Skipped when the 10:00 mail job calls this procedure.
	IF ISNULL(@SkipReady, 0) = 0
		SELECT CAST(1 AS int) AS LedgerReady;

	IF @RptType = 0
	BEGIN
		SELECT CASE WHEN b.CompanyName IS NULL THEN 'Total ' ELSE b.CompanyName END AS CompanyName,
			b.MainGroup, b.ItemCode AS ItemCode, b.SubGroupName,
			format(round(ISNULL(SUM(b.OpenKg), 0) - ISNULL(SUM(a.OpOth), 0), @qtyPar), '0.000') AS [Op.Factory Owned],
			format(round(ISNULL(SUM(a.OpOth), 0), @qtyPar), '0.000') AS [Op.Factory JW (Others)],
			format(round(ISNULL(SUM(a.OpOwn), 0), @qtyPar), '0.000') AS [Op.At JW (Own)],
			format(round(ISNULL(SUM(a.BranchIn), 0), @qtyPar), '0.000') AS [Branch Tfr Recd],
			format(round(ISNULL(SUM(a.Purchase), 0), @qtyPar), '0.000') AS [Purchase],
			format(round(ISNULL(SUM(a.WhIn), 0), @qtyPar), '0.000') AS [Warehouse Inwards],
			format(round(ISNULL(SUM(a.XferIn), 0), @qtyPar), '0.000') AS [Warehouse Transfer In],
			format(round(ISNULL(SUM(a.RecdOwn), 0), @qtyPar), '0.000') AS [Recd from JW (Own)],
			format(round(ISNULL(SUM(a.RecdOth), 0), @qtyPar), '0.000') AS [Recd For JW (Others)],
			format(round(ISNULL(SUM(a.Sales), 0), @qtyPar), '0.000') AS [Sales],
			format(round(ISNULL(SUM(a.BrSent), 0), @qtyPar), '0.000') AS [Br Transfer Sent],
			format(round(ISNULL(SUM(a.XferOut), 0), @qtyPar), '0.000') AS [Warehouse Transfer Out],
			format(round(ISNULL(SUM(a.SentOwn), 0), @qtyPar), '0.000') AS [Sent for JW (Own)],
			format(round(ISNULL(SUM(a.RetOth), 0), @qtyPar), '0.000') AS [Return JW(Others)],
			format(round(ISNULL(SUM(a.Prod), 0), @qtyPar), '0.000') AS [Total Production Own+JW],
			format(round(ISNULL(SUM(a.Cons), 0), @qtyPar), '0.000') AS [Total Consumption Own+JW],
			format(round(ISNULL(SUM(a.ProdAt), 0), @qtyPar), '0.000') AS [Production at JW],
			format(round(ISNULL(SUM(a.ConsAt), 0), @qtyPar), '0.000') AS [Consumption At JW],
			format(round(ISNULL(SUM(a.Pord), 0), @qtyPar), '0.000') AS [Production Of JW],
			format(round(ISNULL(SUM(a.ConsOf), 0), @qtyPar), '0.000') AS [Consumption Of JW],
			format(round(ISNULL(SUM(a.Adj), 0), @qtyPar), '0.000') AS [Stock Adjustment Entry],
			format(round(ISNULL(SUM(a.Prod), 0), @qtyPar), '0.000') AS [Net Production Own],
			format(round(ISNULL(SUM(a.Cons), 0), @qtyPar), '0.000') AS [Net Consumption Own],
			format(round(ISNULL(SUM(b.CloseKg), 0) - (ISNULL(SUM(a.OpOth), 0) + ISNULL(SUM(a.RecdOth), 0) - ISNULL(SUM(a.RetOth), 0) - ISNULL(SUM(a.ConsOf), 0) + ISNULL(SUM(a.Pord), 0) + ISNULL(SUM(a.Pord), 0)), @qtyPar), '0.000') AS [Cl.Factory Owned],
			format(round(ISNULL(SUM(a.OpOth), 0) + ISNULL(SUM(a.RecdOth), 0) - ISNULL(SUM(a.RetOth), 0) - ISNULL(SUM(a.ConsOf), 0) + ISNULL(SUM(a.Pord), 0) + ISNULL(SUM(a.Pord), 0), @qtyPar), '0.000') AS [Cl.Factory JW (Others)],
			format(round(ISNULL(SUM(a.OpOwn), 0) - ISNULL(SUM(a.RecdOwn), 0) + ISNULL(SUM(a.SentOwn), 0) - ISNULL(SUM(a.ConsAt), 0) + ISNULL(SUM(a.ProdAt), 0), @qtyPar), '0.000') AS [Cl.At JW (Own)]
		FROM #Bal b
		LEFT JOIN #Agg a ON a.CompanyName = b.CompanyName AND a.ItemCode = b.ItemCode
		GROUP BY GROUPING SETS ((b.CompanyName, b.Sort, b.MainGroup, b.ItemCode, b.SubGroupName), ())
		ORDER BY CASE WHEN b.CompanyName IS NULL THEN 1 ELSE 0 END, b.Sort, b.MainGroup, b.ItemCode;
	END
	ELSE IF @RptType = 2
	BEGIN
		CREATE TABLE #Day (
			CompanyName varchar(150) COLLATE DATABASE_DEFAULT,
			MoveDate date,
			Purchase decimal(18,3),
			WhIn decimal(18,3),
			XferIn decimal(18,3),
			Sales decimal(18,3),
			BrSent decimal(18,3),
			XferOut decimal(18,3),
			Prod decimal(18,3),
			Cons decimal(18,3),
			Adj decimal(18,3),
			NetSigned decimal(18,3)
		);
		INSERT INTO #Day
		SELECT CompanyName, MoveDate,
			SUM(CASE WHEN MoveType = 'Purchase' THEN Qty ELSE 0 END),
			SUM(CASE WHEN MoveType = 'Warehouse Inwards' THEN Qty ELSE 0 END),
			SUM(CASE WHEN MoveType = 'Warehouse Transfer In' THEN Qty ELSE 0 END),
			SUM(CASE WHEN MoveType = 'Sales' THEN Qty ELSE 0 END),
			SUM(CASE WHEN MoveType = 'Br Transfer Sent' THEN Qty ELSE 0 END),
			SUM(CASE WHEN MoveType = 'Warehouse Transfer Out' THEN Qty ELSE 0 END),
			SUM(CASE WHEN MoveType = 'Total Production Own+JW' THEN Qty ELSE 0 END),
			SUM(CASE WHEN MoveType = 'Total Consumption Own+JW' THEN Qty ELSE 0 END),
			SUM(CASE WHEN MoveType = 'Stock Adjustment Entry' THEN Qty ELSE 0 END),
			SUM(Qty * Dir)
		FROM #Mv m
		WHERE MoveDate <= @ParaDATEto
		  AND EXISTS (SELECT 1 FROM #Bal b WHERE b.CompanyName = m.CompanyName AND b.ItemCode = m.ItemCode)
		GROUP BY CompanyName, MoveDate;

		SELECT CompanyName, MoveDate,
			SUM(CASE WHEN Kind = 'BranchIn' THEN Qty ELSE 0 END) BranchIn,
			SUM(CASE WHEN Kind = 'BranchOut' THEN Qty ELSE 0 END) BranchOut,
			SUM(CASE WHEN Kind = 'RecdOwn' THEN Qty ELSE 0 END) RecdOwn,
			SUM(CASE WHEN Kind = 'RecdOth' THEN Qty ELSE 0 END) RecdOth,
			SUM(CASE WHEN Kind = 'SentOwn' THEN Qty ELSE 0 END) SentOwn,
			SUM(CASE WHEN Kind = 'RetOth' THEN Qty ELSE 0 END) RetOth,
			SUM(CASE WHEN Kind = 'ProdAt' THEN Qty ELSE 0 END) ProdAt,
			SUM(CASE WHEN Kind = 'ConsAt' THEN Qty ELSE 0 END) ConsAt,
			SUM(CASE WHEN Kind = 'Pord' THEN Qty ELSE 0 END) Pord,
			SUM(CASE WHEN Kind = 'ConsOf' THEN Qty ELSE 0 END) ConsOf
		INTO #DocDay
		FROM #Doc
		GROUP BY CompanyName, MoveDate;

		-- Branch receipts leave Purchase, then Warehouse Inwards. Branch sends leave Sales.
		UPDATE d
		SET Purchase = d.Purchase - CASE WHEN d.Purchase < ISNULL(g.BranchIn, 0) THEN d.Purchase ELSE ISNULL(g.BranchIn, 0) END,
			WhIn = d.WhIn - CASE
				WHEN (ISNULL(g.BranchIn, 0) - CASE WHEN d.Purchase < ISNULL(g.BranchIn, 0) THEN d.Purchase ELSE ISNULL(g.BranchIn, 0) END) < d.WhIn
					THEN (ISNULL(g.BranchIn, 0) - CASE WHEN d.Purchase < ISNULL(g.BranchIn, 0) THEN d.Purchase ELSE ISNULL(g.BranchIn, 0) END)
				ELSE d.WhIn END,
			Sales = d.Sales - CASE WHEN d.Sales < ISNULL(g.BranchOut, 0) THEN d.Sales ELSE ISNULL(g.BranchOut, 0) END,
			BrSent = d.BrSent + CASE WHEN d.Sales < ISNULL(g.BranchOut, 0) THEN d.Sales ELSE ISNULL(g.BranchOut, 0) END
		FROM #Day d
		INNER JOIN #DocDay g ON g.CompanyName = d.CompanyName AND g.MoveDate = d.MoveDate
		WHERE ISNULL(g.BranchIn, 0) > 0 OR ISNULL(g.BranchOut, 0) > 0;

		SELECT CompanyName, SUM(OpOwn) OpOwn, SUM(OpOth) OpOth
		INTO #JwCo
		FROM #Agg
		GROUP BY CompanyName;

		;WITH n AS (
			SELECT @ParaDATEFROM AS MoveDate
			UNION ALL
			SELECT DATEADD(day, 1, MoveDate)
			FROM n
			WHERE MoveDate < @ParaDATEto
		),
		co AS (
			SELECT CompanyName, SUM(OpenKg) AS OpenFrom, SUM(CloseKg) AS CloseTo, SUM(OpenKg) AS NowAnchor
			FROM #Bal
			GROUP BY CompanyName
		)
		SELECT CASE WHEN z.CompanyName IS NULL THEN 'Total ' ELSE z.CompanyName END AS CompanyName,
			z.MoveDate AS [Date],
			format(round(z.OpenKg - z.OpOthOpen, @qtyPar), '0.000') AS [Op.Factory Owned],
			format(round(z.OpOthOpen, @qtyPar), '0.000') AS [Op.Factory JW (Others)],
			format(round(z.OpOwnOpen, @qtyPar), '0.000') AS [Op.At JW (Own)],
			format(round(z.BranchIn, @qtyPar), '0.000') AS [Branch Tfr Recd],
			format(round(z.Purchase, @qtyPar), '0.000') AS [Purchase],
			format(round(z.WhIn, @qtyPar), '0.000') AS [Warehouse Inwards],
			format(round(z.XferIn, @qtyPar), '0.000') AS [Warehouse Transfer In],
			format(round(z.RecdOwn, @qtyPar), '0.000') AS [Recd from JW (Own)],
			format(round(z.RecdOth, @qtyPar), '0.000') AS [Recd For JW (Others)],
			format(round(z.Sales, @qtyPar), '0.000') AS [Sales],
			format(round(z.BrSent, @qtyPar), '0.000') AS [Br Transfer Sent],
			format(round(z.XferOut, @qtyPar), '0.000') AS [Warehouse Transfer Out],
			format(round(z.SentOwn, @qtyPar), '0.000') AS [Sent for JW (Own)],
			format(round(z.RetOth, @qtyPar), '0.000') AS [Return JW(Others)],
			format(round(z.Prod, @qtyPar), '0.000') AS [Total Production Own+JW],
			format(round(z.Cons, @qtyPar), '0.000') AS [Total Consumption Own+JW],
			format(round(z.ProdAt, @qtyPar), '0.000') AS [Production at JW],
			format(round(z.ConsAt, @qtyPar), '0.000') AS [Consumption At JW],
			format(round(z.Pord, @qtyPar), '0.000') AS [Production Of JW],
			format(round(z.ConsOf, @qtyPar), '0.000') AS [Consumption Of JW],
			format(round(z.Adj, @qtyPar), '0.000') AS [Stock Adjustment Entry],
			format(round(z.Prod, @qtyPar), '0.000') AS [Net Production Own],
			format(round(z.Cons, @qtyPar), '0.000') AS [Net Consumption Own],
			format(round(z.CloseKg - (z.OpOth + z.RecdOthRun - z.RetOthRun - z.ConsOfRun + z.PordRun + z.PordRun), @qtyPar), '0.000') AS [Cl.Factory Owned],
			format(round(z.OpOth + z.RecdOthRun - z.RetOthRun - z.ConsOfRun + z.PordRun + z.PordRun, @qtyPar), '0.000') AS [Cl.Factory JW (Others)],
			format(round(z.OpOwn - z.RecdOwnRun + z.SentOwnRun - z.ConsAtRun + z.ProdAtRun, @qtyPar), '0.000') AS [Cl.At JW (Own)]
		FROM (
			SELECT c.CompanyName, n.MoveDate,
				c.OpenFrom + ISNULL((
					SELECT SUM(d.NetSigned) FROM #Day d
					WHERE d.CompanyName = c.CompanyName AND d.MoveDate >= @ParaDATEFROM AND d.MoveDate < n.MoveDate
				), 0) AS OpenKg,
				ISNULL(d.Purchase, 0) AS Purchase,
				ISNULL(d.WhIn, 0) AS WhIn,
				ISNULL(d.XferIn, 0) AS XferIn,
				ISNULL(d.Sales, 0) AS Sales,
				ISNULL(d.BrSent, 0) AS BrSent,
				ISNULL(d.XferOut, 0) AS XferOut,
				ISNULL(d.Prod, 0) AS Prod,
				ISNULL(d.Cons, 0) AS Cons,
				ISNULL(d.Adj, 0) AS Adj,
				c.OpenFrom + ISNULL((
					SELECT SUM(d2.NetSigned) FROM #Day d2
					WHERE d2.CompanyName = c.CompanyName AND d2.MoveDate >= @ParaDATEFROM AND d2.MoveDate <= n.MoveDate
				), 0) AS CloseKg,
				ISNULL(j.OpOth, 0) AS OpOth,
				ISNULL(j.OpOwn, 0) AS OpOwn,
				ISNULL(j.OpOth, 0)
					+ ISNULL((SELECT SUM(x.RecdOth) FROM #DocDay x WHERE x.CompanyName = c.CompanyName AND x.MoveDate < n.MoveDate), 0)
					- ISNULL((SELECT SUM(x.RetOth) FROM #DocDay x WHERE x.CompanyName = c.CompanyName AND x.MoveDate < n.MoveDate), 0)
					- ISNULL((SELECT SUM(x.ConsOf) FROM #DocDay x WHERE x.CompanyName = c.CompanyName AND x.MoveDate < n.MoveDate), 0)
					+ ISNULL((SELECT SUM(x.Pord) FROM #DocDay x WHERE x.CompanyName = c.CompanyName AND x.MoveDate < n.MoveDate), 0)
					+ ISNULL((SELECT SUM(x.Pord) FROM #DocDay x WHERE x.CompanyName = c.CompanyName AND x.MoveDate < n.MoveDate), 0) AS OpOthOpen,
				ISNULL(j.OpOwn, 0)
					- ISNULL((SELECT SUM(x.RecdOwn) FROM #DocDay x WHERE x.CompanyName = c.CompanyName AND x.MoveDate < n.MoveDate), 0)
					+ ISNULL((SELECT SUM(x.SentOwn) FROM #DocDay x WHERE x.CompanyName = c.CompanyName AND x.MoveDate < n.MoveDate), 0)
					- ISNULL((SELECT SUM(x.ConsAt) FROM #DocDay x WHERE x.CompanyName = c.CompanyName AND x.MoveDate < n.MoveDate), 0)
					+ ISNULL((SELECT SUM(x.ProdAt) FROM #DocDay x WHERE x.CompanyName = c.CompanyName AND x.MoveDate < n.MoveDate), 0) AS OpOwnOpen,
				ISNULL(g.BranchIn, 0) AS BranchIn,
				ISNULL(g.RecdOwn, 0) AS RecdOwn,
				ISNULL(g.RecdOth, 0) AS RecdOth,
				ISNULL(g.SentOwn, 0) AS SentOwn,
				ISNULL(g.RetOth, 0) AS RetOth,
				ISNULL(g.ProdAt, 0) AS ProdAt,
				ISNULL(g.ConsAt, 0) AS ConsAt,
				ISNULL(g.Pord, 0) AS Pord,
				ISNULL(g.ConsOf, 0) AS ConsOf,
				ISNULL((SELECT SUM(x.RecdOth) FROM #DocDay x WHERE x.CompanyName = c.CompanyName AND x.MoveDate < n.MoveDate), 0) AS RecdOthOpen,
				ISNULL((SELECT SUM(x.RecdOth) FROM #DocDay x WHERE x.CompanyName = c.CompanyName AND x.MoveDate <= n.MoveDate), 0) AS RecdOthRun,
				ISNULL((SELECT SUM(x.RetOth) FROM #DocDay x WHERE x.CompanyName = c.CompanyName AND x.MoveDate <= n.MoveDate), 0) AS RetOthRun,
				ISNULL((SELECT SUM(x.ConsOf) FROM #DocDay x WHERE x.CompanyName = c.CompanyName AND x.MoveDate <= n.MoveDate), 0) AS ConsOfRun,
				ISNULL((SELECT SUM(x.Pord) FROM #DocDay x WHERE x.CompanyName = c.CompanyName AND x.MoveDate <= n.MoveDate), 0) AS PordRun,
				ISNULL((SELECT SUM(x.RecdOwn) FROM #DocDay x WHERE x.CompanyName = c.CompanyName AND x.MoveDate <= n.MoveDate), 0) AS RecdOwnRun,
				ISNULL((SELECT SUM(x.SentOwn) FROM #DocDay x WHERE x.CompanyName = c.CompanyName AND x.MoveDate <= n.MoveDate), 0) AS SentOwnRun,
				ISNULL((SELECT SUM(x.ConsAt) FROM #DocDay x WHERE x.CompanyName = c.CompanyName AND x.MoveDate <= n.MoveDate), 0) AS ConsAtRun,
				ISNULL((SELECT SUM(x.ProdAt) FROM #DocDay x WHERE x.CompanyName = c.CompanyName AND x.MoveDate <= n.MoveDate), 0) AS ProdAtRun
			FROM n
			CROSS JOIN co c
			LEFT JOIN #Day d ON d.CompanyName = c.CompanyName AND d.MoveDate = n.MoveDate
			LEFT JOIN #DocDay g ON g.CompanyName = c.CompanyName AND g.MoveDate = n.MoveDate
			LEFT JOIN #JwCo j ON j.CompanyName = c.CompanyName
		) z
		ORDER BY CASE WHEN z.CompanyName IS NULL THEN 1 ELSE 0 END, z.CompanyName, z.MoveDate
		OPTION (MAXRECURSION 0);
	END
	ELSE
	BEGIN
		SELECT CASE WHEN b.CompanyName IS NULL THEN 'Total ' ELSE b.CompanyName END AS CompanyName,
			b.MainGroup, b.ItemCode AS ItemCode, b.SubGroupName, b.ItemName,
			format(round(ISNULL(SUM(b.OpenKg), 0) - ISNULL(SUM(a.OpOth), 0), @qtyPar), '0.000') AS [Op.Factory Owned],
			format(round(ISNULL(SUM(a.OpOth), 0), @qtyPar), '0.000') AS [Op.Factory JW (Others)],
			format(round(ISNULL(SUM(a.OpOwn), 0), @qtyPar), '0.000') AS [Op.At JW (Own)],
			format(round(ISNULL(SUM(a.BranchIn), 0), @qtyPar), '0.000') AS [Branch Tfr Recd],
			format(round(ISNULL(SUM(a.Purchase), 0), @qtyPar), '0.000') AS [Purchase],
			format(round(ISNULL(SUM(a.WhIn), 0), @qtyPar), '0.000') AS [Warehouse Inwards],
			format(round(ISNULL(SUM(a.XferIn), 0), @qtyPar), '0.000') AS [Warehouse Transfer In],
			format(round(ISNULL(SUM(a.RecdOwn), 0), @qtyPar), '0.000') AS [Recd from JW (Own)],
			format(round(ISNULL(SUM(a.RecdOth), 0), @qtyPar), '0.000') AS [Recd For JW (Others)],
			format(round(ISNULL(SUM(a.Sales), 0), @qtyPar), '0.000') AS [Sales],
			format(round(ISNULL(SUM(a.BrSent), 0), @qtyPar), '0.000') AS [Br Transfer Sent],
			format(round(ISNULL(SUM(a.XferOut), 0), @qtyPar), '0.000') AS [Warehouse Transfer Out],
			format(round(ISNULL(SUM(a.SentOwn), 0), @qtyPar), '0.000') AS [Sent for JW (Own)],
			format(round(ISNULL(SUM(a.RetOth), 0), @qtyPar), '0.000') AS [Return JW(Others)],
			format(round(ISNULL(SUM(a.Prod), 0), @qtyPar), '0.000') AS [Total Production Own+JW],
			format(round(ISNULL(SUM(a.Cons), 0), @qtyPar), '0.000') AS [Total Consumption Own+JW],
			format(round(ISNULL(SUM(a.ProdAt), 0), @qtyPar), '0.000') AS [Production at JW],
			format(round(ISNULL(SUM(a.ConsAt), 0), @qtyPar), '0.000') AS [Consumption At JW],
			format(round(ISNULL(SUM(a.Pord), 0), @qtyPar), '0.000') AS [Production Of JW],
			format(round(ISNULL(SUM(a.ConsOf), 0), @qtyPar), '0.000') AS [Consumption Of JW],
			format(round(ISNULL(SUM(a.Adj), 0), @qtyPar), '0.000') AS [Stock Adjustment Entry],
			format(round(ISNULL(SUM(a.Prod), 0), @qtyPar), '0.000') AS [Net Production Own],
			format(round(ISNULL(SUM(a.Cons), 0), @qtyPar), '0.000') AS [Net Consumption Own],
			format(round(ISNULL(SUM(b.CloseKg), 0) - (ISNULL(SUM(a.OpOth), 0) + ISNULL(SUM(a.RecdOth), 0) - ISNULL(SUM(a.RetOth), 0) - ISNULL(SUM(a.ConsOf), 0) + ISNULL(SUM(a.Pord), 0) + ISNULL(SUM(a.Pord), 0)), @qtyPar), '0.000') AS [Cl.Factory Owned],
			format(round(ISNULL(SUM(a.OpOth), 0) + ISNULL(SUM(a.RecdOth), 0) - ISNULL(SUM(a.RetOth), 0) - ISNULL(SUM(a.ConsOf), 0) + ISNULL(SUM(a.Pord), 0) + ISNULL(SUM(a.Pord), 0), @qtyPar), '0.000') AS [Cl.Factory JW (Others)],
			format(round(ISNULL(SUM(a.OpOwn), 0) - ISNULL(SUM(a.RecdOwn), 0) + ISNULL(SUM(a.SentOwn), 0) - ISNULL(SUM(a.ConsAt), 0) + ISNULL(SUM(a.ProdAt), 0), @qtyPar), '0.000') AS [Cl.At JW (Own)]
		FROM #Bal b
		LEFT JOIN #Agg a ON a.CompanyName = b.CompanyName AND a.ItemCode = b.ItemCode
		GROUP BY GROUPING SETS ((b.CompanyName, b.Sort, b.MainGroup, b.SubGroupName, b.ItemName, b.ItemCode), ())
		ORDER BY CASE WHEN b.CompanyName IS NULL THEN 1 ELSE 0 END, b.Sort, b.SubGroupName, b.ItemName;
	END
END
