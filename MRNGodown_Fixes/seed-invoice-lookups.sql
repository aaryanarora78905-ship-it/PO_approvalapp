-- SQLTEST only. Lookups the domestic invoice screen reads, plus the roll packing-list views.
USE MaterialProcessing;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.yearmaster WHERE Yr = '26-27')
    INSERT INTO dbo.yearmaster (Yr, srno, fromdate, todate)
    VALUES ('26-27', 1, '2026-04-01', '2027-03-31');

IF NOT EXISTS (SELECT 1 FROM dbo.PaymentTermsMaster WHERE Type = 'Sales' AND PaymentTermName = '30 days')
    INSERT INTO dbo.PaymentTermsMaster (PaymentTermName, IsDelFlag, Type)
    VALUES ('30 days', 0, 'Sales');

IF NOT EXISTS (SELECT 1 FROM dbo.Unit WHERE UnitName = 'KGS')
    INSERT INTO dbo.Unit (SrNo, UnitName) VALUES (1, 'KGS');
IF NOT EXISTS (SELECT 1 FROM dbo.Unit WHERE UnitName = 'NOS')
    INSERT INTO dbo.Unit (SrNo, UnitName) VALUES (2, 'NOS');

IF NOT EXISTS (SELECT 1 FROM dbo.ItemCodes WHERE ItemCode = 'WIPTEST01L')
    INSERT INTO dbo.ItemCodes (ItemCode, ItemName, GroupName, Deptt, isfreeze, fromdate)
    VALUES ('WIPTEST01L', 'Test laminated fabric', 'Fabric', 'SF', 'no', '2020-01-01');
IF NOT EXISTS (SELECT 1 FROM dbo.ItemCodes WHERE ItemCode = 'WIPTEST01')
    INSERT INTO dbo.ItemCodes (ItemCode, ItemName, GroupName, Deptt, isfreeze, fromdate)
    VALUES ('WIPTEST01', 'Test PP fabric', 'Fabric', 'SF', 'no', '2020-01-01');
IF NOT EXISTS (SELECT 1 FROM dbo.ItemCodes WHERE ItemCode = 'WIPTEST02')
    INSERT INTO dbo.ItemCodes (ItemCode, ItemName, GroupName, Deptt, isfreeze, fromdate)
    VALUES ('WIPTEST02', 'Test needle loom fabric', 'Fabric', 'SF', 'no', '2020-01-01');
IF NOT EXISTS (SELECT 1 FROM dbo.ItemCodes WHERE ItemCode = 'FIBCTEST01')
    INSERT INTO dbo.ItemCodes (ItemCode, ItemName, GroupName, Deptt, isfreeze, fromdate)
    VALUES ('FIBCTEST01', 'Test FIBC bag', 'Bag', 'FG', 'no', '2020-01-01');
IF NOT EXISTS (SELECT 1 FROM dbo.ItemCodes WHERE ItemCode = 'SMTEST01')
    INSERT INTO dbo.ItemCodes (ItemCode, ItemName, GroupName, Deptt, isfreeze, fromdate)
    VALUES ('SMTEST01', 'Test small bag', 'Bag', 'FG', 'no', '2020-01-01');

IF NOT EXISTS (SELECT 1 FROM dbo.ItemGroup WHERE Depttname = 'SF' AND GroupName = 'Fabric')
    INSERT INTO dbo.ItemGroup (SrNo, Depttname, GroupName) VALUES (1, 'SF', 'Fabric');
IF NOT EXISTS (SELECT 1 FROM dbo.ItemGroup WHERE Depttname = 'FG' AND GroupName = 'Bag')
    INSERT INTO dbo.ItemGroup (SrNo, Depttname, GroupName) VALUES (2, 'FG', 'Bag');
IF NOT EXISTS (SELECT 1 FROM dbo.SubGroupMaster WHERE DepartmentName = 'SF' AND GroupName = 'Fabric' AND SubGroupName = 'Laminated')
    INSERT INTO dbo.SubGroupMaster (SrNo, DepartmentName, GroupName, SubGroupName) VALUES (1, 'SF', 'Fabric', 'Laminated');

GO

CREATE OR ALTER VIEW dbo.vw_PackingListAll_dtl AS
SELECT PACKINGLISTNO, Itemcode, Netwt FROM dbo.TestPackingListLine
UNION ALL
SELECT PACKINGLISTNO, FGItemCode, CAST(NetWt AS decimal(18, 3))
FROM dbo.MISRollforDespatch
WHERE ISNULL(PACKINGLISTNO, '') <> '' AND ISNULL(FGItemCode, '') <> '';
GO

CREATE OR ALTER VIEW dbo.vw_PackingListAll_Pending AS
SELECT d.Companyname AS companyname,
       d.PACKINGLISTNO,
       d.Invno AS invno,
       d.Partyname AS PartyName,
       d.sysdate AS despatchdate,
       CAST(SUM(d.NetWt) AS decimal(18, 3)) AS Netwt
