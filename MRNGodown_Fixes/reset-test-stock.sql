-- SQLTEST only. Clears posted test stock for ZZ TEST WOVEN PVT LTD.
-- Godown balances and opening rolls are left at zero. Item, buyer, year, and other masters stay.
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @co varchar(150) = 'ZZ TEST WOVEN PVT LTD';

BEGIN TRAN;

DELETE FROM dbo.Prod_RMD_InOut
WHERE vCompanyName = @co;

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
  AND ItemCode IN ('RAW06298', 'RAW06013', 'RAW05270', 'RAW06393', 'RAW06198', 'RAW05951', 'WIP00023', 'WIP00025', 'WIP00032', 'WIP00031', 'FIG00001', 'WIP00003');

UPDATE dbo.Item
SET StkInHand = 0
WHERE CompanyName = @co
  AND ItemCode IN ('RAW06298', 'RAW06013', 'RAW05270', 'RAW06393', 'RAW06198', 'RAW05951', 'WIP00023', 'WIP00025', 'WIP00032', 'WIP00031', 'FIG00001', 'WIP00003');

COMMIT TRAN;
