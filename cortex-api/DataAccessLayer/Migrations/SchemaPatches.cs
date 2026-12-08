namespace EstateHub.DataAccess.Migrations;

/// <summary>
/// Small schema additions written as idempotent SQL, so they can run both as
/// an EF migration and on API start-up against a database nobody has migrated
/// by hand. Each statement does nothing if its table or column already exists.
/// </summary>
public static class SchemaPatches
{
    /// <summary>Profile photo on every account.</summary>
    public const string AccountPhoto =
        "IF COL_LENGTH('account', 'PhotoUrl') IS NULL " +
        "ALTER TABLE [account] ADD [PhotoUrl] nvarchar(500) NULL;";

    /// <summary>An owner's UPI, QR and bank details, and room bookings with advance payments.</summary>
    public const string RoomBookings = """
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
        """;

    /// <summary>
    /// Automatic checks on direct plan payments: when the Super Admin confirmed
    /// the money, what the subscription looked like before (so a fake payment
    /// can be undone), and one use per transaction id, enforced by the database.
    /// </summary>
    public const string DirectPayChecks = """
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
        """;

    /// <summary>Lines from the Super Admin's uploaded bank statements, to check plan payments against.</summary>
    public const string BankStatement = """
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
        """;

    /// <summary>The payment receipt a payer uploads with their transaction id.</summary>
    public const string PaymentReceipt = """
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
        """;

    /// <summary>
    /// Areas are kept per city, so one business may list the same area name
    /// under two cities: the name alone is no longer unique.
    /// </summary>
    public const string AreasPerCity = """
        IF EXISTS (SELECT 1 FROM sys.indexes
                   WHERE [name] = 'IX_business_locality_BusinessId_Name'
                     AND [object_id] = OBJECT_ID('business_locality'))
            DROP INDEX [IX_business_locality_BusinessId_Name] ON [business_locality];

        IF NOT EXISTS (SELECT 1 FROM sys.indexes
                       WHERE [name] = 'IX_business_locality_BusinessId'
                         AND [object_id] = OBJECT_ID('business_locality'))
            CREATE INDEX [IX_business_locality_BusinessId] ON [business_locality] ([BusinessId]);
        """;

    /// <summary>Services booked for a day and time, who is going, and where each side last was.</summary>
    public const string ServiceBookings = """
        IF OBJECT_ID('service_booking') IS NULL
        BEGIN
            CREATE TABLE [service_booking] (
                [Id]             uniqueidentifier NOT NULL CONSTRAINT [PK_service_booking] PRIMARY KEY,
                [ListingId]      uniqueidentifier NOT NULL,
                [ListingTitle]   nvarchar(200) NOT NULL,
                [BusinessId]     uniqueidentifier NOT NULL,
                [AccountId]      uniqueidentifier NOT NULL,
                [CustomerName]   nvarchar(120) NOT NULL,
                [CustomerPhone]  nvarchar(24) NOT NULL,
                [Address]        nvarchar(300) NOT NULL,
                [Lat]            decimal(9,6) NULL,
                [Lng]            decimal(9,6) NULL,
                [ScheduledAt]    datetimeoffset NOT NULL,
                [Status]         nvarchar(32) NOT NULL,
                [Note]           nvarchar(500) NULL,
                [OwnerNote]      nvarchar(500) NULL,
                [AgentName]      nvarchar(120) NULL,
                [AgentPhone]     nvarchar(24) NULL,
                [TrackToken]     nvarchar(64) NULL,
                [AgentLat]       decimal(9,6) NULL,
                [AgentLng]       decimal(9,6) NULL,
                [AgentAt]        datetimeoffset NULL,
                [CustomerLat]    decimal(9,6) NULL,
                [CustomerLng]    decimal(9,6) NULL,
                [CustomerAt]     datetimeoffset NULL,
                [ReminderSentAt] datetimeoffset NULL,
                [CreatedAt]      datetimeoffset NOT NULL,
                [UpdatedAt]      datetimeoffset NOT NULL
            );
            CREATE INDEX [IX_service_booking_AccountId] ON [service_booking] ([AccountId]);
            CREATE INDEX [IX_service_booking_BusinessId_Status] ON [service_booking] ([BusinessId], [Status]);
            CREATE INDEX [IX_service_booking_Status_ScheduledAt] ON [service_booking] ([Status], [ScheduledAt]);
            CREATE UNIQUE INDEX [IX_service_booking_TrackToken] ON [service_booking] ([TrackToken])
                WHERE [TrackToken] IS NOT NULL;
        END
        """;

    /// <summary>
    /// An advance on a service: what the listing asks for, and on each booking
    /// what was owed, how it was paid, the receipt, and the bill it produced.
    /// Runs after <see cref="ServiceBookings"/>, which makes the table.
    /// </summary>
    public const string ServiceAdvance = """
        IF COL_LENGTH('service_listing', 'AdvanceAmount') IS NULL
            ALTER TABLE [service_listing] ADD [AdvanceAmount] decimal(12,2) NULL;

        IF COL_LENGTH('service_booking', 'AdvanceAmount') IS NULL
            ALTER TABLE [service_booking] ADD [AdvanceAmount] decimal(12,2) NULL;
        IF COL_LENGTH('service_booking', 'AdvanceMethod') IS NULL
            ALTER TABLE [service_booking] ADD [AdvanceMethod] nvarchar(16) NULL;
        IF COL_LENGTH('service_booking', 'AdvanceRef') IS NULL
            ALTER TABLE [service_booking] ADD [AdvanceRef] nvarchar(64) NULL;
        IF COL_LENGTH('service_booking', 'AdvanceReceiptUrl') IS NULL
            ALTER TABLE [service_booking] ADD [AdvanceReceiptUrl] nvarchar(500) NULL;
        IF COL_LENGTH('service_booking', 'AdvanceReceiptHash') IS NULL
            ALTER TABLE [service_booking] ADD [AdvanceReceiptHash] nvarchar(64) NULL;
        IF COL_LENGTH('service_booking', 'AdvancePaidAt') IS NULL
            ALTER TABLE [service_booking] ADD [AdvancePaidAt] datetimeoffset NULL;
        IF COL_LENGTH('service_booking', 'AdvanceInvoiceId') IS NULL
            ALTER TABLE [service_booking] ADD [AdvanceInvoiceId] uniqueidentifier NULL;
        """;

