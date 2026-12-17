-- One godown per MRN line. The receipt header godown stays the default.
-- Old receipts have no rows here and keep using StoreInwardsPayment.GodownName.
IF OBJECT_ID('dbo.MRNLineGodown') IS NULL
BEGIN
    CREATE TABLE dbo.MRNLineGodown
    (
        SrNo varchar(50) NOT NULL,
        ItemCode varchar(50) NOT NULL,
        IndentSubCode varchar(80) NOT NULL,
        GodownName varchar(100) NOT NULL,
        CONSTRAINT PK_MRNLineGodown PRIMARY KEY (SrNo, ItemCode, IndentSubCode)
    );
END
