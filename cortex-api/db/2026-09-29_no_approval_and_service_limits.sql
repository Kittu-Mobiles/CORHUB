/*
  CorHub — one-time data update for:
    1. No more Super Admin approval: everything waiting is published.
    2. Owner service allowance: 4 services on the free trial (and a free plan),
       6 on any paid plan. Plans named "Unlimited" have no limit.

  Optional. The API does step 1 itself every time it starts, and works out
  step 2 in code, so running this is only needed if you want the database
  updated before the new API is deployed. Safe to run more than once.

  3. Profile photos: adds the PhotoUrl column to [account].
  4. Room bookings: adds [business_payout] (owner UPI / QR / bank details)
     and [room_booking]. The API also creates these itself on start-up.
  5. 3-day free trials for new owners and new users, and the ₹1,399 yearly
     Unlimited owner plan. The API writes both on start-up (once); nothing
     to run here for them.
  6. Quarterly plans — ₹499 for owners, ₹399 for users — also added by the
     API on start-up if missing.
  7. Automatic checks on plan payments: new columns on [subscription_payment]
     and a unique index so a transaction ID can only ever be used once.
     The API also adds these itself on start-up.
  8. Bank statement checking: the [bank_statement_line] table, holding the
     money-received lines of the statements the Super Admin uploads.
     The API also creates it itself on start-up.
  9. Payment receipts: columns on [subscription_payment] for the screenshot
     a payer uploads, and a unique index so one image is used only once.
     The API also adds these itself on start-up.

  Run in SSMS against the CorHub database.
*/
USE CorHub;
GO

BEGIN TRANSACTION;

-- 1. Publish anything still waiting for approval.
UPDATE [property]        SET [Status] = 'Approved', [ReviewedAt] = SYSDATETIMEOFFSET() WHERE [Status] = 'Pending';
UPDATE [service_listing] SET [Status] = 'Approved', [ReviewedAt] = SYSDATETIMEOFFSET() WHERE [Status] = 'Pending';
UPDATE [room_listing]    SET [Status] = 'Approved', [ReviewedAt] = SYSDATETIMEOFFSET() WHERE [Status] = 'Pending';

-- 2. Owner plans: 6 services on any paid plan, 4 on a free one, none on Unlimited.
UPDATE [subscription_plan]
SET [MaxServiceListings] =
        CASE WHEN [Name] LIKE '%unlimited%' OR [Code] LIKE '%unlimited%' THEN NULL
             WHEN [Price] > 0 THEN 6 ELSE 4 END,
    [UpdatedAt] = SYSDATETIMEOFFSET()
WHERE [Audience] = 'Owner';

COMMIT TRANSACTION;
GO

-- 3. Profile photo on every account (users and owners). Also added by the API on start-up.
IF COL_LENGTH('account', 'PhotoUrl') IS NULL
    ALTER TABLE [account] ADD [PhotoUrl] nvarchar(500) NULL;
GO

-- Record the migration so "dotnet ef database update" knows it is done.
IF OBJECT_ID('__EFMigrationsHistory') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = '20260929060000_AccountPhoto')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES ('20260929060000_AccountPhoto', '8.0.11');
GO

-- 4. Room bookings with advance payments, and owners' payment details.
IF OBJECT_ID('business_payout') IS NULL
CREATE TABLE [business_payout] (
    [BusinessId]  uniqueidentifier NOT NULL CONSTRAINT [PK_business_payout] PRIMARY KEY,
    [UpiId]       nvarchar(100) NULL,
    [UpiName]     nvarchar(120) NULL,
    [QrUrl]       nvarchar(500) NULL,
    [BankHolder]  nvarchar(120) NULL,
    [BankAccount] nvarchar(40) NULL,
    [BankIfsc]    nvarchar(20) NULL,
    [BankName]    nvarchar(120) NULL,
    [UpdatedAt]   datetimeoffset NOT NULL
);