    /// <summary>
    /// Uploaded files kept in the database as well as on disk, so a photograph
    /// survives the uploads folder being replaced or missing on another machine.
    /// </summary>
    public const string MediaBlobs = """
        IF OBJECT_ID('media_blob') IS NULL
        CREATE TABLE [media_blob] (
            [MediaId]   uniqueidentifier NOT NULL CONSTRAINT [PK_media_blob] PRIMARY KEY,
            [Content]   varbinary(max) NOT NULL,
            [CreatedAt] datetimeoffset NOT NULL,
            CONSTRAINT [FK_media_blob_media_file_MediaId]
                FOREIGN KEY ([MediaId]) REFERENCES [media_file] ([Id]) ON DELETE CASCADE
        );
        """;

    /// <summary>Which type of business — Home, Education or Services — an owner plan is sold to.</summary>
    public const string PlanType =
        "IF COL_LENGTH('subscription_plan', 'GroupId') IS NULL " +
        "ALTER TABLE [subscription_plan] ADD [GroupId] nvarchar(16) NULL;";

    /// <summary>
    /// An owner's saved team, and the people put on each booked visit — each
    /// with a link and a last position of their own. Runs after
    /// <see cref="ServiceBookings"/>. A visit that already had one person
    /// appointed, from before teams, has that person carried over.
    /// </summary>
    public const string Team = """
        IF OBJECT_ID('team_member') IS NULL
        BEGIN
            CREATE TABLE [team_member] (
                [Id]         uniqueidentifier NOT NULL CONSTRAINT [PK_team_member] PRIMARY KEY,
                [BusinessId] uniqueidentifier NOT NULL,
                [Name]       nvarchar(120) NOT NULL,
                [Phone]      nvarchar(24) NULL,
                [Role]       nvarchar(80) NULL,
                [IsActive]   bit NOT NULL,
                [CreatedAt]  datetimeoffset NOT NULL
            );
            CREATE INDEX [IX_team_member_BusinessId] ON [team_member] ([BusinessId]);
        END

        IF OBJECT_ID('service_booking_member') IS NULL
        BEGIN
            CREATE TABLE [service_booking_member] (
                [Id]           bigint IDENTITY(1,1) NOT NULL CONSTRAINT [PK_service_booking_member] PRIMARY KEY,
                [BookingId]    uniqueidentifier NOT NULL,
                [TeamMemberId] uniqueidentifier NULL,
                [Name]         nvarchar(120) NOT NULL,
                [Phone]        nvarchar(24) NULL,
                [Role]         nvarchar(80) NULL,
                [IsLead]       bit NOT NULL,
                [TrackToken]   nvarchar(64) NULL,
                [Lat]          decimal(9,6) NULL,
                [Lng]          decimal(9,6) NULL,
                [At]           datetimeoffset NULL,
                [CreatedAt]    datetimeoffset NOT NULL,
                CONSTRAINT [FK_service_booking_member_service_booking_BookingId]
                    FOREIGN KEY ([BookingId]) REFERENCES [service_booking] ([Id]) ON DELETE CASCADE
            );
            CREATE INDEX [IX_service_booking_member_BookingId] ON [service_booking_member] ([BookingId]);
            CREATE UNIQUE INDEX [IX_service_booking_member_TrackToken] ON [service_booking_member] ([TrackToken])
                WHERE [TrackToken] IS NOT NULL;
        END

        IF COL_LENGTH('service_booking', 'ArrivingNotifiedAt') IS NULL
            ALTER TABLE [service_booking] ADD [ArrivingNotifiedAt] datetimeoffset NULL;

        IF COL_LENGTH('service_booking', 'ReachedAt') IS NULL
            ALTER TABLE [service_booking] ADD [ReachedAt] datetimeoffset NULL;

        EXEC('
            INSERT INTO [service_booking_member]
                ([BookingId], [Name], [Phone], [IsLead], [TrackToken], [Lat], [Lng], [At], [CreatedAt])
            SELECT b.[Id], b.[AgentName], b.[AgentPhone], 1, b.[TrackToken],
                   b.[AgentLat], b.[AgentLng], b.[AgentAt], SYSDATETIMEOFFSET()
            FROM [service_booking] b
            WHERE b.[AgentName] IS NOT NULL AND b.[TrackToken] IS NOT NULL
              AND NOT EXISTS (SELECT 1 FROM [service_booking_member] m WHERE m.[BookingId] = b.[Id]);

            UPDATE b SET [TrackToken] = NULL
            FROM [service_booking] b
            WHERE b.[TrackToken] IS NOT NULL
              AND EXISTS (SELECT 1 FROM [service_booking_member] m WHERE m.[BookingId] = b.[Id]);
        ');
        """;

    /// <summary>The city each notified browser is set to, so new listings reach the people looking there.</summary>
    public const string PushCity = """
        IF COL_LENGTH('push_subscription', 'CityId') IS NULL
            ALTER TABLE [push_subscription] ADD [CityId] nvarchar(48) NULL;

        IF NOT EXISTS (SELECT 1 FROM sys.indexes
                       WHERE [name] = 'IX_push_subscription_CityId'
                         AND [object_id] = OBJECT_ID('push_subscription'))
            EXEC('CREATE INDEX [IX_push_subscription_CityId] ON [push_subscription] ([CityId])');
        """;

    /// <summary>The website each notified browser subscribed on, so a server sends only to its own site's browsers.</summary>
    /// <summary>
    /// Selling in every country: each country's exchange rate, the Super
    /// Admin's own plan prices per country, and what a buyer was charged in
    /// their currency (26 Nov 2026).
    /// </summary>
    public const string WorldPricing = """
        IF COL_LENGTH('country', 'RateFromInr') IS NULL
            ALTER TABLE [country] ADD [RateFromInr] decimal(18,8) NULL;
        IF COL_LENGTH('country', 'RateUpdatedAt') IS NULL
            ALTER TABLE [country] ADD [RateUpdatedAt] datetimeoffset NULL;

        IF OBJECT_ID('plan_country_price') IS NULL
        CREATE TABLE [plan_country_price] (
            [PlanId]    uniqueidentifier NOT NULL,
            [CountryId] nvarchar(48) NOT NULL,
            [Price]     decimal(14,3) NOT NULL,
            [WasPrice]  decimal(14,3) NULL,
            [UpdatedAt] datetimeoffset NOT NULL,
            CONSTRAINT [PK_plan_country_price] PRIMARY KEY ([PlanId], [CountryId]),
            CONSTRAINT [FK_plan_country_price_plan] FOREIGN KEY ([PlanId])
                REFERENCES [subscription_plan] ([Id]) ON DELETE CASCADE
        );

        IF COL_LENGTH('subscription_payment', 'ChargedAmount') IS NULL
            ALTER TABLE [subscription_payment] ADD [ChargedAmount] decimal(14,3) NULL;
        IF COL_LENGTH('subscription_payment', 'CountryId') IS NULL
            ALTER TABLE [subscription_payment] ADD [CountryId] nvarchar(48) NULL;
        """;

