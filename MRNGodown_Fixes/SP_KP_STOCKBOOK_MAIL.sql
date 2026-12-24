-- Aditya, 15 Dec 2026.
-- Sends the K.P. stock mail at 10:00. Called by SQL Server Agent job "KP Stock Book 10 AM".
-- Stock and yesterday's movements come from SP_STOCKANALYSIS_RPT_ALL_BOOK.
-- Roll lines come from Vw_prod_LoomTransaferDatewise.
-- Stores and spares are not included. Does not change sp_stockmailauto.
-- @Send = 0 builds the mail and does not send it.
-- @OnlyTo, when set, sends only to that address. The 10:00 job does not pass it.

CREATE OR ALTER PROCEDURE dbo.SP_KP_STOCKBOOK_MAIL
	@Send bit = 1,
	@OnlyTo nvarchar(300) = NULL
AS
BEGIN
	SET NOCOUNT ON;

	DECLARE @Today date = CAST(GETDATE() AS date);
	DECLARE @Yday date = DATEADD(day, -1, @Today);
	DECLARE @co dbo.StringArray;

	INSERT INTO @co (StringValue) VALUES
		(N'K.P. WOVEN PRIVATE LIMITED'),
		(N'K.P. WOVEN PRIVATE LIMITED (UNIT-II)'),
		(N'K.P. WOVEN PRIVATE LIMITED (UNIT-II) NANICHIRAI'),
		(N'K.P. WOVEN PRIVATE LIMITED (UNIT-III)');

	CREATE TABLE #Stock (
		rn int IDENTITY(1,1) NOT NULL,
		CompanyName nvarchar(200) NULL,
		MainGroup nvarchar(100) NULL,
		SubGroupName nvarchar(200) NULL,
		ItemName nvarchar(500) NULL,
		ItemCode nvarchar(50) NULL,
		OpOwned nvarchar(50) NULL,
		OpJwOth nvarchar(50) NULL,
		OpJwOwn nvarchar(50) NULL,
		BranchIn nvarchar(50) NULL,
		Purchase nvarchar(50) NULL,
		WhIn nvarchar(50) NULL,
		XferIn nvarchar(50) NULL,
		RecdOwn nvarchar(50) NULL,
		RecdOth nvarchar(50) NULL,
		Sales nvarchar(50) NULL,
		BrSent nvarchar(50) NULL,
		XferOut nvarchar(50) NULL,
		SentOwn nvarchar(50) NULL,
		RetOth nvarchar(50) NULL,
		Prod nvarchar(50) NULL,
		Cons nvarchar(50) NULL,
		ProdAt nvarchar(50) NULL,
		ConsAt nvarchar(50) NULL,
		Pord nvarchar(50) NULL,
		ConsOf nvarchar(50) NULL,
		Adj nvarchar(50) NULL,
		NetProd nvarchar(50) NULL,
		NetCons nvarchar(50) NULL,
		CloseKg nvarchar(50) NULL,
		ClJwOth nvarchar(50) NULL,
		ClJwOwn nvarchar(50) NULL
	);

	INSERT INTO #Stock (
		CompanyName, MainGroup, SubGroupName, ItemName, ItemCode,
		OpOwned, OpJwOth, OpJwOwn, BranchIn, Purchase, WhIn, XferIn, RecdOwn, RecdOth, Sales, BrSent, XferOut,
		SentOwn, RetOth, Prod, Cons, ProdAt, ConsAt, Pord, ConsOf, Adj, NetProd, NetCons,
		CloseKg, ClJwOth, ClJwOwn)
	EXEC dbo.SP_STOCKANALYSIS_RPT_ALL_BOOK
		@companyname = @co, @DATEFROM = @Today, @DATEto = @Today, @RptType = 1, @SkipReady = 1;

	CREATE TABLE #Move (
		rn int IDENTITY(1,1) NOT NULL,
		CompanyName nvarchar(200) NULL,
		MainGroup nvarchar(100) NULL,
		SubGroupName nvarchar(200) NULL,
		ItemName nvarchar(500) NULL,
		ItemCode nvarchar(50) NULL,
		OpOwned nvarchar(50) NULL,
		OpJwOth nvarchar(50) NULL,
		OpJwOwn nvarchar(50) NULL,
		BranchIn nvarchar(50) NULL,
		Purchase nvarchar(50) NULL,
		WhIn nvarchar(50) NULL,
		XferIn nvarchar(50) NULL,
		RecdOwn nvarchar(50) NULL,
		RecdOth nvarchar(50) NULL,
		Sales nvarchar(50) NULL,
		BrSent nvarchar(50) NULL,
		XferOut nvarchar(50) NULL,
		SentOwn nvarchar(50) NULL,
		RetOth nvarchar(50) NULL,
		Prod nvarchar(50) NULL,
		Cons nvarchar(50) NULL,
		ProdAt nvarchar(50) NULL,
		ConsAt nvarchar(50) NULL,
		Pord nvarchar(50) NULL,
		ConsOf nvarchar(50) NULL,
		Adj nvarchar(50) NULL,
		NetProd nvarchar(50) NULL,
		NetCons nvarchar(50) NULL,
		CloseKg nvarchar(50) NULL,
		ClJwOth nvarchar(50) NULL,
		ClJwOwn nvarchar(50) NULL
	);

	INSERT INTO #Move (
		CompanyName, MainGroup, SubGroupName, ItemName, ItemCode,
		OpOwned, OpJwOth, OpJwOwn, BranchIn, Purchase, WhIn, XferIn, RecdOwn, RecdOth, Sales, BrSent, XferOut,
		SentOwn, RetOth, Prod, Cons, ProdAt, ConsAt, Pord, ConsOf, Adj, NetProd, NetCons,
		CloseKg, ClJwOth, ClJwOwn)
	EXEC dbo.SP_STOCKANALYSIS_RPT_ALL_BOOK
		@companyname = @co, @DATEFROM = @Yday, @DATEto = @Yday, @RptType = 1, @SkipReady = 1;

	CREATE TABLE #Roll (
		rn int IDENTITY(1,1) NOT NULL,
		Movement nvarchar(80) NULL,
		RollNo nvarchar(80) NULL,
		Quality nvarchar(300) NULL,
		FromGodown nvarchar(150) NULL,
		ToGodown nvarchar(150) NULL,
		Kg decimal(18,3) NULL,
		Metre decimal(18,1) NULL,
		RollType nvarchar(80) NULL,
		Companyname nvarchar(200) NULL
	);

	INSERT INTO #Roll (Movement, RollNo, Quality, FromGodown, ToGodown, Kg, Metre, RollType, Companyname)
	SELECT
		CASE
			WHEN vToGodown = 'Roll Material Godown' AND vFromGodown IN ('Loom Godown', 'NeedleLoom Godown') THEN 'Production inward'
			WHEN vToGodown = 'Despatch Godown' THEN 'Outward to Despatch'
			WHEN vToGodown IN ('FIBC Bag Godown', 'Small Bag Godown') THEN 'Issued to bag godown'
			WHEN ISNULL(vFromGodown, '') = ISNULL(vToGodown, '') THEN 'Within godown'
			ELSE 'Godown transfer'
		END,
		RollNo,
		REPLACE(REPLACE(ISNULL(Quality, ''), CHAR(13), ' '), CHAR(10), ' '),
		vFromGodown, vToGodown,
		CAST(ISNULL(NetWt, 0) AS decimal(18,3)),
		CAST(ISNULL(Metre, 0) AS decimal(18,1)),
		ISNULL(RollType, ''),
		Companyname
	FROM Vw_prod_LoomTransaferDatewise WITH (NOLOCK)
	WHERE TransferDate >= @Yday AND TransferDate < DATEADD(day, 1, @Yday)
	  AND Companyname IN (SELECT StringValue FROM @co)
	ORDER BY Companyname, 1, RollNo;

	DECLARE @close decimal(18,3), @purchase decimal(18,3), @inward decimal(18,3);
	DECLARE @prod decimal(18,3), @cons decimal(18,3), @sales decimal(18,3);
	DECLARE @branch bit, @adj bit;

	SELECT @close = TRY_CONVERT(decimal(18,3), CloseKg) FROM #Stock WHERE LTRIM(CompanyName) LIKE 'Total%';
	SELECT
		@purchase = TRY_CONVERT(decimal(18,3), Purchase),
		@inward = TRY_CONVERT(decimal(18,3), WhIn),
		@prod = TRY_CONVERT(decimal(18,3), Prod),
		@cons = TRY_CONVERT(decimal(18,3), Cons),
		@sales = TRY_CONVERT(decimal(18,3), Sales)
	FROM #Move WHERE LTRIM(CompanyName) LIKE 'Total%';

	SET @close = ISNULL(@close, 0);
	SET @purchase = ISNULL(@purchase, 0);
	SET @inward = ISNULL(@inward, 0);
	SET @prod = ISNULL(@prod, 0);
	SET @cons = ISNULL(@cons, 0);
	SET @sales = ISNULL(@sales, 0);

	IF EXISTS (SELECT 1 FROM #Move WHERE LTRIM(CompanyName) NOT LIKE 'Total%' AND (ABS(ISNULL(TRY_CONVERT(decimal(18,3), BranchIn), 0)) > 0.0005 OR ABS(ISNULL(TRY_CONVERT(decimal(18,3), BrSent), 0)) > 0.0005))
		SET @branch = 1; ELSE SET @branch = 0;
	IF EXISTS (SELECT 1 FROM #Move WHERE LTRIM(CompanyName) NOT LIKE 'Total%' AND ABS(ISNULL(TRY_CONVERT(decimal(18,3), Adj), 0)) > 0.0005)
		SET @adj = 1; ELSE SET @adj = 0;

	DECLARE @html nvarchar(max) = N'';
	DECLARE @todayTxt nvarchar(30) = FORMAT(@Today, 'dd MMM yyyy', 'en-US');
	DECLARE @ydayTxt nvarchar(30) = FORMAT(@Yday, 'dd MMM yyyy', 'en-US');

	SET @html = N'<html><body style="margin:0;padding:0;background:#eef2f5;">'
		+ N'<table width="100%" cellpadding="0" cellspacing="0" style="background:#eef2f5;"><tr><td align="center" style="padding:24px 12px;">'
		+ N'<table width="680" cellpadding="0" cellspacing="0" style="width:680px;max-width:680px;background:#ffffff;border-collapse:collapse;font-family:Segoe UI,Arial,sans-serif;color:#1b2430;">'
		+ N'<tr><td style="background:#0f2744;padding:28px 32px;">'
		+ N'<div style="font-size:12px;letter-spacing:1.5px;color:#8fb4d6;text-transform:uppercase;">K.P. Woven</div>'
		+ N'<div style="font-size:26px;line-height:32px;color:#ffffff;font-weight:600;padding-top:6px;">Stock as on ' + @todayTxt + N'</div>'
		+ N'<div style="font-size:14px;color:#c5d4e4;padding-top:8px;">Movements are for ' + @ydayTxt + N'. Figures are kilograms from the stock book. Job-work columns are not added into factory stock.</div>'
		+ N'<div style="font-size:14px;color:#ffffff;font-weight:600;padding-top:10px;">Stores and spares are not in this report. Only RM, semi-finished, finished goods and RM consumables are shown.</div>'
		+ N'</td></tr><tr><td style="padding:20px 24px 8px 24px;"><table width="100%" cellpadding="0" cellspacing="0">';

	DECLARE @cards TABLE (n int, label nvarchar(40), value decimal(18,3), color nvarchar(20));
	INSERT INTO @cards VALUES
		(1, N'Stock now', @close, N'#0f2744'),
		(2, N'Purchase', @purchase, N'#1f7a4d'),
		(3, N'Inward', @inward, N'#1d6f8a'),
		(4, N'Production', @prod, N'#3d6b3a'),
		(5, N'Consumption', @cons, N'#8a5a12'),
		(6, N'Sales', @sales, N'#8b3a3a');

	DECLARE @n int, @label nvarchar(40), @value decimal(18,3), @color nvarchar(20), @pair int;
	DECLARE cardc CURSOR LOCAL FAST_FORWARD FOR SELECT n, label, value, color FROM @cards ORDER BY n;
	OPEN cardc;
	FETCH NEXT FROM cardc INTO @n, @label, @value, @color;
	SET @pair = 0;
	WHILE @@FETCH_STATUS = 0
	BEGIN
		IF @pair % 2 = 0 SET @html = @html + N'<tr>';
		SET @html = @html
			+ N'<td width="50%" style="padding:6px;vertical-align:top;"><table width="100%" cellpadding="0" cellspacing="0"><tr><td style="background:#f7f9fb;border-top:3px solid '
			+ @color + N';padding:14px 12px;"><div style="font-size:11px;letter-spacing:0.6px;text-transform:uppercase;color:#6b7785;">'
			+ @label + N'</div><div style="font-size:20px;font-weight:600;color:#1b2430;padding-top:4px;">'
			+ FORMAT(@value, 'N3', 'en-US') + N'</div></td></tr></table></td>';
		IF @pair % 2 = 1 SET @html = @html + N'</tr>';
		SET @pair = @pair + 1;
		FETCH NEXT FROM cardc INTO @n, @label, @value, @color;
	END
	CLOSE cardc; DEALLOCATE cardc;
	SET @html = @html + N'</table></td></tr>';

	SET @html = @html
		+ N'<tr><td style="padding:22px 32px 8px 32px;"><div style="font-size:18px;font-weight:600;color:#0f2744;">Stock on hand</div>'
		+ N'<div style="font-size:13px;color:#5c6b7a;padding-top:4px;">Item closing for the K.P. companies. Store and Store Department are excluded.</div></td></tr>'
		+ N'<tr><td style="padding:0 24px 8px 24px;"><table width="100%" cellpadding="0" cellspacing="0" style="border-collapse:collapse;font-size:13px;">'
		+ N'<tr><th align="left" style="background:#0f2744;color:#ffffff;font-size:12px;padding:10px 8px;">Company</th>'
		+ N'<th align="left" style="background:#0f2744;color:#ffffff;font-size:12px;padding:10px 8px;">Group</th>'
		+ N'<th align="left" style="background:#0f2744;color:#ffffff;font-size:12px;padding:10px 8px;">Item</th>'
		+ N'<th align="right" style="background:#0f2744;color:#ffffff;font-size:12px;padding:10px 8px;">Closing kg</th></tr>';

	DECLARE @company nvarchar(200), @group nvarchar(200), @item nvarchar(500), @kgTxt nvarchar(50), @kg decimal(18,3);
	DECLARE @lastCo nvarchar(200) = N'', @coSum decimal(18,3) = 0, @sumKg decimal(18,3) = 0, @rows int = 0;
	DECLARE @short nvarchar(80), @enc nvarchar(500);
	DECLARE sc CURSOR LOCAL FAST_FORWARD FOR
		SELECT CompanyName, SubGroupName, ItemName, CloseKg
		FROM #Stock
		WHERE LTRIM(CompanyName) NOT LIKE 'Total%'
		  AND ABS(ISNULL(TRY_CONVERT(decimal(18,3), CloseKg), 0)) > 0.0005
		ORDER BY rn;
	OPEN sc;
	FETCH NEXT FROM sc INTO @company, @group, @item, @kgTxt;
	WHILE @@FETCH_STATUS = 0
	BEGIN
		SET @kg = ISNULL(TRY_CONVERT(decimal(18,3), @kgTxt), 0);
		IF @lastCo <> N'' AND @lastCo <> @company
		BEGIN
			SET @short = CASE
				WHEN @lastCo LIKE N'%NANICHIRAI%' THEN N'K.P. Nanichirai'
				WHEN @lastCo LIKE N'%UNIT-III%' THEN N'K.P. Unit III'
				WHEN @lastCo LIKE N'%UNIT-II%' THEN N'K.P. Unit II'
				WHEN @lastCo LIKE N'K.P.%' THEN N'K.P.' ELSE @lastCo END;
			SET @html = @html + N'<tr><td colspan="3" style="background:#e7eef6;padding:8px;font-weight:600;color:#0f2744;">'
				+ @short + N'</td><td align="right" style="background:#e7eef6;padding:8px;font-weight:600;color:#0f2744;">'
				+ FORMAT(@coSum, 'N3', 'en-US') + N'</td></tr>';
			SET @coSum = 0;
		END
		SET @lastCo = @company;
		SET @coSum = @coSum + @kg;
		SET @sumKg = @sumKg + @kg;
		SET @rows = @rows + 1;
		SET @short = CASE
			WHEN @company LIKE N'%NANICHIRAI%' THEN N'K.P. Nanichirai'
			WHEN @company LIKE N'%UNIT-III%' THEN N'K.P. Unit III'
			WHEN @company LIKE N'%UNIT-II%' THEN N'K.P. Unit II'
			WHEN @company LIKE N'K.P.%' THEN N'K.P.' ELSE @company END;
		SET @enc = REPLACE(REPLACE(REPLACE(ISNULL(@item, N''), N'&', N'&amp;'), N'<', N'&lt;'), N'>', N'&gt;');
		SET @html = @html + N'<tr><td style="padding:8px;border-bottom:1px solid #e6ebf0;">' + @short
			+ N'</td><td style="padding:8px;border-bottom:1px solid #e6ebf0;">' + REPLACE(REPLACE(REPLACE(ISNULL(@group, N''), N'&', N'&amp;'), N'<', N'&lt;'), N'>', N'&gt;')
			+ N'</td><td style="padding:8px;border-bottom:1px solid #e6ebf0;">' + @enc
			+ N'</td><td align="right" style="padding:8px;border-bottom:1px solid #e6ebf0;">' + FORMAT(@kg, 'N3', 'en-US') + N'</td></tr>';
		FETCH NEXT FROM sc INTO @company, @group, @item, @kgTxt;
	END
	CLOSE sc; DEALLOCATE sc;
	IF @lastCo <> N''
	BEGIN
		SET @short = CASE
			WHEN @lastCo LIKE N'%NANICHIRAI%' THEN N'K.P. Nanichirai'
			WHEN @lastCo LIKE N'%UNIT-III%' THEN N'K.P. Unit III'
			WHEN @lastCo LIKE N'%UNIT-II%' THEN N'K.P. Unit II'
			WHEN @lastCo LIKE N'K.P.%' THEN N'K.P.' ELSE @lastCo END;
		SET @html = @html + N'<tr><td colspan="3" style="background:#e7eef6;padding:8px;font-weight:600;color:#0f2744;">'
			+ @short + N'</td><td align="right" style="background:#e7eef6;padding:8px;font-weight:600;color:#0f2744;">'
			+ FORMAT(@coSum, 'N3', 'en-US') + N'</td></tr>';
	END
	SET @html = @html + N'<tr><td style="background:#0f2744;color:#ffffff;font-weight:600;padding:8px;">Total  '
		+ CONVERT(nvarchar(20), @rows) + N' items</td><td style="background:#0f2744;"></td><td style="background:#0f2744;"></td>'
		+ N'<td align="right" style="background:#0f2744;color:#ffffff;font-weight:600;padding:8px;">' + FORMAT(@sumKg, 'N3', 'en-US') + N'</td></tr></table></td></tr>';

	SET @html = @html
		+ N'<tr><td style="padding:22px 32px 8px 32px;"><div style="font-size:18px;font-weight:600;color:#0f2744;">Yesterday by item</div>'
		+ N'<div style="font-size:13px;color:#5c6b7a;padding-top:4px;">Purchase, inward, production, consumption and sales. A blank cell is zero.</div></td></tr>'
		+ N'<tr><td style="padding:0 24px 8px 24px;"><table width="100%" cellpadding="0" cellspacing="0" style="border-collapse:collapse;font-size:13px;"><tr>'
		+ N'<th align="left" style="background:#0f2744;color:#ffffff;font-size:12px;padding:10px 8px;">Company</th>'
		+ N'<th align="left" style="background:#0f2744;color:#ffffff;font-size:12px;padding:10px 8px;">Item</th>'
		+ N'<th align="right" style="background:#0f2744;color:#ffffff;font-size:12px;padding:10px 8px;">Purchase</th>'
		+ N'<th align="right" style="background:#0f2744;color:#ffffff;font-size:12px;padding:10px 8px;">Inward</th>'
		+ N'<th align="right" style="background:#0f2744;color:#ffffff;font-size:12px;padding:10px 8px;">Production</th>'
		+ N'<th align="right" style="background:#0f2744;color:#ffffff;font-size:12px;padding:10px 8px;">Consumption</th>'
		+ N'<th align="right" style="background:#0f2744;color:#ffffff;font-size:12px;padding:10px 8px;">Sales</th>';
	IF @branch = 1
		SET @html = @html + N'<th align="right" style="background:#0f2744;color:#ffffff;font-size:12px;padding:10px 8px;">Branch in</th><th align="right" style="background:#0f2744;color:#ffffff;font-size:12px;padding:10px 8px;">Branch out</th>';
	IF @adj = 1
		SET @html = @html + N'<th align="right" style="background:#0f2744;color:#ffffff;font-size:12px;padding:10px 8px;">Adjustment</th>';
	SET @html = @html + N'</tr>';

	DECLARE @p nvarchar(50), @inn nvarchar(50), @pr nvarchar(50), @c nvarchar(50), @s nvarchar(50), @bi nvarchar(50), @bo nvarchar(50), @a nvarchar(50);
	DECLARE @pd decimal(18,3), @id decimal(18,3), @prd decimal(18,3), @cd decimal(18,3), @sd decimal(18,3), @bid decimal(18,3), @bod decimal(18,3), @ad decimal(18,3);
	DECLARE mc CURSOR LOCAL FAST_FORWARD FOR
		SELECT CompanyName, ItemName, Purchase, WhIn, Prod, Cons, Sales, BranchIn, BrSent, Adj
		FROM #Move
		WHERE LTRIM(CompanyName) NOT LIKE 'Total%'
		ORDER BY rn;
	OPEN mc;
	FETCH NEXT FROM mc INTO @company, @item, @p, @inn, @pr, @c, @s, @bi, @bo, @a;
	WHILE @@FETCH_STATUS = 0
	BEGIN
		SET @pd = ISNULL(TRY_CONVERT(decimal(18,3), @p), 0);
		SET @id = ISNULL(TRY_CONVERT(decimal(18,3), @inn), 0);
		SET @prd = ISNULL(TRY_CONVERT(decimal(18,3), @pr), 0);
		SET @cd = ISNULL(TRY_CONVERT(decimal(18,3), @c), 0);
		SET @sd = ISNULL(TRY_CONVERT(decimal(18,3), @s), 0);
		SET @bid = ISNULL(TRY_CONVERT(decimal(18,3), @bi), 0);
		SET @bod = ISNULL(TRY_CONVERT(decimal(18,3), @bo), 0);
		SET @ad = ISNULL(TRY_CONVERT(decimal(18,3), @a), 0);
		IF ABS(@pd) > 0.0005 OR ABS(@id) > 0.0005 OR ABS(@prd) > 0.0005 OR ABS(@cd) > 0.0005 OR ABS(@sd) > 0.0005 OR ABS(@bid) > 0.0005 OR ABS(@bod) > 0.0005 OR ABS(@ad) > 0.0005
		BEGIN
			SET @short = CASE
				WHEN @company LIKE N'%NANICHIRAI%' THEN N'K.P. Nanichirai'
				WHEN @company LIKE N'%UNIT-III%' THEN N'K.P. Unit III'
				WHEN @company LIKE N'%UNIT-II%' THEN N'K.P. Unit II'
				WHEN @company LIKE N'K.P.%' THEN N'K.P.' ELSE @company END;
			SET @enc = REPLACE(REPLACE(REPLACE(ISNULL(@item, N''), N'&', N'&amp;'), N'<', N'&lt;'), N'>', N'&gt;');
			SET @html = @html + N'<tr><td style="padding:8px;border-bottom:1px solid #e6ebf0;">' + @short
				+ N'</td><td style="padding:8px;border-bottom:1px solid #e6ebf0;">' + @enc
				+ N'</td><td align="right" style="padding:8px;border-bottom:1px solid #e6ebf0;">' + CASE WHEN ABS(@pd) > 0.0005 THEN FORMAT(@pd, 'N3', 'en-US') ELSE N'' END
				+ N'</td><td align="right" style="padding:8px;border-bottom:1px solid #e6ebf0;">' + CASE WHEN ABS(@id) > 0.0005 THEN FORMAT(@id, 'N3', 'en-US') ELSE N'' END
				+ N'</td><td align="right" style="padding:8px;border-bottom:1px solid #e6ebf0;">' + CASE WHEN ABS(@prd) > 0.0005 THEN FORMAT(@prd, 'N3', 'en-US') ELSE N'' END
				+ N'</td><td align="right" style="padding:8px;border-bottom:1px solid #e6ebf0;">' + CASE WHEN ABS(@cd) > 0.0005 THEN FORMAT(@cd, 'N3', 'en-US') ELSE N'' END
				+ N'</td><td align="right" style="padding:8px;border-bottom:1px solid #e6ebf0;">' + CASE WHEN ABS(@sd) > 0.0005 THEN FORMAT(@sd, 'N3', 'en-US') ELSE N'' END + N'</td>';
			IF @branch = 1
				SET @html = @html
					+ N'<td align="right" style="padding:8px;border-bottom:1px solid #e6ebf0;">' + CASE WHEN ABS(@bid) > 0.0005 THEN FORMAT(@bid, 'N3', 'en-US') ELSE N'' END
					+ N'</td><td align="right" style="padding:8px;border-bottom:1px solid #e6ebf0;">' + CASE WHEN ABS(@bod) > 0.0005 THEN FORMAT(@bod, 'N3', 'en-US') ELSE N'' END + N'</td>';
			IF @adj = 1
				SET @html = @html + N'<td align="right" style="padding:8px;border-bottom:1px solid #e6ebf0;">' + CASE WHEN ABS(@ad) > 0.0005 THEN FORMAT(@ad, 'N3', 'en-US') ELSE N'' END + N'</td>';
			SET @html = @html + N'</tr>';
		END
		FETCH NEXT FROM mc INTO @company, @item, @p, @inn, @pr, @c, @s, @bi, @bo, @a;
	END
	CLOSE mc; DEALLOCATE mc;
	SET @html = @html + N'</table></td></tr>';

	SET @html = @html
		+ N'<tr><td style="padding:22px 32px 8px 32px;"><div style="font-size:18px;font-weight:600;color:#0f2744;">Roll movements</div>'
		+ N'<div style="font-size:13px;color:#5c6b7a;padding-top:4px;">Every roll that changed godown yesterday, with its weight.</div></td></tr>'
		+ N'<tr><td style="padding:0 24px 28px 24px;"><table width="100%" cellpadding="0" cellspacing="0" style="border-collapse:collapse;font-size:13px;"><tr>'
		+ N'<th align="left" style="background:#0f2744;color:#ffffff;font-size:12px;padding:10px 8px;">Movement</th>'
		+ N'<th align="left" style="background:#0f2744;color:#ffffff;font-size:12px;padding:10px 8px;">Roll</th>'
		+ N'<th align="left" style="background:#0f2744;color:#ffffff;font-size:12px;padding:10px 8px;">Quality</th>'
		+ N'<th align="left" style="background:#0f2744;color:#ffffff;font-size:12px;padding:10px 8px;">From</th>'
		+ N'<th align="left" style="background:#0f2744;color:#ffffff;font-size:12px;padding:10px 8px;">To</th>'
		+ N'<th align="right" style="background:#0f2744;color:#ffffff;font-size:12px;padding:10px 8px;">Kg</th>'
		+ N'<th align="right" style="background:#0f2744;color:#ffffff;font-size:12px;padding:10px 8px;">Metre</th></tr>';

	DECLARE @move nvarchar(80) = N'', @lastMove nvarchar(80) = N'', @roll nvarchar(80), @qual nvarchar(300), @frm nvarchar(150), @too nvarchar(150), @metre decimal(18,1);
	DECLARE @rollKg decimal(18,3) = 0, @rollN int = 0;
	DECLARE rc CURSOR LOCAL FAST_FORWARD FOR
		SELECT Movement, RollNo, Quality, FromGodown, ToGodown, Kg, Metre FROM #Roll ORDER BY rn;
	OPEN rc;
	FETCH NEXT FROM rc INTO @move, @roll, @qual, @frm, @too, @kg, @metre;
	WHILE @@FETCH_STATUS = 0
	BEGIN
		IF @move <> @lastMove
		BEGIN
			SET @html = @html + N'<tr><td colspan="7" style="background:#e7eef6;padding:8px 10px;font-size:12px;font-weight:600;color:#0f2744;">'
				+ REPLACE(REPLACE(REPLACE(@move, N'&', N'&amp;'), N'<', N'&lt;'), N'>', N'&gt;') + N'</td></tr>';
			SET @lastMove = @move;
		END
		SET @rollKg = @rollKg + ISNULL(@kg, 0);
		SET @rollN = @rollN + 1;
		SET @html = @html + N'<tr><td style="padding:8px;border-bottom:1px solid #e6ebf0;">' + REPLACE(REPLACE(REPLACE(ISNULL(@move, N''), N'&', N'&amp;'), N'<', N'&lt;'), N'>', N'&gt;')
			+ N'</td><td style="padding:8px;border-bottom:1px solid #e6ebf0;">' + REPLACE(REPLACE(REPLACE(ISNULL(@roll, N''), N'&', N'&amp;'), N'<', N'&lt;'), N'>', N'&gt;')
			+ N'</td><td style="padding:8px;border-bottom:1px solid #e6ebf0;">' + REPLACE(REPLACE(REPLACE(ISNULL(@qual, N''), N'&', N'&amp;'), N'<', N'&lt;'), N'>', N'&gt;')
			+ N'</td><td style="padding:8px;border-bottom:1px solid #e6ebf0;">' + REPLACE(REPLACE(REPLACE(ISNULL(@frm, N''), N'&', N'&amp;'), N'<', N'&lt;'), N'>', N'&gt;')
			+ N'</td><td style="padding:8px;border-bottom:1px solid #e6ebf0;">' + REPLACE(REPLACE(REPLACE(ISNULL(@too, N''), N'&', N'&amp;'), N'<', N'&lt;'), N'>', N'&gt;')
			+ N'</td><td align="right" style="padding:8px;border-bottom:1px solid #e6ebf0;">' + FORMAT(ISNULL(@kg, 0), 'N3', 'en-US')
			+ N'</td><td align="right" style="padding:8px;border-bottom:1px solid #e6ebf0;">' + FORMAT(ISNULL(@metre, 0), 'N1', 'en-US') + N'</td></tr>';
		FETCH NEXT FROM rc INTO @move, @roll, @qual, @frm, @too, @kg, @metre;
	END
	CLOSE rc; DEALLOCATE rc;
	SET @html = @html + N'<tr><td style="background:#0f2744;color:#ffffff;font-weight:600;padding:8px;">Rolls  '
		+ CONVERT(nvarchar(20), @rollN) + N'</td><td style="background:#0f2744;"></td><td style="background:#0f2744;"></td><td style="background:#0f2744;"></td><td style="background:#0f2744;"></td>'
		+ N'<td align="right" style="background:#0f2744;color:#ffffff;font-weight:600;padding:8px;">' + FORMAT(@rollKg, 'N3', 'en-US')
		+ N'</td><td style="background:#0f2744;"></td></tr></table></td></tr>'
		+ N'<tr><td style="background:#f7f9fb;padding:16px 32px;font-size:12px;color:#6b7785;">Sent at 10:00 from the stock book. Closing is factory-owned stock as on this morning. Stores and spares are not included.</td></tr>'
		+ N'</table></td></tr></table></body></html>';

	IF @Send = 0
	BEGIN
		SELECT @rows AS StockItems, @rollN AS Rolls, @close AS ClosingKg, LEN(@html) AS HtmlChars;
		RETURN;
	END

	DECLARE @subject nvarchar(200) = N'K.P. stock as on ' + FORMAT(@Today, 'dd-MM-yyyy');
	DECLARE @to nvarchar(300) = N'prakash@champalalgroup.com;anil@champalalgroup.com;ansh.golechha@gmail.com;manish@champalalgroup.com';
	DECLARE @cc nvarchar(300) = N'erp@champalalgroup.com';
	IF NULLIF(LTRIM(RTRIM(@OnlyTo)), N'') IS NOT NULL
	BEGIN
		SET @to = LTRIM(RTRIM(@OnlyTo));
		SET @cc = N'';
		SET @subject = N'TEST ' + @subject;
	END
	EXEC msdb.dbo.sp_send_dbmail
		@profile_name = N'ERP',
		@recipients = @to,
		@copy_recipients = @cc,
		@subject = @subject,
		@body = @html,
		@body_format = N'HTML';
END
