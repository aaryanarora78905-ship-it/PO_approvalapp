-- SQLTEST only. Clears posted test stock for ZZ TEST WOVEN PVT LTD and
-- restores the opening godown balances. Item, buyer, year, and other masters stay.
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @co varchar(150) = 'ZZ TEST WOVEN PVT LTD';

BEGIN TRAN;

DELETE FROM dbo.Prod_RMD_InOut
WHERE vCompanyName = @co
  AND vItemCode NOT IN ('ZZR-01', 'ZZR-02', 'ZZN-01');

DELETE FROM dbo.MISOutsideRollEntry WHERE Companyname = @co;
DELETE FROM dbo.MISNeedleOutsideRollEntry WHERE Companyname = @co;
DELETE FROM dbo.MISLaminationEntry WHERE Companyname = @co;
DELETE FROM dbo.MISRollforDespatch WHERE Companyname = @co;
DELETE FROM dbo.WarehouseStoreinwards WHERE companyname = @co;
DELETE FROM dbo.WarehouseStoreoutwards WHERE companyname = @co;

IF OBJECT_ID('dbo.MRNLineGodown', 'U') IS NOT NULL
    DELETE g
    FROM dbo.MRNLineGodown g
    WHERE g.SrNo IN (SELECT p.SrNo FROM dbo.storeinwardspayment p WHERE p.CompanyName = @co);

DELETE FROM dbo.storeinwards WHERE companyname = @co;
DELETE FROM dbo.storeinwardspayment WHERE CompanyName = @co;

DELETE FROM dbo.stockJournalProd WHERE company_name = @co;

DELETE FROM Despatch.dbo.DomesticInvItem WHERE Companyname = @co;
DELETE FROM Despatch.dbo.DomesticInvoice WHERE CompanyName = @co;
DELETE FROM Despatch.dbo.MappPackingList WHERE CompanyName = @co;
IF OBJECT_ID('Despatch.dbo.printdomesticinvoice', 'U') IS NOT NULL
    DELETE FROM Despatch.dbo.printdomesticinvoice WHERE CompanyName = @co;

UPDATE dbo.WareHouse
SET StkInHand = 0
WHERE CompanyName = @co
  AND ItemCode IN ('RAWTEST01', 'WIPTEST01', 'WIPTEST01L', 'WIPTEST02', 'FIBCTEST01', 'SMTEST01', 'FGTEST01');

UPDATE dbo.WareHouse SET StkInHand = 200
WHERE CompanyName = @co AND ItemCode = 'WIPTEST01' AND WareHouseName = 'Loom Godown';

UPDATE dbo.WareHouse SET StkInHand = 40
WHERE CompanyName = @co AND ItemCode = 'WIPTEST02' AND WareHouseName = 'Loom Godown';

UPDATE dbo.WareHouse SET StkInHand = 25
WHERE CompanyName = @co AND ItemCode = 'FIBCTEST01' AND WareHouseName = 'FIBC Bag Godown';

UPDATE dbo.WareHouse SET StkInHand = 15
WHERE CompanyName = @co AND ItemCode = 'SMTEST01' AND WareHouseName = 'Small Bag Godown';

COMMIT TRAN;