    /// <summary>
    /// Payments to owners through CorHub's Razorpay — room and service
    /// advances, education fees — and whether CorHub has paid the owner (26 Nov 2026).
    /// </summary>
    public const string OwnerPayments = """
        IF OBJECT_ID('owner_payment') IS NULL
        BEGIN
            CREATE TABLE [owner_payment] (
                [Id]            uniqueidentifier NOT NULL CONSTRAINT [PK_owner_payment] PRIMARY KEY,
                [Kind]          nvarchar(24) NOT NULL,
                [RefId]         uniqueidentifier NULL,
                [Payload]       nvarchar(max) NULL,
                [BusinessId]    uniqueidentifier NOT NULL,
                [AccountId]     uniqueidentifier NOT NULL,
                [Title]         nvarchar(200) NOT NULL,
                [Amount]        decimal(12,2) NOT NULL,
                [Currency]      nvarchar(3) NOT NULL,
                [OrderId]       nvarchar(64) NULL,
                [PaymentRef]    nvarchar(64) NULL,
                [Signature]     nvarchar(256) NULL,
                [Status]        nvarchar(16) NOT NULL,
                [FailureReason] nvarchar(300) NULL,
                [PaidAt]        datetimeoffset NULL,
                [Payout]        nvarchar(16) NOT NULL,
                [PayoutRef]     nvarchar(100) NULL,
                [PayoutAt]      datetimeoffset NULL,
                [PayoutBy]      uniqueidentifier NULL,
                [Problem]       nvarchar(300) NULL,
                [CreatedAt]     datetimeoffset NOT NULL,
                [UpdatedAt]     datetimeoffset NOT NULL
            );
            CREATE INDEX [IX_owner_payment_OrderId] ON [owner_payment] ([OrderId]);
        END
        """;

    /// <summary>
    /// Pop-ups for the CorHub mobile app (Firebase) and the saved notification
    /// list behind the bell (26 Nov 2026). platform_setting.Value grows so the
    /// Firebase service-account file fits on Integrations.
    /// </summary>
    public const string MobilePush = """
        IF OBJECT_ID('app_notification') IS NULL
        BEGIN
            CREATE TABLE [app_notification] (
                [Id]        bigint IDENTITY(1,1) NOT NULL CONSTRAINT [PK_app_notification] PRIMARY KEY,
                [AccountId] uniqueidentifier NOT NULL,
                [Title]     nvarchar(200) NOT NULL,
                [Body]      nvarchar(1000) NOT NULL,
                [Url]       nvarchar(300) NOT NULL,
                [Tag]       nvarchar(120) NULL,
                [ReadAt]    datetimeoffset NULL,
                [CreatedAt] datetimeoffset NOT NULL
            );
            CREATE INDEX [IX_app_notification_AccountId_CreatedAt] ON [app_notification] ([AccountId], [CreatedAt]);
        END

        IF OBJECT_ID('fcm_token') IS NULL
        BEGIN
            CREATE TABLE [fcm_token] (
                [Id]         bigint IDENTITY(1,1) NOT NULL CONSTRAINT [PK_fcm_token] PRIMARY KEY,
                [AccountId]  uniqueidentifier NOT NULL,
                [Token]      nvarchar(400) NOT NULL,
                [Platform]   nvarchar(16) NOT NULL,
                [CreatedAt]  datetimeoffset NOT NULL,
                [LastSeenAt] datetimeoffset NOT NULL
            );
            CREATE UNIQUE INDEX [IX_fcm_token_Token] ON [fcm_token] ([Token]);
            CREATE INDEX [IX_fcm_token_AccountId] ON [fcm_token] ([AccountId]);
        END

        IF EXISTS (SELECT 1 FROM sys.columns
                   WHERE object_id = OBJECT_ID('platform_setting') AND name = 'Value' AND max_length <> -1)
            ALTER TABLE [platform_setting] ALTER COLUMN [Value] nvarchar(max) NOT NULL;
        """;

    public const string PushOrigin = """
        IF COL_LENGTH('push_subscription', 'Origin') IS NULL
            ALTER TABLE [push_subscription] ADD [Origin] nvarchar(200) NULL;
        """;

