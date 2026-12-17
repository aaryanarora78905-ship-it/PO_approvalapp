-- Aditya, 15 Dec 2026.
-- Roll mail for K.P. only. The earlier procedure SP_KP_STOCKBOOK_MAIL is not changed.
-- The 10:00 job calls this procedure.
-- The message shows totals: roll stock as on this morning, then yesterday's
-- inward, outward, production, consumption, purchase and sales.
-- The Excel file has every roll behind those totals.
-- Consumption: when a roll is laminated, the unlaminated roll is consumed
-- and the laminated roll is production. A roll sent into a bag godown is also consumed.
-- Despatch cards dated before 1 Dec 2026 are not in the stock. They were never on the book.
-- @Send = 0 fills the sheet and does not mail it.
-- @OnlyTo, when set, sends only to that address. The 10:00 job does not pass it.

CREATE OR ALTER PROCEDURE dbo.SP_KP_ROLL_MAIL
	@Send bit = 1,
	@OnlyTo nvarchar(300) = NULL
AS
BEGIN
	SET NOCOUNT ON;

	DECLARE @Today date = CAST(GETDATE() AS date);
	DECLARE @Yday date = DATEADD(day, -1, @Today);

	IF OBJECT_ID('dbo.KP_RollMailLine') IS NULL
	BEGIN
		CREATE TABLE dbo.KP_RollMailLine (
			Sort int NOT NULL,
			Kind varchar(20) NOT NULL,
			OnDate date NULL,
			CompanyName varchar(150) NULL,
			RollNo varchar(80) NULL,
			Quality varchar(200) NULL,
			FromGodown varchar(80) NULL,
			ToGodown varchar(80) NULL,
			Kg decimal(18,3) NULL,
			Metre decimal(18,1) NULL,
			Note varchar(220) NULL,
			LoomType varchar(20) NULL,
			ItemCode varchar(40) NULL
		);
	END

	IF COL_LENGTH('dbo.KP_RollMailLine', 'LoomType') IS NULL
		ALTER TABLE dbo.KP_RollMailLine ADD LoomType varchar(20) NULL;
	IF COL_LENGTH('dbo.KP_RollMailLine', 'ItemCode') IS NULL
		ALTER TABLE dbo.KP_RollMailLine ADD ItemCode varchar(40) NULL;

	TRUNCATE TABLE dbo.KP_RollMailLine;

	CREATE TABLE #Co (CompanyName varchar(150) COLLATE DATABASE_DEFAULT NOT NULL PRIMARY KEY);
	INSERT INTO #Co (CompanyName) VALUES
		('K.P. WOVEN PRIVATE LIMITED'),
		('K.P. WOVEN PRIVATE LIMITED (UNIT-II)'),
		('K.P. WOVEN PRIVATE LIMITED (UNIT-II) NANICHIRAI'),
		('K.P. WOVEN PRIVATE LIMITED (UNIT-III)');

	-- Aditya, 16 Dec 2026. Stock follows the roll transfer screen for every K.P. unit,
	-- warehouse and both roll types. Two differences: a roll still in Despatch stays
	-- on this list until it is invoiced, and a loom or needle roll sent to FIBC is
	-- not a roll any more. Lamination below is unchanged: the old roll is consumption
	-- and the new roll is production. Loom stock is built one unit at a time, the
	-- same way that screen opens one company.
	SELECT vItemCode INTO #LoomGone
	FROM prod_rmd_inout WITH (NOLOCK)
	WHERE vToGodown IN ('Despatch Godown', 'Stock Adjustment Entry', 'Cutting Godown', 'FIBC Bag Godown', 'Small Bag Godown')
	  AND vtype = 'Loom'
	GROUP BY vItemCode;
	CREATE CLUSTERED INDEX ix_LoomGone ON #LoomGone (vItemCode);

	DECLARE @OneCo varchar(150);
	DECLARE co CURSOR LOCAL FAST_FORWARD FOR SELECT CompanyName FROM #Co;
	OPEN co;
	FETCH NEXT FROM co INTO @OneCo;
	WHILE @@FETCH_STATUS = 0
	BEGIN
		INSERT INTO dbo.KP_RollMailLine (Sort, Kind, OnDate, CompanyName, RollNo, Quality, FromGodown, ToGodown, Kg, Metre, Note, LoomType, ItemCode)
		SELECT 1, 'Stock', @Today, v.Companyname,
			LEFT(REPLACE(REPLACE(ISNULL(v.RollNo, ''), CHAR(13), ' '), CHAR(10), ' '), 80),
			LEFT(REPLACE(REPLACE(ISNULL(v.Quality, ''), CHAR(13), ' '), CHAR(10), ' '), 120),
			'', v.Godown, CAST(ROUND(v.fPendingQty, 3) AS decimal(18,3)), CAST(ISNULL(v.Metre, 0) AS decimal(18,1)),
			'Still in this godown', 'Loom', ISNULL(v.FGItemCode, '')
		FROM (
			SELECT Companyname, ISNULL(CuttingRollNo, RollNo) AS RollNo, Quality, Metre, fPendingQty, FGItemCode,
				CASE WHEN vToGodown IS NULL THEN Location ELSE vToGodown END AS Godown
			FROM vw_Prod_BeforeRMD WITH (NOLOCK)
			WHERE Companyname = @OneCo
			  AND status = 'Loom'
			  AND ISNULL(vStatus, 'Approved') = 'Approved'
			  AND ROUND(fPendingQty, 2) > 0
		) v
		WHERE ISNULL(v.Godown, '') <> ''
		  AND NOT EXISTS (SELECT 1 FROM #LoomGone g WHERE g.vItemCode = REPLACE(v.RollNo, 'CUT', ''));
		FETCH NEXT FROM co INTO @OneCo;
	END
	CLOSE co;
	DEALLOCATE co;

	INSERT INTO dbo.KP_RollMailLine (Sort, Kind, OnDate, CompanyName, RollNo, Quality, FromGodown, ToGodown, Kg, Metre, Note, LoomType, ItemCode)
	SELECT 1, 'Stock', @Today, cte.Companyname,
		LEFT(REPLACE(REPLACE(ISNULL(cte.RollNo, ''), CHAR(13), ' '), CHAR(10), ' '), 80),
		LEFT(REPLACE(REPLACE(ISNULL(cte.Quality, ''), CHAR(13), ' '), CHAR(10), ' '), 120),
		'', cte.vToGodown, CAST(ROUND(cte.fPendingQty, 3) AS decimal(18,3)), CAST(ISNULL(cte.Metre, 0) AS decimal(18,1)),
		'Still in this godown', 'Needle Loom', ISNULL(cte.FGItemcode, '')
	FROM (
		SELECT temp.Companyname, temp.RollNo, temp.Quality, temp.Metre,
			(ISNULL(temp.NetWt, rmd.fPendingQty) - ISNULL(c.CutInKG, 0)) AS fPendingQty,
			ISNULL(rmd.vToGodown, temp.Location) AS vToGodown, temp.FGItemcode
		FROM (
			SELECT Nloom.Companyname, Nloom.RollNo, Nloom.Quality, CAST(0 AS float) AS Metre, Nloom.NetWt,
				'NeedleLoom' AS status, 'Needle Loom Godown' AS Location, 'IN' AS Category,
				Nloom.MarketingOrdNo AS MarketingOrderno, Nloom.fgitemcode AS FGItemcode
			FROM misneedleloomproductionentry Nloom WITH (NOLOCK)
			WHERE Nloom.Companyname IN (SELECT CompanyName FROM #Co)
			UNION ALL
			SELECT Nloomout.Companyname, Nloomout.RollNo, Nloomout.Quality, CAST(0 AS float) AS Metre, Nloomout.NetWt,
				'NeedleLoom', 'Needle Loom Godown', 'OUT', Nloomout.MarkatingInvNo, Nloomout.FGITEMCODE
			FROM MISNeedleOutsideRollEntry Nloomout WITH (NOLOCK)
			WHERE Nloomout.Companyname IN (SELECT CompanyName FROM #Co)
		) temp
		LEFT JOIN (
			SELECT vCompanyName, vItemCode, vToGodown, fPendingQty, vType, vCategory, (vItemCode + vType) AS VRolls
			FROM (
				SELECT INTOT.vCompanyName,
					CASE WHEN RIGHT(INTOT.vItemCode, 3) = 'CUT' THEN REPLACE(INTOT.vItemCode, 'CUT', '') ELSE INTOT.vItemCode END AS vItemCode,
					INTOT.vToGodown, INTOT.fPendingQty, INTOT.vType, INTOT.vCategory
				FROM Prod_RMD_InOut INTOT WITH (NOLOCK)
				INNER JOIN (
					SELECT MAX(iSrNo) AS MaxIsrNo
					FROM Prod_RMD_InOut WITH (NOLOCK)
					WHERE vType = 'NeedleLoom' AND vCompanyName IN (SELECT CompanyName FROM #Co)
					GROUP BY vItemCode, vType, vCompanyName, vCategory
				) mx ON mx.MaxIsrNo = INTOT.iSrNo
				WHERE INTOT.vType = 'NeedleLoom'
			) a
		) rmd ON rmd.vCompanyName = temp.Companyname AND temp.RollNo = rmd.vItemCode
			AND rmd.vType = temp.status
			AND (rmd.vCategory = '' OR rmd.vCategory = temp.Category)
			AND temp.RollNo + temp.status = rmd.VRolls
		LEFT JOIN (
			SELECT RollNo, companyname, rollType, PONO AS CUTPONO,
				SUM(ISNULL(FinNetwt, 0) + ISNULL(wastageinkg, 0)) AS CutInKG
			FROM CuttingEntry WITH (NOLOCK)
			WHERE RollType = 'Needleloom' AND CompanyName IN (SELECT CompanyName FROM #Co)
			GROUP BY RollNo, companyname, rollType, PONO
		) c ON c.RollNo = temp.RollNo AND c.companyname = temp.Companyname AND temp.status = c.rollType
			AND temp.MarketingOrderno = c.CUTPONO
	) cte
	INNER JOIN item i WITH (NOLOCK) ON cte.FGItemcode = i.ItemCode AND cte.Companyname = i.CompanyName
	WHERE cte.fPendingQty > 0
	  AND ISNULL(cte.vToGodown, '') <> ''
	  AND cte.vToGodown NOT IN ('FIBC Bag Godown', 'Small Bag Godown')
	  AND NOT EXISTS (
			SELECT 1 FROM prod_rmd_inout x WITH (NOLOCK)
			WHERE x.vItemCode = cte.RollNo AND x.vCompanyName = cte.Companyname
			  AND x.vType = 'NeedleLoom'
			  AND x.vToGodown IN ('Despatch Godown', 'Stock Adjustment Entry')
	  );

	-- Despatch is not on the transfer-screen list. The roll stays here until the tax invoice.
	INSERT INTO dbo.KP_RollMailLine (Sort, Kind, OnDate, CompanyName, RollNo, Quality, FromGodown, ToGodown, Kg, Metre, Note, LoomType, ItemCode)
	SELECT 1, 'Stock', @Today, a.vCompanyName, a.vItemCode,
		LEFT(REPLACE(REPLACE(ISNULL(a.vItemName, ''), CHAR(13), ' '), CHAR(10), ' '), 120),
		'', 'Despatch Godown', CAST(a.fPendingQty AS decimal(18,3)), CAST(ISNULL(a.iMeter, 0) AS decimal(18,1)),
		'In Despatch. Not a sale until it is invoiced',
		CASE WHEN a.vType = 'NeedleLoom' THEN 'Needle Loom' WHEN a.vType = 'Loom' THEN 'Loom' ELSE '' END,
		ISNULL(a.FGITEMCODE, '')
	FROM Prod_RMD_InOut a WITH (NOLOCK)
	INNER JOIN (
		SELECT vCompanyName, vItemCode, MAX(iSrNo) AS iSrNo
		FROM Prod_RMD_InOut WITH (NOLOCK)
		WHERE vStatus = 'Approved' AND vCompanyName IN (SELECT CompanyName FROM #Co)
		GROUP BY vCompanyName, vItemCode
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
	  );

	INSERT INTO dbo.KP_RollMailLine (Sort, Kind, OnDate, CompanyName, RollNo, Quality, FromGodown, ToGodown, Kg, Metre, Note, LoomType, ItemCode)
	SELECT 6, 'Purchase', CAST(o.Sysdate AS date), o.Companyname, o.RollNo,
		LEFT(REPLACE(REPLACE(ISNULL(o.Quality, ''), CHAR(13), ' '), CHAR(10), ' '), 120),
		'', 'Roll Material Godown', CAST(ISNULL(o.NetWt, 0) AS decimal(18,3)), 0,
		'Outside roll received' + CASE WHEN ISNULL(o.InvNo, '') = '' THEN '' ELSE '. Bill ' + o.InvNo END,
		'Loom', ISNULL(o.FGItemCode, '')
	FROM MISOutsideRollEntry o WITH (NOLOCK)
	WHERE o.Sysdate >= @Yday AND o.Sysdate < DATEADD(day, 1, @Yday)
	  AND o.Companyname IN (SELECT CompanyName FROM #Co);

	INSERT INTO dbo.KP_RollMailLine (Sort, Kind, OnDate, CompanyName, RollNo, Quality, FromGodown, ToGodown, Kg, Metre, Note, LoomType, ItemCode)
	SELECT 6, 'Purchase', CAST(o.sysdate AS date), o.Companyname, o.RollNo,
		LEFT(REPLACE(REPLACE(ISNULL(o.Quality, ''), CHAR(13), ' '), CHAR(10), ' '), 120),
		'', 'Roll Material Godown', CAST(ISNULL(o.NetWt, 0) AS decimal(18,3)), 0,
		'Outside needle roll received' + CASE WHEN ISNULL(o.Invno, '') = '' THEN '' ELSE '. Bill ' + o.Invno END,
		'Needle Loom', ISNULL(o.FGITEMCODE, '')
	FROM MISNeedleOutsideRollEntry o WITH (NOLOCK)
	WHERE o.sysdate >= @Yday AND o.sysdate < DATEADD(day, 1, @Yday)
	  AND o.Companyname IN (SELECT CompanyName FROM #Co);

	INSERT INTO dbo.KP_RollMailLine (Sort, Kind, OnDate, CompanyName, RollNo, Quality, FromGodown, ToGodown, Kg, Metre, Note, LoomType, ItemCode)
	SELECT 5, 'Consumption', CAST(l.Sysdate AS date), l.Companyname, l.URollNo,
		LEFT(REPLACE(REPLACE(ISNULL(l.Quality, ''), CHAR(13), ' '), CHAR(10), ' '), 120),
		'Lamination Godown', '', CAST(ISNULL(l.UNetWt, 0) AS decimal(18,3)), 0,
		'Unlaminated roll consumed. Laminated roll is ' + ISNULL(l.RollNo, ''),
		CASE WHEN l.URollNo LIKE '%-NL-%' THEN 'Needle Loom' ELSE 'Loom' END,
		ISNULL(l.FGItemCode, '')
	FROM MISLaminationEntry l WITH (NOLOCK)
	WHERE l.Sysdate >= @Yday AND l.Sysdate < DATEADD(day, 1, @Yday)
	  AND l.HodApprove = 'Approved'
	  AND l.Companyname IN (SELECT CompanyName FROM #Co);

	INSERT INTO dbo.KP_RollMailLine (Sort, Kind, OnDate, CompanyName, RollNo, Quality, FromGodown, ToGodown, Kg, Metre, Note, LoomType, ItemCode)
	SELECT 4, 'Production', CAST(l.Sysdate AS date), l.Companyname, l.RollNo,
		LEFT(REPLACE(REPLACE(ISNULL(l.Quality, ''), CHAR(13), ' '), CHAR(10), ' '), 120),
		'', 'Lamination Godown', CAST(ISNULL(l.NetWt, 0) AS decimal(18,3)), 0,
		'Laminated roll produced from ' + ISNULL(l.URollNo, ''),
		CASE WHEN l.RollNo LIKE '%-NL-%' THEN 'Needle Loom' ELSE 'Loom' END,
		ISNULL(l.FGLAMCODE, '')
	FROM MISLaminationEntry l WITH (NOLOCK)
	WHERE l.Sysdate >= @Yday AND l.Sysdate < DATEADD(day, 1, @Yday)
	  AND l.HodApprove = 'Approved'
	  AND l.Companyname IN (SELECT CompanyName FROM #Co);

	INSERT INTO dbo.KP_RollMailLine (Sort, Kind, OnDate, CompanyName, RollNo, Quality, FromGodown, ToGodown, Kg, Metre, Note, LoomType, ItemCode)
	SELECT
		CASE k.Kind WHEN 'Inward' THEN 2 WHEN 'Outward' THEN 3 WHEN 'Production' THEN 4 WHEN 'Consumption' THEN 5 ELSE 3 END,
		k.Kind, @Yday, v.Companyname, v.RollNo,
		LEFT(REPLACE(REPLACE(ISNULL(v.Quality, ''), CHAR(13), ' '), CHAR(10), ' '), 120),
		ISNULL(v.vFromGodown, ''), ISNULL(v.vToGodown, ''),
		CAST(ISNULL(v.NetWt, 0) AS decimal(18,3)), CAST(ISNULL(v.Metre, 0) AS decimal(18,1)),
		k.Note,
		CASE WHEN io.vType = 'NeedleLoom' OR v.RollNo LIKE '%-NL-%' THEN 'Needle Loom'
			 WHEN io.vType = 'Loom' OR ISNULL(v.RollNo, '') <> '' THEN 'Loom' ELSE '' END,
		ISNULL(NULLIF(io.FGITEMCODE, ''), ISNULL(v.itemcode, ''))
	FROM Vw_prod_LoomTransaferDatewise v WITH (NOLOCK)
	LEFT JOIN Prod_RMD_InOut io WITH (NOLOCK) ON io.iSrNo = v.ISRNO
	CROSS APPLY (
		SELECT
			CASE
				WHEN v.vToGodown IN ('FIBC Bag Godown', 'Small Bag Godown') THEN 'Consumption'
				WHEN UPPER(REPLACE(ISNULL(v.vFromGodown, ''), ' ', '')) IN ('LOOMGODOWN', 'NEEDLELOOMGODOWN') THEN 'Production'
				WHEN v.vToGodown = 'Despatch Godown' OR v.vFromGodown = 'Despatch Godown' THEN 'Outward'
				WHEN ISNULL(v.vFromGodown, '') = ISNULL(v.vToGodown, '') THEN 'Inward'
				WHEN v.vToGodown IN ('Roll Material Godown', 'Lamination Godown', 'Loom Godown', 'NeedleLoom Godown') THEN 'Inward'
				ELSE 'Outward'
			END AS Kind,
			CASE
				WHEN v.vToGodown = 'FIBC Bag Godown' THEN 'Roll consumed. It is FIBC WIP now'
				WHEN v.vToGodown = 'Small Bag Godown' THEN 'Roll consumed into small bags'
				WHEN UPPER(REPLACE(ISNULL(v.vFromGodown, ''), ' ', '')) IN ('LOOMGODOWN', 'NEEDLELOOMGODOWN') THEN 'Roll produced into Roll Material'
				WHEN v.vToGodown = 'Despatch Godown' THEN 'Sent to Despatch. Not a sale until it is invoiced'
				WHEN ISNULL(v.vFromGodown, '') = ISNULL(v.vToGodown, '') THEN 'Within the same godown'
				ELSE 'Godown movement'
			END AS Note
	) k
	WHERE v.TransferDate >= @Yday AND v.TransferDate < DATEADD(day, 1, @Yday)
	  AND v.Companyname IN (SELECT CompanyName FROM #Co)
	  AND NOT (
			k.Kind IN ('Production', 'Inward')
			AND v.vToGodown = 'Roll Material Godown'
			AND EXISTS (
				SELECT 1 FROM dbo.KP_RollMailLine p
				WHERE p.Kind = 'Purchase' AND p.CompanyName = v.Companyname AND p.RollNo = v.RollNo
			)
	  );

	INSERT INTO dbo.KP_RollMailLine (Sort, Kind, OnDate, CompanyName, RollNo, Quality, FromGodown, ToGodown, Kg, Metre, Note, LoomType, ItemCode)
	SELECT 7, 'Sales', CAST(p.Invoice_dt AS date), r.Companyname, r.RollNO,
		LEFT(REPLACE(REPLACE(ISNULL(r.Quality, ''), CHAR(13), ' '), CHAR(10), ' '), 120),
		'Despatch Godown', '', CAST(ISNULL(r.NetWt, 0) AS decimal(18,3)), CAST(ISNULL(r.Metre, 0) AS decimal(18,1)),
		'Invoiced ' + ISNULL(m.InvNo, ''),
		CASE WHEN r.RollNO LIKE '%-NL-%' THEN 'Needle Loom' ELSE 'Loom' END,
		ISNULL(r.FGItemCode, '')
	FROM MISRollforDespatch r WITH (NOLOCK)
	INNER JOIN Despatch.dbo.MappPackingList m WITH (NOLOCK)
		ON m.CompanyName = r.Companyname COLLATE DATABASE_DEFAULT AND m.PackingListNo = r.PACKINGLISTNO COLLATE DATABASE_DEFAULT
	INNER JOIN Despatch.dbo.Packinglist p WITH (NOLOCK)
		ON p.CompanyName = m.CompanyName COLLATE DATABASE_DEFAULT AND p.Invoice_no = m.InvNo COLLATE DATABASE_DEFAULT
	WHERE p.Invoice_dt >= @Yday AND p.Invoice_dt < DATEADD(day, 1, @Yday)
	  AND r.Companyname IN (SELECT CompanyName FROM #Co);

	DECLARE @html nvarchar(max);
	DECLARE @todayTxt nvarchar(30) = FORMAT(@Today, 'dd MMM yyyy', 'en-US');
	DECLARE @ydayTxt nvarchar(30) = FORMAT(@Yday, 'dd MMM yyyy', 'en-US');

	SET @html = N'<html><body style="margin:0;padding:0;background:#eef2f5;">'
		+ N'<table width="100%" cellpadding="0" cellspacing="0"><tr><td align="center" style="padding:24px 12px;">'
		+ N'<table width="680" cellpadding="0" cellspacing="0" style="width:680px;background:#ffffff;font-family:Segoe UI,Arial,sans-serif;color:#1b2430;">'
		+ N'<tr><td style="background:#0f2744;padding:28px 32px;">'
		+ N'<div style="font-size:12px;letter-spacing:1.5px;color:#8fb4d6;">K.P. WOVEN</div>'
		+ N'<div style="font-size:26px;color:#ffffff;font-weight:600;padding-top:6px;">Roll stock as on ' + @todayTxt + N'</div>'
		+ N'<div style="font-size:14px;color:#c5d4e4;padding-top:8px;">Yesterday is ' + @ydayTxt + N'. The totals are below. Every roll is in the Excel file.</div>'
		+ N'<div style="font-size:14px;color:#ffffff;font-weight:600;padding-top:10px;">When a roll is laminated, the unlaminated roll is consumption and the laminated roll is production. A roll sent to the FIBC godown is consumed and becomes FIBC WIP.</div>'
		+ N'</td></tr>';

	SET @html = @html + N'<tr><td style="padding:22px 32px 8px;"><div style="font-size:18px;font-weight:600;color:#0f2744;">Stock</div>'
		+ N'<div style="font-size:13px;color:#5c6b7a;padding-top:4px;">Same rolls as the roll transfer screen, except Despatch: a roll stays there until it is invoiced. A roll sent to FIBC is no longer a roll. When a roll is laminated, the old roll is consumption and the new roll is production.</div></td></tr>'
		+ N'<tr><td style="padding:0 24px 8px;"><table width="100%" cellpadding="0" cellspacing="0" style="border-collapse:collapse;font-size:13px;">'
		+ N'<tr><th align="left" style="background:#0f2744;color:#fff;padding:10px 8px;">Company</th>'
		+ N'<th align="left" style="background:#0f2744;color:#fff;padding:10px 8px;">Godown</th>'
		+ N'<th align="right" style="background:#0f2744;color:#fff;padding:10px 8px;">Rolls</th>'
		+ N'<th align="right" style="background:#0f2744;color:#fff;padding:10px 8px;">Kg</th></tr>';

	DECLARE @co nvarchar(150), @gd nvarchar(80), @n int, @kg decimal(18,3), @short nvarchar(80);
	DECLARE sc CURSOR LOCAL FAST_FORWARD FOR
		SELECT CompanyName, ToGodown, COUNT(*), SUM(Kg)
		FROM dbo.KP_RollMailLine
		WHERE Kind = 'Stock'
		GROUP BY CompanyName, ToGodown
		ORDER BY CompanyName, ToGodown;
	OPEN sc;
	FETCH NEXT FROM sc INTO @co, @gd, @n, @kg;
	WHILE @@FETCH_STATUS = 0
	BEGIN
		SET @short = CASE
			WHEN @co LIKE N'%NANICHIRAI%' THEN N'K.P. Nanichirai'
			WHEN @co LIKE N'%UNIT-III%' THEN N'K.P. Unit III'
			WHEN @co LIKE N'%UNIT-II%' THEN N'K.P. Unit II'
			WHEN @co LIKE N'K.P.%' THEN N'K.P.' ELSE @co END;
		SET @html = @html + N'<tr><td style="padding:8px;border-bottom:1px solid #e6ebf0;">' + @short
			+ N'</td><td style="padding:8px;border-bottom:1px solid #e6ebf0;">' + ISNULL(@gd, N'')
			+ N'</td><td align="right" style="padding:8px;border-bottom:1px solid #e6ebf0;">' + FORMAT(@n, 'N0', 'en-US')
			+ N'</td><td align="right" style="padding:8px;border-bottom:1px solid #e6ebf0;">' + FORMAT(ISNULL(@kg, 0), 'N3', 'en-US') + N'</td></tr>';
		FETCH NEXT FROM sc INTO @co, @gd, @n, @kg;
	END
	CLOSE sc; DEALLOCATE sc;

	SELECT @n = COUNT(*), @kg = SUM(Kg) FROM dbo.KP_RollMailLine WHERE Kind = 'Stock';
	SET @html = @html + N'<tr><td style="background:#0f2744;color:#fff;font-weight:600;padding:8px;" colspan="2">Total</td>'
		+ N'<td align="right" style="background:#0f2744;color:#fff;font-weight:600;padding:8px;">' + FORMAT(ISNULL(@n, 0), 'N0', 'en-US')
		+ N'</td><td align="right" style="background:#0f2744;color:#fff;font-weight:600;padding:8px;">' + FORMAT(ISNULL(@kg, 0), 'N3', 'en-US') + N'</td></tr></table></td></tr>';

	SET @html = @html + N'<tr><td style="padding:22px 32px 8px;"><div style="font-size:18px;font-weight:600;color:#0f2744;">Yesterday</div>'
		+ N'<div style="font-size:13px;color:#5c6b7a;padding-top:4px;">' + @ydayTxt + N'. These totals match the Excel file.</div></td></tr>'
		+ N'<tr><td style="padding:0 24px 28px;"><table width="100%" cellpadding="0" cellspacing="0" style="border-collapse:collapse;font-size:13px;">'
		+ N'<tr><th align="left" style="background:#0f2744;color:#fff;padding:10px 8px;"> </th>'
		+ N'<th align="right" style="background:#0f2744;color:#fff;padding:10px 8px;">Rolls</th>'
		+ N'<th align="right" style="background:#0f2744;color:#fff;padding:10px 8px;">Kg</th></tr>';

	DECLARE @kind varchar(20);
	DECLARE kc CURSOR LOCAL FAST_FORWARD FOR
		SELECT KindName FROM (VALUES (2, 'Inward'), (3, 'Outward'), (4, 'Production'), (5, 'Consumption'), (6, 'Purchase'), (7, 'Sales')) v(SortKey, KindName) ORDER BY SortKey;
	OPEN kc;
	FETCH NEXT FROM kc INTO @kind;
	WHILE @@FETCH_STATUS = 0
	BEGIN
		SELECT @n = COUNT(*), @kg = SUM(Kg) FROM dbo.KP_RollMailLine WHERE Kind = @kind;
		SET @html = @html + N'<tr><td style="padding:8px;border-bottom:1px solid #e6ebf0;">' + @kind
			+ N'</td><td align="right" style="padding:8px;border-bottom:1px solid #e6ebf0;">' + FORMAT(ISNULL(@n, 0), 'N0', 'en-US')
			+ N'</td><td align="right" style="padding:8px;border-bottom:1px solid #e6ebf0;">' + FORMAT(ISNULL(@kg, 0), 'N3', 'en-US') + N'</td></tr>';
		FETCH NEXT FROM kc INTO @kind;
	END
	CLOSE kc; DEALLOCATE kc;
	SET @html = @html + N'</table></td></tr>'
		+ N'<tr><td style="background:#f7f9fb;padding:16px 32px;font-size:12px;color:#6b7785;">The Excel file lists every roll in the stock and every roll in yesterday''s inward, outward, production, consumption, purchase and sales.</td></tr>'
		+ N'</table></td></tr></table></body></html>';

	-- Aditya, 16 Dec 2026. The workbook is a real Excel file, built by
	-- C:\ProgramData\KP\SendKpRollMail.ps1. A query-result attachment put every
	-- field in one cell, so this procedure no longer attaches a query.
	DECLARE @subject nvarchar(200) = N'K.P. roll stock as on ' + FORMAT(@Today, 'dd-MM-yyyy');
	DECLARE @to nvarchar(400) = N'prakash@champalalgroup.com;anil@champalalgroup.com;ansh.golechha@gmail.com;manish@champalalgroup.com;erp@champalalgroup.com';
	DECLARE @cc nvarchar(300) = N'erp@champalalgroup.com';
	IF NULLIF(LTRIM(RTRIM(@OnlyTo)), N'') IS NOT NULL
	BEGIN
		SET @to = LTRIM(RTRIM(@OnlyTo));
		SET @cc = N'';
		SET @subject = N'TEST ' + @subject;
	END

	IF OBJECT_ID('dbo.KP_RollMailOut') IS NULL
		CREATE TABLE dbo.KP_RollMailOut (
			Subject nvarchar(200) NULL,
			Recipients nvarchar(300) NULL,
			CopyRecipients nvarchar(300) NULL,
			Body nvarchar(max) NULL
		);
	DELETE FROM dbo.KP_RollMailOut;
	INSERT INTO dbo.KP_RollMailOut (Subject, Recipients, CopyRecipients, Body)
	VALUES (@subject, @to, @cc, @html);

	IF @Send = 0
	BEGIN
		SELECT Kind, COUNT(*) AS Rolls, CAST(SUM(Kg) AS decimal(18,3)) AS Kg
		FROM dbo.KP_RollMailLine
		GROUP BY Kind
		ORDER BY MIN(Sort);
		RETURN;
	END

	CREATE TABLE #xp (line nvarchar(4000) NULL);
	INSERT INTO #xp
	EXEC xp_cmdshell 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "C:\ProgramData\KP\SendKpRollMail.ps1" -Prepared';

	IF NOT EXISTS (SELECT 1 FROM #xp WHERE line LIKE '%MAIL_OK%')
	BEGIN
		DECLARE @detail nvarchar(2000);
		SELECT @detail = (
			SELECT TOP 8 line + N' | '
			FROM #xp
			WHERE line IS NOT NULL
			FOR XML PATH(''), TYPE
		).value('.', 'nvarchar(2000)');
		RAISERROR('The K.P. roll workbook was not mailed. %s', 16, 1, @detail);
	END
END