IF OBJECT_ID('room_booking') IS NULL
BEGIN
    CREATE TABLE [room_booking] (
        [Id]            uniqueidentifier NOT NULL CONSTRAINT [PK_room_booking] PRIMARY KEY,
        [RoomListingId] uniqueidentifier NOT NULL,
        [BedId]         bigint NOT NULL,
        [BedLabel]      nvarchar(80) NOT NULL,
        [BusinessId]    uniqueidentifier NOT NULL,
        [AccountId]     uniqueidentifier NOT NULL,
        [GuestName]     nvarchar(120) NOT NULL,
        [GuestPhone]    nvarchar(24) NOT NULL,
        [MoveInDate]    date NOT NULL,
        [MonthlyRent]   decimal(12,2) NOT NULL,
        [AdvanceAmount] decimal(12,2) NOT NULL,
        [Status]        nvarchar(32) NOT NULL,
        [PaymentMethod] nvarchar(16) NOT NULL,
        [PaymentRef]    nvarchar(64) NOT NULL,
        [Note]          nvarchar(500) NULL,
        [OwnerNote]     nvarchar(500) NULL,
        [CreatedAt]     datetimeoffset NOT NULL,
        [UpdatedAt]     datetimeoffset NOT NULL,
        [DecidedAt]     datetimeoffset NULL,
        CONSTRAINT [FK_room_booking_room_listing_RoomListingId]
            FOREIGN KEY ([RoomListingId]) REFERENCES [room_listing] ([Id]) ON DELETE CASCADE
    );
    CREATE INDEX [IX_room_booking_AccountId] ON [room_booking] ([AccountId]);
    CREATE INDEX [IX_room_booking_BusinessId_Status] ON [room_booking] ([BusinessId], [Status]);
    CREATE INDEX [IX_room_booking_RoomListingId] ON [room_booking] ([RoomListingId]);
END

GO

IF OBJECT_ID('__EFMigrationsHistory') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = '20260929070000_RoomBookings')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES ('20260929070000_RoomBookings', '8.0.11');
GO

-- 7. Automatic payment checks: one use per transaction ID, and what is needed
--    to undo a payment the Super Admin marks as not received.
IF COL_LENGTH('subscription_payment', 'CheckedAt') IS NULL
BEGIN
    ALTER TABLE [subscription_payment] ADD [CheckedAt] datetimeoffset NULL;
    -- Everything paid before this was approved by hand, so it is already checked.
    EXEC('UPDATE [subscription_payment] SET [CheckedAt] = COALESCE([PaidAt], [UpdatedAt]) WHERE [Status] = ''Paid''');
END

IF COL_LENGTH('subscription_payment', 'PrevPlanId') IS NULL
    ALTER TABLE [subscription_payment] ADD [PrevPlanId] uniqueidentifier NULL;
IF COL_LENGTH('subscription_payment', 'PrevStatus') IS NULL
    ALTER TABLE [subscription_payment] ADD [PrevStatus] nvarchar(32) NULL;
IF COL_LENGTH('subscription_payment', 'PrevStartedAt') IS NULL
    ALTER TABLE [subscription_payment] ADD [PrevStartedAt] datetimeoffset NULL;
IF COL_LENGTH('subscription_payment', 'PrevEndsAt') IS NULL
    ALTER TABLE [subscription_payment] ADD [PrevEndsAt] datetimeoffset NULL;

-- One transaction id, one payment. Only created while no id is already
-- repeated (old rejected claims could have been sent again under the
-- earlier rules); the API checks for repeats before saving either way.
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE [name] = 'UX_subscription_payment_DirectRef'
                 AND [object_id] = OBJECT_ID('subscription_payment'))
   AND NOT EXISTS (SELECT [PaymentRef] FROM [subscription_payment]
                   WHERE [PaymentRef] IS NOT NULL AND [Channel] IN ('Upi', 'BankTransfer')
                   GROUP BY [PaymentRef] HAVING COUNT(*) > 1)
    CREATE UNIQUE INDEX [UX_subscription_payment_DirectRef]
        ON [subscription_payment] ([PaymentRef])
        WHERE [PaymentRef] IS NOT NULL AND [Channel] IN ('Upi', 'BankTransfer');