    /// <summary>
    /// The Education module's first tables: a business's education profile,
    /// its courses with fees, the batches of a course, the lists the Super
    /// Admin keeps (boards, exams, facilities) and which of those a provider
    /// has ticked.
    /// </summary>
    public const string Education = """
        IF OBJECT_ID('education_profile') IS NULL
        BEGIN
            CREATE TABLE [education_profile] (
                [BusinessId]       uniqueidentifier NOT NULL CONSTRAINT [PK_education_profile] PRIMARY KEY,
                [ProviderType]     nvarchar(16) NOT NULL,
                [Kind]             nvarchar(32) NOT NULL,
                [LogoUrl]          nvarchar(1024) NULL,
                [CityId]           nvarchar(48) NOT NULL,
                [Area]             nvarchar(120) NULL,
                [Lat]              decimal(9,6) NULL,
                [Lng]              decimal(9,6) NULL,
                [OwnershipType]    nvarchar(80) NULL,
                [Affiliation]      nvarchar(200) NULL,
                [Recognition]      nvarchar(200) NULL,
                [Accreditation]    nvarchar(200) NULL,
                [Website]          nvarchar(200) NULL,
                [SocialLinks]      nvarchar(800) NULL,
                [TeachingApproach] nvarchar(1500) NULL,
                [Highlights]       nvarchar(1500) NULL,
                [ClassesFrom]      nvarchar(40) NULL,
                [ClassesTo]        nvarchar(40) NULL,
                [Qualification]    nvarchar(200) NULL,
                [ExperienceYears]  int NULL,
                [Languages]        nvarchar(200) NULL,
                [Availability]     nvarchar(300) NULL,
                [Modes]            nvarchar(80) NULL,
                [AdmissionOpen]    bit NOT NULL,
                [AdmissionNote]    nvarchar(500) NULL,
                [IsPublished]      bit NOT NULL,
                [PublishedAt]      datetimeoffset NULL,
                [MinFee]           decimal(12,2) NULL,
                [MinFeeFrequency]  nvarchar(16) NULL,
                [ViewCount]        int NOT NULL,
                [CreatedAt]        datetimeoffset NOT NULL,
                [UpdatedAt]        datetimeoffset NOT NULL,
                CONSTRAINT [FK_education_profile_business_BusinessId]
                    FOREIGN KEY ([BusinessId]) REFERENCES [business] ([Id]) ON DELETE CASCADE
            );
            CREATE INDEX [IX_education_profile_IsPublished_CityId]
                ON [education_profile] ([IsPublished], [CityId]);
        END

        IF OBJECT_ID('education_course') IS NULL
        BEGIN
            CREATE TABLE [education_course] (
                [Id]                  uniqueidentifier NOT NULL CONSTRAINT [PK_education_course] PRIMARY KEY,
                [BusinessId]          uniqueidentifier NOT NULL,
                [CategoryId]          nvarchar(64) NULL,
                [Name]                nvarchar(160) NOT NULL,
                [Description]         nvarchar(2000) NULL,
                [Duration]            nvarchar(80) NULL,
                [Eligibility]         nvarchar(300) NULL,
                [Fee]                 decimal(12,2) NULL,
                [FeeFrequency]        nvarchar(16) NULL,
                [RegistrationFee]     decimal(12,2) NULL,
                [AdmissionFee]        decimal(12,2) NULL,
                [Seats]               int NULL,
                [Mode]                nvarchar(16) NULL,
                [Intake]              nvarchar(80) NULL,
                [ApplicationDeadline] date NULL,
                [DocumentsRequired]   nvarchar(600) NULL,
                [Board]               nvarchar(60) NULL,
                [ClassLevel]          nvarchar(80) NULL,
                [IsActive]            bit NOT NULL,
                [SortOrder]           int NOT NULL,
                [SourceListingId]     uniqueidentifier NULL,
                [CreatedAt]           datetimeoffset NOT NULL,
                [UpdatedAt]           datetimeoffset NOT NULL
            );
            CREATE INDEX [IX_education_course_BusinessId] ON [education_course] ([BusinessId]);
            CREATE INDEX [IX_education_course_CategoryId] ON [education_course] ([CategoryId]);
        END

        IF OBJECT_ID('education_batch') IS NULL
        BEGIN
            CREATE TABLE [education_batch] (
                [Id]             uniqueidentifier NOT NULL CONSTRAINT [PK_education_batch] PRIMARY KEY,
                [CourseId]       uniqueidentifier NOT NULL,
                [BusinessId]     uniqueidentifier NOT NULL,
                [Name]           nvarchar(120) NOT NULL,
                [StartDate]      date NULL,
                [EndDate]        date NULL,
                [Days]           nvarchar(80) NULL,
                [Timing]         nvarchar(80) NULL,
                [Capacity]       int NULL,
                [AvailableSeats] int NULL,
                [Mode]           nvarchar(16) NULL,
                [Instructor]     nvarchar(120) NULL,
                [Location]       nvarchar(160) NULL,
                [IsActive]       bit NOT NULL,
                [CreatedAt]      datetimeoffset NOT NULL,
                CONSTRAINT [FK_education_batch_education_course_CourseId]
                    FOREIGN KEY ([CourseId]) REFERENCES [education_course] ([Id]) ON DELETE CASCADE
            );
            CREATE INDEX [IX_education_batch_CourseId] ON [education_batch] ([CourseId]);
            CREATE INDEX [IX_education_batch_BusinessId] ON [education_batch] ([BusinessId]);
        END

        IF OBJECT_ID('education_option') IS NULL
        BEGIN
            CREATE TABLE [education_option] (
                [Id]        bigint IDENTITY(1,1) NOT NULL CONSTRAINT [PK_education_option] PRIMARY KEY,
                [Kind]      nvarchar(24) NOT NULL,
                [Name]      nvarchar(120) NOT NULL,
                [ParentId]  bigint NULL,
                [Icon]      nvarchar(32) NULL,
                [SortOrder] int NOT NULL,
                [IsActive]  bit NOT NULL
            );
            CREATE INDEX [IX_education_option_Kind_SortOrder] ON [education_option] ([Kind], [SortOrder]);
        END

        IF OBJECT_ID('education_provider_option') IS NULL
        BEGIN
            CREATE TABLE [education_provider_option] (
                [BusinessId] uniqueidentifier NOT NULL,
                [OptionId]   bigint NOT NULL,
                CONSTRAINT [PK_education_provider_option] PRIMARY KEY ([BusinessId], [OptionId]),
                CONSTRAINT [FK_education_provider_option_education_option_OptionId]
                    FOREIGN KEY ([OptionId]) REFERENCES [education_option] ([Id]) ON DELETE CASCADE
            );
            CREATE INDEX [IX_education_provider_option_OptionId] ON [education_provider_option] ([OptionId]);
        END
        """;

    /// <summary>
    /// More of what a parent or student asks about: who teaches (staff), how
    /// the students did (results by year), seats still free and what a course
    /// covers, and the states and countries a consultant serves. Runs after
    /// <see cref="Education"/>.
    /// </summary>
    public const string EducationDetails = """
        IF COL_LENGTH('education_course', 'SeatsAvailable') IS NULL
            ALTER TABLE [education_course] ADD [SeatsAvailable] int NULL;
        IF COL_LENGTH('education_course', 'Topics') IS NULL
            ALTER TABLE [education_course] ADD [Topics] nvarchar(600) NULL;

        IF COL_LENGTH('education_profile', 'StatesServed') IS NULL
            ALTER TABLE [education_profile] ADD [StatesServed] nvarchar(800) NULL;
        IF COL_LENGTH('education_profile', 'CountriesServed') IS NULL
            ALTER TABLE [education_profile] ADD [CountriesServed] nvarchar(800) NULL;
        IF COL_LENGTH('education_profile', 'StudentCount') IS NULL
            ALTER TABLE [education_profile] ADD [StudentCount] int NULL;
        IF COL_LENGTH('education_profile', 'StaffCount') IS NULL
            ALTER TABLE [education_profile] ADD [StaffCount] int NULL;

        IF OBJECT_ID('education_staff') IS NULL
        BEGIN
            CREATE TABLE [education_staff] (
                [Id]              uniqueidentifier NOT NULL CONSTRAINT [PK_education_staff] PRIMARY KEY,
                [BusinessId]      uniqueidentifier NOT NULL,
                [Name]            nvarchar(120) NOT NULL,
                [Designation]     nvarchar(120) NULL,
                [Subject]         nvarchar(160) NULL,
                [Qualification]   nvarchar(200) NULL,
                [ExperienceYears] int NULL,
                [PhotoUrl]        nvarchar(1024) NULL,
                [SortOrder]       int NOT NULL,
                [CreatedAt]       datetimeoffset NOT NULL
            );
            CREATE INDEX [IX_education_staff_BusinessId] ON [education_staff] ([BusinessId]);
        END

        IF OBJECT_ID('education_result') IS NULL
        BEGIN
            CREATE TABLE [education_result] (
                [Id]          uniqueidentifier NOT NULL CONSTRAINT [PK_education_result] PRIMARY KEY,
                [BusinessId]  uniqueidentifier NOT NULL,
                [Year]        int NOT NULL,
                [Exam]        nvarchar(160) NOT NULL,
                [Appeared]    int NULL,
                [Passed]      int NULL,
                [PassPercent] decimal(5,2) NULL,
                [TopScore]    nvarchar(120) NULL,
                [Note]        nvarchar(400) NULL,
                [CreatedAt]   datetimeoffset NOT NULL
            );
            CREATE INDEX [IX_education_result_BusinessId_Year] ON [education_result] ([BusinessId], [Year]);
        END
        """;