FROM dbo.MISRollforDespatch d
WHERE ISNULL(d.PACKINGLISTNO, '') <> ''
  AND NOT EXISTS (
        SELECT 1 FROM Despatch.dbo.MappPackingList m
        WHERE m.CompanyName = d.Companyname
          AND m.PackingListNo = d.PACKINGLISTNO)
GROUP BY d.Companyname, d.PACKINGLISTNO, d.Invno, d.Partyname, d.sysdate
UNION ALL
SELECT f.CompanyName,
       f.PACKINGLISTNO,
       f.InvNo,
       f.PartyName,
       MIN(f.sysdate),
       CAST(SUM(f.Wt) AS decimal(18, 3))
FROM dbo.FIBCDespatch f
WHERE ISNULL(f.PACKINGLISTNO, '') <> ''
  AND NOT EXISTS (
        SELECT 1 FROM Despatch.dbo.MappPackingList m
        WHERE m.CompanyName = f.CompanyName
          AND m.PackingListNo = f.PACKINGLISTNO)
GROUP BY f.CompanyName, f.PACKINGLISTNO, f.InvNo, f.PartyName;
GO

CREATE OR ALTER VIEW dbo.vw_PackingListAll_Pending_dtl AS
SELECT PACKINGLISTNO, Itemcode, Netwt
FROM dbo.vw_PackingListAll_dtl
WHERE PACKINGLISTNO IN (SELECT PACKINGLISTNO FROM dbo.vw_PackingListAll_Pending);
GO

USE Despatch;
GO

UPDATE dbo.FactoryInfo SET IsMappPackingList = 1 WHERE name = 'ZZ TEST WOVEN PVT LTD';

IF NOT EXISTS (SELECT 1 FROM dbo.StateMaster WHERE StateName = 'Gujarat')
    INSERT INTO dbo.StateMaster (StateName, TYPE, STATECODE) VALUES ('Gujarat', 'State', '24');
IF NOT EXISTS (SELECT 1 FROM dbo.StateMaster WHERE StateName = 'Maharashtra')
    INSERT INTO dbo.StateMaster (StateName, TYPE, STATECODE) VALUES ('Maharashtra', 'State', '27');

IF NOT EXISTS (SELECT 1 FROM dbo.companymaster WHERE CompanyName = 'ZZ Test Buyer')
    INSERT INTO dbo.companymaster
        (CompanyName, Address, City, State, Country, CompanyCode, NewGSTNo, GSTNo, IsFreeze, Fromdate, Todate, TypeofInvoice, Region)
    VALUES
        ('ZZ Test Buyer', 'Test buyer address', 'Ahmedabad', 'Gujarat', 'India', 'ZZTB01', '24BBBBB0000B1Z8', '24BBBBB0000B1Z8', 'no', '2020-01-01', NULL, 'Tax Invoice', 'West');

IF NOT EXISTS (SELECT 1 FROM dbo.itemdeptt WHERE DepttName = 'SF')
    INSERT INTO dbo.itemdeptt (DepttName) VALUES ('SF');
IF NOT EXISTS (SELECT 1 FROM dbo.itemdeptt WHERE DepttName = 'FG')
    INSERT INTO dbo.itemdeptt (DepttName) VALUES ('FG');
IF NOT EXISTS (SELECT 1 FROM dbo.itemdeptt WHERE DepttName = 'RM')
    INSERT INTO dbo.itemdeptt (DepttName) VALUES ('RM');

IF NOT EXISTS (SELECT 1 FROM dbo.Commodity WHERE companyname = 'ZZ TEST WOVEN PVT LTD' AND CommodityName = 'Laminated fabric')
    INSERT INTO dbo.Commodity
        (SrNo, CommodityName, THeading, CompanyName, Deptt, NCGSTRate, NSGSTRate, NIGSTRate, nFromDate, isfreeze)
    VALUES
        (1, 'Laminated fabric', '392690', 'ZZ TEST WOVEN PVT LTD', 'SF', 9, 9, 18, '2020-01-01', 'no');

IF NOT EXISTS (SELECT 1 FROM dbo.CommodityHSNGST WHERE companyname = 'ZZ TEST WOVEN PVT LTD' AND CommodityName = 'Laminated fabric')
    INSERT INTO dbo.CommodityHSNGST
        (CompanyName, CommodityName, THeading, NCGSTRate, NSGSTRate, NIGSTRate, nFromDate)
    VALUES
        ('ZZ TEST WOVEN PVT LTD', 'Laminated fabric', '392690', 9, 9, 18, '2020-01-01');

IF NOT EXISTS (SELECT 1 FROM dbo.currencytype WHERE currency = 'INR')
    INSERT INTO dbo.currencytype (currency, currencyvalue) VALUES ('INR', '1');
IF NOT EXISTS (SELECT 1 FROM dbo.currencytype WHERE currency = 'USD')
    INSERT INTO dbo.currencytype (currency, currencyvalue) VALUES ('USD', '84');

IF NOT EXISTS (SELECT 1 FROM dbo.TransportMaster WHERE compname = 'ZZ Test Transport')
    INSERT INTO dbo.TransportMaster (TransportCode, compname) VALUES (1, 'ZZ Test Transport');
GO