GO

IF OBJECT_ID('__EFMigrationsHistory') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = '20260929080000_DirectPayChecks')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES ('20260929080000_DirectPayChecks', '8.0.11');
GO

-- 8. Bank statement lines, to confirm each plan payment's transaction ID and amount.
IF OBJECT_ID('bank_statement_line') IS NULL
BEGIN
    CREATE TABLE [bank_statement_line] (
        [Id]               uniqueidentifier NOT NULL CONSTRAINT [PK_bank_statement_line] PRIMARY KEY,
        [LineKey]          nvarchar(64) NOT NULL,
        [TxnDate]          date NOT NULL,
        [Amount]           decimal(12,2) NOT NULL,
        [Refs]             nvarchar(300) NULL,
        [Narration]        nvarchar(500) NULL,
        [FileName]         nvarchar(200) NULL,
        [MatchedPaymentId] uniqueidentifier NULL,
        [Ignored]          bit NOT NULL CONSTRAINT [DF_bank_statement_line_Ignored] DEFAULT 0,
        [UploadedAt]       datetimeoffset NOT NULL,
        [UploadedBy]       uniqueidentifier NULL
    );
    CREATE UNIQUE INDEX [IX_bank_statement_line_LineKey] ON [bank_statement_line] ([LineKey]);
    CREATE INDEX [IX_bank_statement_line_MatchedPaymentId] ON [bank_statement_line] ([MatchedPaymentId]);
    CREATE INDEX [IX_bank_statement_line_TxnDate] ON [bank_statement_line] ([TxnDate]);
END
GO

IF OBJECT_ID('__EFMigrationsHistory') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = '20260929090000_BankStatement')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES ('20260929090000_BankStatement', '8.0.11');
GO

-- 9. Payment receipts (screenshots) uploaded with a transaction ID.
IF COL_LENGTH('subscription_payment', 'ReceiptUrl') IS NULL
    ALTER TABLE [subscription_payment] ADD [ReceiptUrl] nvarchar(500) NULL;
IF COL_LENGTH('subscription_payment', 'ReceiptHash') IS NULL
    ALTER TABLE [subscription_payment] ADD [ReceiptHash] nvarchar(64) NULL;
IF COL_LENGTH('subscription_payment', 'ReceiptAmount') IS NULL
    ALTER TABLE [subscription_payment] ADD [ReceiptAmount] decimal(12,2) NULL;
IF COL_LENGTH('subscription_payment', 'ReceiptText') IS NULL
    ALTER TABLE [subscription_payment] ADD [ReceiptText] nvarchar(2000) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE [name] = 'IX_subscription_payment_ReceiptHash'
                 AND [object_id] = OBJECT_ID('subscription_payment'))
    EXEC('CREATE UNIQUE INDEX [IX_subscription_payment_ReceiptHash] ON [subscription_payment] ([ReceiptHash]) WHERE [ReceiptHash] IS NOT NULL');
GO

IF OBJECT_ID('__EFMigrationsHistory') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = '20260929100000_PaymentReceipt')
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES ('20260929100000_PaymentReceipt', '8.0.11');
GO

-- Any transaction ID used more than once (the unique index is skipped while there are any).
SELECT [PaymentRef], COUNT(*) AS [Times] FROM [subscription_payment]
WHERE [PaymentRef] IS NOT NULL AND [Channel] IN ('Upi', 'BankTransfer')
GROUP BY [PaymentRef] HAVING COUNT(*) > 1;

-- Check the result.
SELECT [Name], [Code], [Period], [MaxServiceListings] FROM [subscription_plan] WHERE [Audience] = 'Owner';