    /// <summary>
    /// The one type an owner chose when their account was made — Home,
    /// Education or Services — kept on the business itself.
    /// </summary>
    /// <summary>A photo for each city, shown on the city picker (27 Nov 2026).</summary>
    public const string CityPhotos =
        "IF COL_LENGTH('city', 'PhotoUrl') IS NULL " +
        "ALTER TABLE [city] ADD [PhotoUrl] nvarchar(400) NULL;";

    /// <summary>Which expiry emails a subscription has had: the day before, and on ending.</summary>
    public const string ExpiryEmails = """
        IF COL_LENGTH('subscription', 'ExpiryWarnedFor') IS NULL
            ALTER TABLE [subscription] ADD [ExpiryWarnedFor] datetimeoffset NULL;
        IF COL_LENGTH('subscription', 'ExpiredMailedFor') IS NULL
            ALTER TABLE [subscription] ADD [ExpiredMailedFor] datetimeoffset NULL;
        """;

    public const string BusinessType =
        "IF COL_LENGTH('business', 'GroupId') IS NULL " +
        "ALTER TABLE [business] ADD [GroupId] nvarchar(16) NULL;";

    /// <summary>
    /// Which of the three Education categories a business is — Schools,
    /// Colleges &amp; Tuitions / Training &amp; Coaching / Study Abroad.
    /// </summary>
    public const string EducationTrack =
        "IF COL_LENGTH('business', 'EduTrack') IS NULL " +
        "ALTER TABLE [business] ADD [EduTrack] nvarchar(16) NULL;";

    /// <summary>
    /// What a booking needs to be a campus visit, a demo class or a
    /// counselling session — what it is for, where it happens, who the student
    /// is, an online link, and a new time the provider has offered — and the
    /// providers a user has saved. Runs after <see cref="ServiceBookings"/>.
    /// </summary>
    public const string EducationBookings = """
        IF COL_LENGTH('service_booking', 'Purpose') IS NULL
            ALTER TABLE [service_booking] ADD [Purpose] nvarchar(16) NULL;
        IF COL_LENGTH('service_booking', 'Place') IS NULL
            ALTER TABLE [service_booking] ADD [Place] nvarchar(16) NULL;
        IF COL_LENGTH('service_booking', 'CourseId') IS NULL
            ALTER TABLE [service_booking] ADD [CourseId] uniqueidentifier NULL;
        IF COL_LENGTH('service_booking', 'CourseName') IS NULL
            ALTER TABLE [service_booking] ADD [CourseName] nvarchar(160) NULL;
        IF COL_LENGTH('service_booking', 'BatchName') IS NULL
            ALTER TABLE [service_booking] ADD [BatchName] nvarchar(120) NULL;
        IF COL_LENGTH('service_booking', 'StudentName') IS NULL
            ALTER TABLE [service_booking] ADD [StudentName] nvarchar(120) NULL;
        IF COL_LENGTH('service_booking', 'ParentName') IS NULL
            ALTER TABLE [service_booking] ADD [ParentName] nvarchar(120) NULL;
        IF COL_LENGTH('service_booking', 'Visitors') IS NULL
            ALTER TABLE [service_booking] ADD [Visitors] int NULL;
        IF COL_LENGTH('service_booking', 'MeetingLink') IS NULL
            ALTER TABLE [service_booking] ADD [MeetingLink] nvarchar(400) NULL;
        IF COL_LENGTH('service_booking', 'ProposedAt') IS NULL
            ALTER TABLE [service_booking] ADD [ProposedAt] datetimeoffset NULL;
        IF COL_LENGTH('service_booking', 'ProposedNote') IS NULL
            ALTER TABLE [service_booking] ADD [ProposedNote] nvarchar(300) NULL;

        IF OBJECT_ID('saved_provider') IS NULL
        BEGIN
            CREATE TABLE [saved_provider] (
                [AccountId]  uniqueidentifier NOT NULL,
                [BusinessId] uniqueidentifier NOT NULL,
                [CreatedAt]  datetimeoffset NOT NULL,
                CONSTRAINT [PK_saved_provider] PRIMARY KEY ([AccountId], [BusinessId])
            );
            CREATE INDEX [IX_saved_provider_BusinessId] ON [saved_provider] ([BusinessId]);
        END
        """;

    /// <summary>
    /// Ratings and reviews: one review per customer per business, and the
    /// score kept on the business.
    /// </summary>
    public const string Reviews = """
        IF COL_LENGTH('business', 'RatingAvg') IS NULL
            ALTER TABLE [business] ADD [RatingAvg] decimal(3,2) NULL;
        IF COL_LENGTH('business', 'RatingCount') IS NULL
            ALTER TABLE [business] ADD [RatingCount] int NOT NULL CONSTRAINT [DF_business_RatingCount] DEFAULT 0;

        IF OBJECT_ID('review') IS NULL
        BEGIN
            CREATE TABLE [review] (
                [Id]               uniqueidentifier NOT NULL,
                [BusinessId]       uniqueidentifier NOT NULL,
                [AccountId]        uniqueidentifier NOT NULL,
                [AuthorName]       nvarchar(120) NOT NULL,
                [Stars]            int NOT NULL,
                [Aspects]          nvarchar(300) NULL,
                [Text]             nvarchar(2000) NULL,
                [Basis]            nvarchar(16) NOT NULL,
                [BasisAt]          datetimeoffset NULL,
                [Reply]            nvarchar(1000) NULL,
                [RepliedAt]        datetimeoffset NULL,
                [ReportReason]     nvarchar(500) NULL,
                [ReportedAt]       datetimeoffset NULL,
                [ReportResolvedAt] datetimeoffset NULL,
                [Hidden]           bit NOT NULL,
                [HiddenReason]     nvarchar(300) NULL,
                [HiddenAt]         datetimeoffset NULL,
                [CreatedAt]        datetimeoffset NOT NULL,
                [EditedAt]         datetimeoffset NULL,
                CONSTRAINT [PK_review] PRIMARY KEY ([Id])
            );
            CREATE UNIQUE INDEX [IX_review_BusinessId_AccountId] ON [review] ([BusinessId], [AccountId]);
            CREATE INDEX [IX_review_AccountId] ON [review] ([AccountId]);
        END
        """;

