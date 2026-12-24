-- SQLTEST only. Puts the ZZ TEST WOVEN PVT LTD stock walk back to step 1.
-- Every document the walk posts is removed and godown balances go to zero.
-- Item, buyer, year, godown, plant, commodity, and marketing order masters stay.
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @co varchar(150) = 'ZZ TEST WOVEN PVT LTD';

BEGIN TRAN;

    -- Store inwards: purchase P1, Job In J1, Job In Self.
    IF OBJECT_ID('dbo.MRNLineGodown', 'U') IS NOT NULL
        DELETE g
        FROM dbo.MRNLineGodown g
        WHERE g.SrNo IN (SELECT p.SrNo FROM dbo.storeinwardspayment p WHERE p.CompanyName = @co);
    DELETE FROM dbo.storeinwards WHERE companyname = @co;
    DELETE FROM dbo.storeinwardspayment WHERE CompanyName = @co;
    DELETE FROM dbo.Challan5AInward WHERE companyname = @co;

    -- Production: tape plant, loom, lamination, needle loom, consumption.
    DELETE FROM dbo.Prod_RMD_InOut WHERE vCompanyName = @co;
    DELETE FROM dbo.MISOutsideRollEntry WHERE Companyname = @co;
    DELETE FROM dbo.MISNeedleOutsideRollEntry WHERE Companyname = @co;
    DELETE FROM dbo.MISLOOMProductionEntryNew WHERE CompanyName = @co;
    DELETE FROM dbo.MISLaminationEntry WHERE Companyname = @co;
    DELETE FROM dbo.misneedleloomproductionentry WHERE CompanyName = @co;
    DELETE FROM dbo.TapePlantConsumption WHERE companyname = @co;
    DELETE FROM dbo.Prod_ConsumptionMaster_Bifercation WHERE vCompanyName = @co;
    DELETE FROM dbo.ConsumptionMaster WHERE Companyname = @co;
    DELETE FROM dbo.Prod_Transaction WHERE CompanyName = @co;
    DELETE FROM dbo.stockJournalProd WHERE company_name = @co;
    IF OBJECT_ID('dbo.CuttingEntry', 'U') IS NOT NULL
        DELETE FROM dbo.CuttingEntry WHERE Companyname = @co;

    -- Godown moves and the stock journal behind them.
    DELETE FROM dbo.WarehouseStoreinwards WHERE companyname = @co;
    DELETE FROM dbo.WarehouseStoreoutwards WHERE companyname = @co;
    DELETE FROM dbo.WarehousetoWareHouse WHERE CompanyName = @co;

    -- FIBC: bail gate, bails, despatch, bail transfer.
    DELETE FROM dbo.FIBCTeamWiseProduction WHERE CompanyName = @co;
    DELETE FROM dbo.FIBCBailingEntry WHERE CompanyName = @co;
    DELETE FROM dbo.FIBCDespatch WHERE CompanyName = @co;
    DELETE FROM dbo.FIBCBailTransfer WHERE CompanyName = @co;
    DELETE FROM dbo.SmallBagBaillingEntry WHERE CompanyName = @co;
    DELETE FROM dbo.SmallBagBailForDespatch WHERE CompanyName = @co;

    -- Despatch and invoices.
    DELETE FROM dbo.MISRollforDespatch WHERE Companyname = @co;
    DELETE FROM dbo.TestPackingListLine WHERE PACKINGLISTNO LIKE 'ZZT/%';
    DELETE FROM Despatch.dbo.DomesticInvItem WHERE Companyname = @co;
    DELETE FROM Despatch.dbo.DomesticInvoice WHERE CompanyName = @co;
    DELETE FROM Despatch.dbo.MappPackingList WHERE CompanyName = @co;
    IF OBJECT_ID('Despatch.dbo.printdomesticinvoice', 'U') IS NOT NULL
        DELETE FROM Despatch.dbo.printdomesticinvoice WHERE CompanyName = @co;
    IF OBJECT_ID('Despatch.dbo.Packinglist', 'U') IS NOT NULL
        DELETE FROM Despatch.dbo.Packinglist WHERE CompanyName = @co;

    -- Job work: challan 5A out, subsidiary challan back.
    DELETE FROM Despatch.dbo.ChallanItem WHERE Code = 'ZZT-JW-1';
    DELETE FROM Despatch.dbo.Challan5A WHERE CompanyName = @co;
    DELETE FROM Despatch.dbo.SubsidiaryChallanIssueItemMulti WHERE ProcessorName = @co;
    DELETE FROM Despatch.dbo.SubsidiaryChallanIssueMulti WHERE ProcessorName = @co;
    DELETE FROM Despatch.dbo.SubsidiaryChallanItemMulti WHERE ProcessorName = @co;
    DELETE FROM Despatch.dbo.SubsidiaryChallanMulti WHERE ProcessorName = @co;
    IF OBJECT_ID('Despatch.dbo.FreezeMarketingOrder', 'U') IS NOT NULL
        DELETE FROM Despatch.dbo.FreezeMarketingOrder WHERE companyname = @co;

    UPDATE dbo.WareHouse SET StkInHand = 0 WHERE CompanyName = @co;
    UPDATE dbo.Item SET StkInHand = 0 WHERE CompanyName = @co;

COMMIT TRAN;
