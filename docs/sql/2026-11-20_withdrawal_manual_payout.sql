-- Run once against the existing TCPMS MySQL database before deploying this version.
-- Existing payout records are retained; legacy Approved records move to Processing.
-- Keep DataProtection:KeysPath (appsettings.json) on persistent storage shared by API instances;
-- losing the key ring makes encrypted merchant card numbers unreadable.

ALTER TABLE `Stores`
    ADD COLUMN `PayoutAccountName` varchar(100) NULL,
    ADD COLUMN `PayoutBankName` varchar(120) NULL,
    ADD COLUMN `PayoutBankBranch` varchar(200) NULL,
    ADD COLUMN `PayoutCardNumberProtected` varchar(1200) NULL;

ALTER TABLE `WithdrawalRecords`
    ADD COLUMN `WithdrawalNumber` varchar(32) NOT NULL DEFAULT '',
    ADD COLUMN `PayoutAccountName` varchar(100) NOT NULL DEFAULT '',
    ADD COLUMN `PayoutBankName` varchar(120) NOT NULL DEFAULT '',
    ADD COLUMN `PayoutBankBranch` varchar(200) NOT NULL DEFAULT '',
    ADD COLUMN `PayoutCardNumberProtected` varchar(1200) NOT NULL DEFAULT '',
    ADD COLUMN `IdempotencyKey` varchar(64) NULL,
    ADD COLUMN `ActualAmountCents` int NULL,
    ADD COLUMN `PaymentVoucherUrl` varchar(500) NULL,
    ADD COLUMN `PaymentReference` varchar(120) NULL,
    ADD COLUMN `CompletedByAdminId` char(36) NULL,
    ADD COLUMN `CompletedAt` datetime(6) NULL;

UPDATE `WithdrawalRecords`
SET `WithdrawalNumber` = CONCAT('WD', UPPER(LEFT(REPLACE(CAST(`Id` AS char), '-', ''), 30)))
WHERE `WithdrawalNumber` = '';

CREATE UNIQUE INDEX `IX_WithdrawalRecords_WithdrawalNumber`
    ON `WithdrawalRecords` (`WithdrawalNumber`);

CREATE UNIQUE INDEX `IX_WithdrawalRecords_StoreId_IdempotencyKey`
    ON `WithdrawalRecords` (`StoreId`, `IdempotencyKey`);

UPDATE `WithdrawalRecords`
SET `Status` = 'Processing', `UpdatedAt` = UTC_TIMESTAMP(6)
WHERE `Status` = 'Approved';