    /// <summary>
    /// Placements by year, success stories, what a consultant's service adds,
    /// and the latest placement figure kept on the profile.
    /// </summary>
    public const string EducationAdvanced = """
        IF COL_LENGTH('education_course', 'ServiceKind') IS NULL
            ALTER TABLE [education_course] ADD [ServiceKind] nvarchar(16) NULL;
        IF COL_LENGTH('education_course', 'VisaType') IS NULL
            ALTER TABLE [education_course] ADD [VisaType] nvarchar(80) NULL;
        IF COL_LENGTH('education_course', 'Countries') IS NULL
            ALTER TABLE [education_course] ADD [Countries] nvarchar(600) NULL;
        IF COL_LENGTH('education_course', 'Process') IS NULL
            ALTER TABLE [education_course] ADD [Process] nvarchar(2000) NULL;
        IF COL_LENGTH('education_course', 'Timeline') IS NULL
            ALTER TABLE [education_course] ADD [Timeline] nvarchar(120) NULL;

        IF COL_LENGTH('education_profile', 'PlacementPercent') IS NULL
            ALTER TABLE [education_profile] ADD [PlacementPercent] decimal(5,2) NULL;
        IF COL_LENGTH('education_profile', 'PlacementYear') IS NULL
            ALTER TABLE [education_profile] ADD [PlacementYear] int NULL;

        IF OBJECT_ID('education_placement') IS NULL
        BEGIN
            CREATE TABLE [education_placement] (
                [Id]             uniqueidentifier NOT NULL CONSTRAINT [PK_education_placement] PRIMARY KEY,
                [BusinessId]     uniqueidentifier NOT NULL,
                [Year]           int NOT NULL,
                [TotalStudents]  int NULL,
                [Placed]         int NULL,
                [PlacedPercent]  decimal(5,2) NULL,
                [HighestPackage] decimal(8,2) NULL,
                [AveragePackage] decimal(8,2) NULL,
                [LowestPackage]  decimal(8,2) NULL,
                [Recruiters]     nvarchar(1500) NULL,
                [Roles]          nvarchar(800) NULL,
                [InternshipNote] nvarchar(500) NULL,
                [ProofUrl]       nvarchar(1024) NULL,
                [Status]         nvarchar(16) NOT NULL,
                [ReviewNote]     nvarchar(300) NULL,
                [VerifiedAt]     datetimeoffset NULL,
                [VerifiedBy]     uniqueidentifier NULL,
                [CreatedAt]      datetimeoffset NOT NULL,
                [UpdatedAt]      datetimeoffset NOT NULL
            );
            CREATE UNIQUE INDEX [IX_education_placement_BusinessId_Year] ON [education_placement] ([BusinessId], [Year]);
        END

        IF OBJECT_ID('education_story') IS NULL
        BEGIN
            CREATE TABLE [education_story] (
                [Id]           uniqueidentifier NOT NULL CONSTRAINT [PK_education_story] PRIMARY KEY,
                [BusinessId]   uniqueidentifier NOT NULL,
                [Name]         nvarchar(120) NOT NULL,
                [Course]       nvarchar(160) NULL,
                [Organisation] nvarchar(160) NULL,
                [Outcome]      nvarchar(160) NULL,
                [PhotoUrl]     nvarchar(1024) NULL,
                [Text]         nvarchar(1000) NULL,
                [Year]         int NULL,
                [SortOrder]    int NOT NULL,
                [CreatedAt]    datetimeoffset NOT NULL
            );
            CREATE INDEX [IX_education_story_BusinessId] ON [education_story] ([BusinessId]);
        END
        """;

    /// <summary>Admission applications, the files attached to them, and each one's history.</summary>
    public const string EducationApplications = """
        IF OBJECT_ID('education_application') IS NULL
        BEGIN
            CREATE TABLE [education_application] (
                [Id]                      uniqueidentifier NOT NULL CONSTRAINT [PK_education_application] PRIMARY KEY,
                [BusinessId]              uniqueidentifier NOT NULL,
                [AccountId]               uniqueidentifier NOT NULL,
                [CourseId]                uniqueidentifier NULL,
                [CourseName]              nvarchar(160) NOT NULL,
                [Status]                  nvarchar(16) NOT NULL,
                [Number]                  int NULL,
                [StudentName]             nvarchar(120) NULL,
                [DateOfBirth]             date NULL,
                [Gender]                  nvarchar(16) NULL,
                [Phone]                   nvarchar(24) NULL,
                [Email]                   nvarchar(256) NULL,
                [Address]                 nvarchar(400) NULL,
                [PhotoUrl]                nvarchar(1024) NULL,
                [ParentName]              nvarchar(120) NULL,
                [ParentRelation]          nvarchar(40) NULL,
                [ParentPhone]             nvarchar(24) NULL,
                [ParentOccupation]        nvarchar(120) NULL,
                [Qualification]           nvarchar(160) NULL,
                [PreviousInstitution]     nvarchar(200) NULL,
                [Board]                   nvarchar(80) NULL,
                [Marks]                   nvarchar(40) NULL,
                [YearOfPassing]           int NULL,
                [Statement]               nvarchar(1000) NULL,
                [RegistrationFee]         decimal(12,2) NULL,
                [PayMethod]               nvarchar(16) NULL,
                [PayRef]                  nvarchar(64) NULL,
                [ReceiptUrl]              nvarchar(1024) NULL,
                [ReceiptHash]             nvarchar(64) NULL,
                [PaidAt]                  datetimeoffset NULL,
                [PaymentConfirmedAt]      datetimeoffset NULL,
                [InvoiceId]               uniqueidentifier NULL,
                [InterviewAt]             datetimeoffset NULL,
                [InterviewNote]           nvarchar(400) NULL,
                [InterviewReminderSentAt] datetimeoffset NULL,
                [OwnerNote]               nvarchar(400) NULL,
                [SubmittedAt]             datetimeoffset NULL,
                [CreatedAt]               datetimeoffset NOT NULL,
                [UpdatedAt]               datetimeoffset NOT NULL
            );
            CREATE INDEX [IX_education_application_BusinessId_Status] ON [education_application] ([BusinessId], [Status]);
            CREATE INDEX [IX_education_application_AccountId] ON [education_application] ([AccountId]);
            CREATE INDEX [IX_education_application_PayRef] ON [education_application] ([PayRef]);
        END

        IF OBJECT_ID('education_application_document') IS NULL
        BEGIN
            CREATE TABLE [education_application_document] (
                [Id]            uniqueidentifier NOT NULL CONSTRAINT [PK_education_application_document] PRIMARY KEY,
                [ApplicationId] uniqueidentifier NOT NULL,
                [Kind]          nvarchar(16) NOT NULL,
                [Name]          nvarchar(160) NOT NULL,
                [Url]           nvarchar(1024) NOT NULL,
                [CreatedAt]     datetimeoffset NOT NULL
            );
            CREATE INDEX [IX_education_application_document_ApplicationId] ON [education_application_document] ([ApplicationId]);
        END

        IF OBJECT_ID('education_application_event') IS NULL
        BEGIN
            CREATE TABLE [education_application_event] (
                [Id]            bigint IDENTITY(1,1) NOT NULL CONSTRAINT [PK_education_application_event] PRIMARY KEY,
                [ApplicationId] uniqueidentifier NOT NULL,
                [Status]        nvarchar(16) NOT NULL,
                [Note]          nvarchar(500) NULL,
                [By]            nvarchar(16) NOT NULL,
                [CreatedAt]     datetimeoffset NOT NULL
            );
            CREATE INDEX [IX_education_application_event_ApplicationId] ON [education_application_event] ([ApplicationId]);
        END
        """;

    /// <summary>
    /// CorHub's one-time approval of a business, and the log of it.
    ///
    /// The status column goes in last, and with it — once only — every provider
    /// already published or verified is taken as approved, so nothing that is
    /// live disappears on the day the rule arrives.
    /// </summary>
    public const string BusinessApproval = """
        IF COL_LENGTH('business', 'ApprovalNote') IS NULL
            ALTER TABLE [business] ADD [ApprovalNote] nvarchar(400) NULL;
        IF COL_LENGTH('business', 'ApprovalSubmittedAt') IS NULL
            ALTER TABLE [business] ADD [ApprovalSubmittedAt] datetimeoffset NULL;
        IF COL_LENGTH('business', 'ApprovalDecidedAt') IS NULL
            ALTER TABLE [business] ADD [ApprovalDecidedAt] datetimeoffset NULL;
        IF COL_LENGTH('business', 'ApprovalDecidedBy') IS NULL
            ALTER TABLE [business] ADD [ApprovalDecidedBy] uniqueidentifier NULL;

        IF COL_LENGTH('business', 'ApprovalStatus') IS NULL
        BEGIN
            ALTER TABLE [business] ADD [ApprovalStatus] nvarchar(16) NOT NULL
                CONSTRAINT [DF_business_ApprovalStatus] DEFAULT 'none';

            EXEC(N'UPDATE b
                   SET b.ApprovalStatus = ''approved'', b.ApprovalDecidedAt = SYSDATETIMEOFFSET()
                   FROM [business] b
                   WHERE b.IsVerified = 1
                      OR EXISTS (SELECT 1 FROM [education_profile] p WHERE p.BusinessId = b.Id AND p.IsPublished = 1)');
        END

        IF OBJECT_ID('business_approval_event') IS NULL
        BEGIN
            CREATE TABLE [business_approval_event] (
                [Id]         bigint IDENTITY(1,1) NOT NULL CONSTRAINT [PK_business_approval_event] PRIMARY KEY,
                [BusinessId] uniqueidentifier NOT NULL,
                [Status]     nvarchar(16) NOT NULL,
                [Note]       nvarchar(400) NULL,
                [ActorId]    uniqueidentifier NULL,
                [ActorName]  nvarchar(120) NOT NULL,
                [ActorRole]  nvarchar(16) NOT NULL,
                [CreatedAt]  datetimeoffset NOT NULL
            );
            CREATE INDEX [IX_business_approval_event_BusinessId] ON [business_approval_event] ([BusinessId]);
        END
        """;

    /// <summary>
    /// What the Education upload page adds to a course: the catalogue service it
    /// was added under, trainers, live projects, placement support, the fee
    /// options and its pictures.
    /// </summary>
    public const string EducationCourseDetails = """
        IF COL_LENGTH('education_course', 'CatalogueServiceId') IS NULL
            ALTER TABLE [education_course] ADD [CatalogueServiceId] int NULL;
        IF COL_LENGTH('education_course', 'Trainers') IS NULL
            ALTER TABLE [education_course] ADD [Trainers] int NULL;
        IF COL_LENGTH('education_course', 'LiveProjects') IS NULL
            ALTER TABLE [education_course] ADD [LiveProjects] bit NULL;
        IF COL_LENGTH('education_course', 'LiveProjectsNote') IS NULL
            ALTER TABLE [education_course] ADD [LiveProjectsNote] nvarchar(400) NULL;
        IF COL_LENGTH('education_course', 'PlacementSupport') IS NULL
            ALTER TABLE [education_course] ADD [PlacementSupport] bit NULL;
        IF COL_LENGTH('education_course', 'FeePlans') IS NULL
            ALTER TABLE [education_course] ADD [FeePlans] nvarchar(800) NULL;
        IF COL_LENGTH('education_course', 'Photos') IS NULL
            ALTER TABLE [education_course] ADD [Photos] nvarchar(1600) NULL;
        """;

    /// <summary>
    /// Sub-type for "schools" Education businesses: "school", "college",
    /// "tuition-centre" or "individual-tutor".
    /// </summary>
    public const string EducationSubType =
        "IF COL_LENGTH('business', 'EduSubType') IS NULL " +
        "ALTER TABLE [business] ADD [EduSubType] nvarchar(24) NULL;";

    /// <summary>
    /// My Training & Career: multi-role profile columns, extended course/batch fields,
    /// job vacancies, candidate job applications, and career/resume service requests.
    /// </summary>
    public const string TrainingAndCareer = """
        IF COL_LENGTH('education_profile', 'TrainingRolesCsv') IS NULL
            ALTER TABLE [education_profile] ADD [TrainingRolesCsv] nvarchar(200) NULL;
        IF COL_LENGTH('education_profile', 'RegistrationNumber') IS NULL
            ALTER TABLE [education_profile] ADD [RegistrationNumber] nvarchar(80) NULL;
        IF COL_LENGTH('education_profile', 'Country') IS NULL
            ALTER TABLE [education_profile] ADD [Country] nvarchar(80) NULL;
        IF COL_LENGTH('education_profile', 'State') IS NULL
            ALTER TABLE [education_profile] ADD [State] nvarchar(80) NULL;
        IF COL_LENGTH('education_profile', 'District') IS NULL
            ALTER TABLE [education_profile] ADD [District] nvarchar(80) NULL;
        IF COL_LENGTH('education_profile', 'PinCode') IS NULL
            ALTER TABLE [education_profile] ADD [PinCode] nvarchar(16) NULL;
        IF COL_LENGTH('education_profile', 'ServiceLocations') IS NULL
            ALTER TABLE [education_profile] ADD [ServiceLocations] nvarchar(400) NULL;

        IF COL_LENGTH('education_course', 'CourseLevel') IS NULL
            ALTER TABLE [education_course] ADD [CourseLevel] nvarchar(40) NULL;
        IF COL_LENGTH('education_course', 'Syllabus') IS NULL
            ALTER TABLE [education_course] ADD [Syllabus] nvarchar(max) NULL;
        IF COL_LENGTH('education_course', 'LearningOutcomes') IS NULL
            ALTER TABLE [education_course] ADD [LearningOutcomes] nvarchar(1200) NULL;
        IF COL_LENGTH('education_course', 'DiscountFee') IS NULL
            ALTER TABLE [education_course] ADD [DiscountFee] decimal(12,2) NULL;
        IF COL_LENGTH('education_course', 'CertificateAvailable') IS NULL
            ALTER TABLE [education_course] ADD [CertificateAvailable] bit NULL;
        IF COL_LENGTH('education_course', 'BrochureUrl') IS NULL
            ALTER TABLE [education_course] ADD [BrochureUrl] nvarchar(500) NULL;
        IF COL_LENGTH('education_course', 'VideoUrl') IS NULL
            ALTER TABLE [education_course] ADD [VideoUrl] nvarchar(500) NULL;
        IF COL_LENGTH('education_course', 'TrainerName') IS NULL
            ALTER TABLE [education_course] ADD [TrainerName] nvarchar(120) NULL;

        IF COL_LENGTH('education_batch', 'BatchFee') IS NULL
            ALTER TABLE [education_batch] ADD [BatchFee] decimal(12,2) NULL;
        IF COL_LENGTH('education_batch', 'Description') IS NULL
            ALTER TABLE [education_batch] ADD [Description] nvarchar(600) NULL;

        IF OBJECT_ID('job_vacancy') IS NULL
        BEGIN
            CREATE TABLE [job_vacancy] (
                [Id]                    uniqueidentifier NOT NULL CONSTRAINT [PK_job_vacancy] PRIMARY KEY,
                [BusinessId]            uniqueidentifier NOT NULL,
                [JobTitle]              nvarchar(160) NOT NULL,
                [CategoryId]            nvarchar(64) NULL,
                [Subcategory]           nvarchar(120) NULL,
                [CompanyName]           nvarchar(160) NULL,
                [CompanyDescription]    nvarchar(max) NULL,
                [JobDescription]        nvarchar(max) NULL,
                [RequiredQualification] nvarchar(200) NULL,
                [RequiredSkills]        nvarchar(500) NULL,
                [ExperienceRange]       nvarchar(60) NULL,
                [SalaryRange]           nvarchar(80) NULL,
                [Country]               nvarchar(80) NULL,
                [State]                 nvarchar(80) NULL,
                [City]                  nvarchar(80) NULL,
                [JobType]               nvarchar(24) NOT NULL,
                [WorkMode]              nvarchar(24) NOT NULL,
                [Vacancies]             int NULL,
                [ApplicationDeadline]   date NULL,
                [ContactDetails]        nvarchar(240) NULL,
                [Status]                nvarchar(16) NOT NULL,
                [CreatedAt]             datetimeoffset NOT NULL,
                [UpdatedAt]             datetimeoffset NOT NULL
            );
            CREATE INDEX [IX_job_vacancy_BusinessId_Status] ON [job_vacancy] ([BusinessId], [Status]);
            CREATE INDEX [IX_job_vacancy_CategoryId_Status] ON [job_vacancy] ([CategoryId], [Status]);
        END

        IF OBJECT_ID('job_application') IS NULL
        BEGIN
            CREATE TABLE [job_application] (
                [Id]              uniqueidentifier NOT NULL CONSTRAINT [PK_job_application] PRIMARY KEY,
                [JobVacancyId]    uniqueidentifier NOT NULL,
                [BusinessId]      uniqueidentifier NOT NULL,
                [AccountId]       uniqueidentifier NOT NULL,
                [Number]          int NULL,
                [CandidateName]   nvarchar(120) NOT NULL,
                [Email]           nvarchar(160) NULL,
                [Mobile]          nvarchar(24) NULL,
                [Qualification]   nvarchar(160) NULL,
                [Experience]      nvarchar(80) NULL,
                [Skills]          nvarchar(400) NULL,
                [CurrentLocation] nvarchar(120) NULL,
                [ExpectedSalary]  nvarchar(80) NULL,
                [ResumeUrl]       nvarchar(500) NULL,
                [CoverLetter]     nvarchar(max) NULL,
                [Status]          nvarchar(20) NOT NULL,
                [OwnerNote]       nvarchar(500) NULL,
                [InterviewAt]     datetimeoffset NULL,
                [AppliedAt]       datetimeoffset NOT NULL,
                [UpdatedAt]       datetimeoffset NOT NULL
            );
            CREATE INDEX [IX_job_application_BusinessId_Status] ON [job_application] ([BusinessId], [Status]);
            CREATE INDEX [IX_job_application_JobVacancyId_Status] ON [job_application] ([JobVacancyId], [Status]);
            CREATE INDEX [IX_job_application_AccountId] ON [job_application] ([AccountId]);
        END

        IF OBJECT_ID('career_service_request') IS NULL
        BEGIN
            CREATE TABLE [career_service_request] (
                [Id]              uniqueidentifier NOT NULL CONSTRAINT [PK_career_service_request] PRIMARY KEY,
                [BusinessId]      uniqueidentifier NOT NULL,
                [AccountId]       uniqueidentifier NOT NULL,
                [CourseId]        uniqueidentifier NULL,
                [ServiceKind]     nvarchar(24) NOT NULL,
                [ServiceName]     nvarchar(160) NOT NULL,
                [CustomerName]    nvarchar(120) NOT NULL,
                [CustomerPhone]   nvarchar(24) NULL,
                [CustomerEmail]   nvarchar(160) NULL,
                [DeliveryMode]    nvarchar(32) NULL,
                [PreferredDate]   date NULL,
                [PreferredTiming] nvarchar(80) NULL,
                [ResumeUrl]       nvarchar(500) NULL,
                [Notes]           nvarchar(max) NULL,
                [OwnerNote]       nvarchar(500) NULL,
                [Status]          nvarchar(20) NOT NULL,
                [CreatedAt]       datetimeoffset NOT NULL,
                [UpdatedAt]       datetimeoffset NOT NULL
            );
            CREATE INDEX [IX_career_service_request_BusinessId_Status] ON [career_service_request] ([BusinessId], [Status]);
            CREATE INDEX [IX_career_service_request_AccountId] ON [career_service_request] ([AccountId]);
        END
        """;
}
