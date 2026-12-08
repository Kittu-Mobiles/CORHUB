IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [account] (
        [Id] uniqueidentifier NOT NULL,
        [Email] nvarchar(256) NOT NULL,
        [PasswordHash] nvarchar(256) NOT NULL,
        [FullName] nvarchar(160) NOT NULL,
        [Phone] nvarchar(32) NULL,
        [Role] nvarchar(32) NOT NULL,
        [Initials] nvarchar(4) NULL,
        [Colour] nvarchar(16) NULL,
        [IsActive] bit NOT NULL,
        [LastLoginAt] datetimeoffset NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_account] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [city] (
        [Id] nvarchar(48) NOT NULL,
        [Name] nvarchar(80) NOT NULL,
        [State] nvarchar(80) NOT NULL,
        [Landmark] nvarchar(32) NULL,
        [IsActive] bit NOT NULL,
        [SortOrder] int NOT NULL,
        CONSTRAINT [PK_city] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [moderation_event] (
        [Id] bigint NOT NULL IDENTITY,
        [Entity] nvarchar(32) NOT NULL,
        [EntityId] uniqueidentifier NOT NULL,
        [FromStatus] nvarchar(32) NULL,
        [ToStatus] nvarchar(32) NOT NULL,
        [ActorId] uniqueidentifier NULL,
        [Reason] nvarchar(500) NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_moderation_event] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [service_group] (
        [Id] nvarchar(32) NOT NULL,
        [Name] nvarchar(80) NOT NULL,
        [Blurb] nvarchar(max) NULL,
        [Icon] nvarchar(max) NULL,
        [Accent] nvarchar(max) NULL,
        [Tint] nvarchar(max) NULL,
        [LineColour] nvarchar(max) NULL,
        [SortOrder] int NOT NULL,
        CONSTRAINT [PK_service_group] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [business] (
        [Id] uniqueidentifier NOT NULL,
        [OwnerId] uniqueidentifier NOT NULL,
        [TradeName] nvarchar(160) NOT NULL,
        [Tagline] nvarchar(240) NULL,
        [About] nvarchar(max) NULL,
        [TradingSince] smallint NULL,
        [Phone] nvarchar(32) NULL,
        [Email] nvarchar(256) NULL,
        [Whatsapp] nvarchar(32) NULL,
        [Address] nvarchar(max) NULL,
        [Colour] nvarchar(16) NULL,
        [Initials] nvarchar(4) NULL,
        [IsVerified] bit NOT NULL,
        [VerifiedAt] datetimeoffset NULL,
        [VerifiedBy] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_business] PRIMARY KEY ([Id]),
        CONSTRAINT [ck_business_since] CHECK ([TradingSince] IS NULL OR ([TradingSince] BETWEEN 1900 AND 2100)),
        CONSTRAINT [FK_business_account_OwnerId] FOREIGN KEY ([OwnerId]) REFERENCES [account] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [service_section] (
        [Id] bigint NOT NULL IDENTITY,
        [GroupId] nvarchar(32) NOT NULL,
        [Name] nvarchar(120) NOT NULL,
        [Tagline] nvarchar(max) NULL,
        [BandStyle] nvarchar(max) NULL,
        [SortOrder] int NOT NULL,
        CONSTRAINT [PK_service_section] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_service_section_service_group_GroupId] FOREIGN KEY ([GroupId]) REFERENCES [service_group] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [business_city] (
        [BusinessId] uniqueidentifier NOT NULL,
        [CityId] nvarchar(48) NOT NULL,
        CONSTRAINT [PK_business_city] PRIMARY KEY ([BusinessId], [CityId]),
        CONSTRAINT [FK_business_city_business_BusinessId] FOREIGN KEY ([BusinessId]) REFERENCES [business] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_business_city_city_CityId] FOREIGN KEY ([CityId]) REFERENCES [city] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [business_document] (
        [Id] bigint NOT NULL IDENTITY,
        [BusinessId] uniqueidentifier NOT NULL,
        [Name] nvarchar(240) NOT NULL,
        [Kind] nvarchar(64) NULL,
        [ByteSize] bigint NULL,
        [Url] nvarchar(1024) NOT NULL,
        [UploadedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_business_document] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_business_document_business_BusinessId] FOREIGN KEY ([BusinessId]) REFERENCES [business] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [business_hours] (
        [BusinessId] uniqueidentifier NOT NULL,
        [Day] nvarchar(32) NOT NULL,
        [Opens] time NULL,
        [Closes] time NULL,
        [IsClosed] bit NOT NULL,
        CONSTRAINT [PK_business_hours] PRIMARY KEY ([BusinessId], [Day]),
        CONSTRAINT [ck_business_hours_present] CHECK ([IsClosed] = 1 OR ([Opens] IS NOT NULL AND [Closes] IS NOT NULL)),
        CONSTRAINT [FK_business_hours_business_BusinessId] FOREIGN KEY ([BusinessId]) REFERENCES [business] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [business_locality] (
        [Id] bigint NOT NULL IDENTITY,
        [BusinessId] uniqueidentifier NOT NULL,
        [CityId] nvarchar(max) NULL,
        [Name] nvarchar(120) NOT NULL,
        CONSTRAINT [PK_business_locality] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_business_locality_business_BusinessId] FOREIGN KEY ([BusinessId]) REFERENCES [business] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [business_photo] (
        [Id] bigint NOT NULL IDENTITY,
        [BusinessId] uniqueidentifier NOT NULL,
        [Url] nvarchar(1024) NOT NULL,
        [AltText] nvarchar(max) NULL,
        [SortOrder] int NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_business_photo] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_business_photo_business_BusinessId] FOREIGN KEY ([BusinessId]) REFERENCES [business] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [property] (
        [Id] uniqueidentifier NOT NULL,
        [BusinessId] uniqueidentifier NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [Category] nvarchar(32) NOT NULL,
        [Listing] nvarchar(32) NOT NULL,
        [Price] decimal(14,2) NOT NULL,
        [Locality] nvarchar(120) NULL,
        [CityId] nvarchar(48) NOT NULL,
        [Area] decimal(12,2) NULL,
        [AreaUnit] nvarchar(32) NULL,
        [Beds] smallint NULL,
        [Baths] smallint NULL,
        [Furnishing] nvarchar(64) NULL,
        [Facing] nvarchar(32) NULL,
        [Approval] nvarchar(64) NULL,
        [Seats] smallint NULL,
        [Description] nvarchar(max) NULL,
        [Status] nvarchar(32) NOT NULL,
        [CoverFrom] nvarchar(16) NULL,
        [CoverTo] nvarchar(16) NULL,
        [ViewCount] int NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_property] PRIMARY KEY ([Id]),
        CONSTRAINT [ck_property_coworking_is_rental] CHECK ([Category] <> 'Coworking' OR [Listing] = 'Rent'),
        CONSTRAINT [ck_property_price] CHECK ([Price] >= 0),
        CONSTRAINT [ck_property_seats_only_coworking] CHECK ([Seats] IS NULL OR [Category] = 'Coworking'),
        CONSTRAINT [FK_property_business_BusinessId] FOREIGN KEY ([BusinessId]) REFERENCES [business] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_property_city_CityId] FOREIGN KEY ([CityId]) REFERENCES [city] ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [service_category] (
        [Id] nvarchar(64) NOT NULL,
        [GroupId] nvarchar(32) NOT NULL,
        [SectionId] bigint NOT NULL,
        [Name] nvarchar(120) NOT NULL,
        [Tagline] nvarchar(max) NULL,
        [Icon] nvarchar(max) NULL,
        [IsFeatured] bit NOT NULL,
        [TileLabel] nvarchar(max) NULL,
        [Route] nvarchar(max) NULL,
        [SortOrder] int NOT NULL,
        CONSTRAINT [PK_service_category] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_service_category_service_group_GroupId] FOREIGN KEY ([GroupId]) REFERENCES [service_group] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_service_category_service_section_SectionId] FOREIGN KEY ([SectionId]) REFERENCES [service_section] ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [property_amenity] (
        [PropertyId] uniqueidentifier NOT NULL,
        [Amenity] nvarchar(120) NOT NULL,
        CONSTRAINT [PK_property_amenity] PRIMARY KEY ([PropertyId], [Amenity]),
        CONSTRAINT [FK_property_amenity_property_PropertyId] FOREIGN KEY ([PropertyId]) REFERENCES [property] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [property_document] (
        [Id] bigint NOT NULL IDENTITY,
        [PropertyId] uniqueidentifier NOT NULL,
        [Name] nvarchar(240) NOT NULL,
        [Kind] nvarchar(64) NULL,
        [ByteSize] bigint NULL,
        [Url] nvarchar(1024) NOT NULL,
        [UploadedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_property_document] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_property_document_property_PropertyId] FOREIGN KEY ([PropertyId]) REFERENCES [property] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [property_image] (
        [Id] bigint NOT NULL IDENTITY,
        [PropertyId] uniqueidentifier NOT NULL,
        [Url] nvarchar(1024) NOT NULL,
        [AltText] nvarchar(max) NULL,
        [SortOrder] int NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_property_image] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_property_image_property_PropertyId] FOREIGN KEY ([PropertyId]) REFERENCES [property] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [business_category] (
        [Id] bigint NOT NULL IDENTITY,
        [BusinessId] uniqueidentifier NOT NULL,
        [CategoryId] nvarchar(64) NOT NULL,
        [PriceFrom] decimal(12,2) NULL,
        [PriceUnit] nvarchar(48) NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_business_category] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_business_category_business_BusinessId] FOREIGN KEY ([BusinessId]) REFERENCES [business] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_business_category_service_category_CategoryId] FOREIGN KEY ([CategoryId]) REFERENCES [service_category] ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [catalogue_service] (
        [Id] bigint NOT NULL IDENTITY,
        [CategoryId] nvarchar(64) NOT NULL,
        [Name] nvarchar(160) NOT NULL,
        [SortOrder] int NOT NULL,
        CONSTRAINT [PK_catalogue_service] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_catalogue_service_service_category_CategoryId] FOREIGN KEY ([CategoryId]) REFERENCES [service_category] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [business_category_service] (
        [BusinessCategoryId] bigint NOT NULL,
        [ServiceId] bigint NOT NULL,
        CONSTRAINT [PK_business_category_service] PRIMARY KEY ([BusinessCategoryId], [ServiceId]),
        CONSTRAINT [FK_business_category_service_business_category_BusinessCategoryId] FOREIGN KEY ([BusinessCategoryId]) REFERENCES [business_category] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_business_category_service_catalogue_service_ServiceId] FOREIGN KEY ([ServiceId]) REFERENCES [catalogue_service] ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [lead] (
        [Id] uniqueidentifier NOT NULL,
        [CustomerId] uniqueidentifier NULL,
        [CustomerName] nvarchar(160) NOT NULL,
        [CustomerPhone] nvarchar(32) NOT NULL,
        [CustomerEmail] nvarchar(256) NULL,
        [CityId] nvarchar(450) NOT NULL,
        [Locality] nvarchar(120) NULL,
        [Origin] nvarchar(32) NOT NULL,
        [GroupId] nvarchar(max) NULL,
        [CategoryId] nvarchar(64) NULL,
        [ServiceId] bigint NULL,
        [ListingId] uniqueidentifier NULL,
        [PropertyId] uniqueidentifier NULL,
        [Requirement] nvarchar(max) NOT NULL,
        [BudgetNote] nvarchar(160) NULL,
        [Urgency] nvarchar(32) NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_lead] PRIMARY KEY ([Id]),
        CONSTRAINT [ck_lead_origin_target] CHECK (([Origin] = 'Property' AND [PropertyId] IS NOT NULL) OR ([Origin] = 'ServiceListing' AND [ListingId] IS NOT NULL) OR ([Origin] = 'Category' AND [CategoryId] IS NOT NULL)),
        CONSTRAINT [FK_lead_account_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [account] ([Id]) ON DELETE SET NULL,
        CONSTRAINT [FK_lead_catalogue_service_ServiceId] FOREIGN KEY ([ServiceId]) REFERENCES [catalogue_service] ([Id]),
        CONSTRAINT [FK_lead_service_category_CategoryId] FOREIGN KEY ([CategoryId]) REFERENCES [service_category] ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [service_listing] (
        [Id] uniqueidentifier NOT NULL,
        [BusinessId] uniqueidentifier NOT NULL,
        [GroupId] nvarchar(max) NOT NULL,
        [CategoryId] nvarchar(64) NOT NULL,
        [ServiceId] bigint NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [Description] nvarchar(max) NOT NULL,
        [Price] decimal(12,2) NULL,
        [PriceUnit] nvarchar(48) NULL,
        [Pricing] nvarchar(32) NOT NULL,
        [CityId] nvarchar(48) NOT NULL,
        [Status] nvarchar(32) NOT NULL,
        [ViewCount] int NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_service_listing] PRIMARY KEY ([Id]),
        CONSTRAINT [ck_service_listing_price_present] CHECK ([Pricing] = 'Quote' OR [Price] IS NOT NULL),
        CONSTRAINT [FK_service_listing_business_BusinessId] FOREIGN KEY ([BusinessId]) REFERENCES [business] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_service_listing_catalogue_service_ServiceId] FOREIGN KEY ([ServiceId]) REFERENCES [catalogue_service] ([Id]),
        CONSTRAINT [FK_service_listing_city_CityId] FOREIGN KEY ([CityId]) REFERENCES [city] ([Id]),
        CONSTRAINT [FK_service_listing_service_category_CategoryId] FOREIGN KEY ([CategoryId]) REFERENCES [service_category] ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [lead_recipient] (
        [Id] uniqueidentifier NOT NULL,
        [LeadId] uniqueidentifier NOT NULL,
        [BusinessId] uniqueidentifier NOT NULL,
        [Status] nvarchar(32) NOT NULL,
        [IsSeen] bit NOT NULL,
        [SeenAt] datetimeoffset NULL,
        [RespondedAt] datetimeoffset NULL,
        [ClosedAt] datetimeoffset NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_lead_recipient] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_lead_recipient_business_BusinessId] FOREIGN KEY ([BusinessId]) REFERENCES [business] ([Id]),
        CONSTRAINT [FK_lead_recipient_lead_LeadId] FOREIGN KEY ([LeadId]) REFERENCES [lead] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [service_listing_highlight] (
        [Id] bigint NOT NULL IDENTITY,
        [ListingId] uniqueidentifier NOT NULL,
        [Text] nvarchar(160) NOT NULL,
        [SortOrder] int NOT NULL,
        CONSTRAINT [PK_service_listing_highlight] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_service_listing_highlight_service_listing_ListingId] FOREIGN KEY ([ListingId]) REFERENCES [service_listing] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [service_listing_image] (
        [Id] bigint NOT NULL IDENTITY,
        [ListingId] uniqueidentifier NOT NULL,
        [Url] nvarchar(1024) NOT NULL,
        [AltText] nvarchar(max) NULL,
        [SortOrder] int NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_service_listing_image] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_service_listing_image_service_listing_ListingId] FOREIGN KEY ([ListingId]) REFERENCES [service_listing] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [service_listing_locality] (
        [ListingId] uniqueidentifier NOT NULL,
        [Name] nvarchar(120) NOT NULL,
        CONSTRAINT [PK_service_listing_locality] PRIMARY KEY ([ListingId], [Name]),
        CONSTRAINT [FK_service_listing_locality_service_listing_ListingId] FOREIGN KEY ([ListingId]) REFERENCES [service_listing] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE TABLE [lead_note] (
        [Id] bigint NOT NULL IDENTITY,
        [LeadRecipientId] uniqueidentifier NOT NULL,
        [AuthorId] uniqueidentifier NULL,
        [Body] nvarchar(max) NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_lead_note] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_lead_note_lead_recipient_LeadRecipientId] FOREIGN KEY ([LeadRecipientId]) REFERENCES [lead_recipient] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_account_Email] ON [account] ([Email]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_business_OwnerId] ON [business] ([OwnerId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_business_category_BusinessId_CategoryId] ON [business_category] ([BusinessId], [CategoryId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_business_category_CategoryId] ON [business_category] ([CategoryId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_business_category_service_ServiceId] ON [business_category_service] ([ServiceId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_business_city_CityId] ON [business_city] ([CityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_business_document_BusinessId] ON [business_document] ([BusinessId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_business_locality_BusinessId_Name] ON [business_locality] ([BusinessId], [Name]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_business_photo_BusinessId_SortOrder] ON [business_photo] ([BusinessId], [SortOrder]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_catalogue_service_CategoryId_Name] ON [catalogue_service] ([CategoryId], [Name]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_lead_CategoryId_CityId] ON [lead] ([CategoryId], [CityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_lead_CreatedAt] ON [lead] ([CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_lead_CustomerId] ON [lead] ([CustomerId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_lead_ServiceId] ON [lead] ([ServiceId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_lead_note_LeadRecipientId_CreatedAt] ON [lead_note] ([LeadRecipientId], [CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_lead_recipient_BusinessId_Status_CreatedAt] ON [lead_recipient] ([BusinessId], [Status], [CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_lead_recipient_LeadId_BusinessId] ON [lead_recipient] ([LeadId], [BusinessId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_moderation_event_Entity_EntityId_CreatedAt] ON [moderation_event] ([Entity], [EntityId], [CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_property_BusinessId] ON [property] ([BusinessId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_property_CityId] ON [property] ([CityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_property_Status_Category_CityId] ON [property] ([Status], [Category], [CityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_property_document_PropertyId] ON [property_document] ([PropertyId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_property_image_PropertyId_SortOrder] ON [property_image] ([PropertyId], [SortOrder]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_service_category_GroupId] ON [service_category] ([GroupId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_service_category_SectionId] ON [service_category] ([SectionId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_service_listing_BusinessId] ON [service_listing] ([BusinessId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_service_listing_CategoryId] ON [service_listing] ([CategoryId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_service_listing_CityId] ON [service_listing] ([CityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_service_listing_ServiceId] ON [service_listing] ([ServiceId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_service_listing_Status_CategoryId_CityId] ON [service_listing] ([Status], [CategoryId], [CityId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_service_listing_highlight_ListingId] ON [service_listing_highlight] ([ListingId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_service_listing_image_ListingId_SortOrder] ON [service_listing_image] ([ListingId], [SortOrder]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_service_section_GroupId_Name] ON [service_section] ([GroupId], [Name]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260908113622_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260908113622_InitialCreate', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909065534_PlatformSettings'
)
BEGIN
    CREATE TABLE [platform_setting] (
        [Key] nvarchar(120) NOT NULL,
        [Value] nvarchar(400) NOT NULL,
        [UpdatedAt] datetimeoffset NOT NULL,
        [UpdatedBy] uniqueidentifier NULL,
        CONSTRAINT [PK_platform_setting] PRIMARY KEY ([Key])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909065534_PlatformSettings'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260909065534_PlatformSettings', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909072249_ListingStateAndExpenses'
)
BEGIN
    ALTER TABLE [service_listing] ADD [State] nvarchar(32) NOT NULL DEFAULT N'';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909072249_ListingStateAndExpenses'
)
BEGIN
    ALTER TABLE [service_listing] ADD [StateChangedAt] datetimeoffset NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909072249_ListingStateAndExpenses'
)
BEGIN
    ALTER TABLE [property] ADD [ClosedAmount] decimal(14,2) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909072249_ListingStateAndExpenses'
)
BEGIN
    ALTER TABLE [property] ADD [State] nvarchar(32) NOT NULL DEFAULT N'';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909072249_ListingStateAndExpenses'
)
BEGIN
    ALTER TABLE [property] ADD [StateChangedAt] datetimeoffset NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909072249_ListingStateAndExpenses'
)
BEGIN
    CREATE TABLE [expense] (
        [Id] uniqueidentifier NOT NULL,
        [BusinessId] uniqueidentifier NOT NULL,
        [Category] nvarchar(80) NOT NULL,
        [Note] nvarchar(300) NULL,
        [Amount] decimal(14,2) NOT NULL,
        [SpentOn] date NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_expense] PRIMARY KEY ([Id]),
        CONSTRAINT [ck_expense_amount] CHECK ([Amount] > 0),
        CONSTRAINT [FK_expense_business_BusinessId] FOREIGN KEY ([BusinessId]) REFERENCES [business] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909072249_ListingStateAndExpenses'
)
BEGIN
    CREATE INDEX [IX_service_listing_BusinessId_State] ON [service_listing] ([BusinessId], [State]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909072249_ListingStateAndExpenses'
)
BEGIN
    CREATE INDEX [IX_property_BusinessId_State] ON [property] ([BusinessId], [State]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909072249_ListingStateAndExpenses'
)
BEGIN
    CREATE INDEX [IX_expense_BusinessId_SpentOn] ON [expense] ([BusinessId], [SpentOn]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909072249_ListingStateAndExpenses'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260909072249_ListingStateAndExpenses', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909093118_Billing'
)
BEGIN
    CREATE TABLE [invoice] (
        [Id] uniqueidentifier NOT NULL,
        [BusinessId] uniqueidentifier NOT NULL,
        [Number] nvarchar(24) NOT NULL,
        [CustomerName] nvarchar(160) NOT NULL,
        [CustomerPhone] nvarchar(24) NOT NULL,
        [CustomerEmail] nvarchar(256) NULL,
        [CustomerAddress] nvarchar(400) NULL,
        [LeadRecipientId] uniqueidentifier NULL,
        [PropertyId] uniqueidentifier NULL,
        [Note] nvarchar(600) NULL,
        [IssuedOn] date NOT NULL,
        [DueOn] date NULL,
        [TaxPercent] decimal(5,2) NOT NULL,
        [Discount] decimal(14,2) NOT NULL,
        [Status] nvarchar(32) NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_invoice] PRIMARY KEY ([Id]),
        CONSTRAINT [ck_invoice_discount] CHECK ([Discount] >= 0),
        CONSTRAINT [ck_invoice_tax] CHECK ([TaxPercent] >= 0 AND [TaxPercent] <= 100),
        CONSTRAINT [FK_invoice_business_BusinessId] FOREIGN KEY ([BusinessId]) REFERENCES [business] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909093118_Billing'
)
BEGIN
    CREATE TABLE [invoice_line] (
        [Id] bigint NOT NULL IDENTITY,
        [InvoiceId] uniqueidentifier NOT NULL,
        [Description] nvarchar(300) NOT NULL,
        [Quantity] decimal(12,3) NOT NULL,
        [Unit] nvarchar(32) NULL,
        [Rate] decimal(14,2) NOT NULL,
        [SortOrder] int NOT NULL,
        CONSTRAINT [PK_invoice_line] PRIMARY KEY ([Id]),
        CONSTRAINT [ck_invoice_line_qty] CHECK ([Quantity] > 0),
        CONSTRAINT [FK_invoice_line_invoice_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [invoice] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909093118_Billing'
)
BEGIN
    CREATE TABLE [payment] (
        [Id] uniqueidentifier NOT NULL,
        [InvoiceId] uniqueidentifier NOT NULL,
        [Amount] decimal(14,2) NOT NULL,
        [Method] nvarchar(32) NOT NULL,
        [Reference] nvarchar(120) NULL,
        [ReceivedOn] date NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_payment] PRIMARY KEY ([Id]),
        CONSTRAINT [ck_payment_amount] CHECK ([Amount] > 0),
        CONSTRAINT [FK_payment_invoice_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [invoice] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909093118_Billing'
)
BEGIN
    CREATE UNIQUE INDEX [IX_invoice_BusinessId_Number] ON [invoice] ([BusinessId], [Number]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909093118_Billing'
)
BEGIN
    CREATE INDEX [IX_invoice_BusinessId_Status] ON [invoice] ([BusinessId], [Status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909093118_Billing'
)
BEGIN
    CREATE INDEX [IX_invoice_line_InvoiceId] ON [invoice_line] ([InvoiceId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909093118_Billing'
)
BEGIN
    CREATE INDEX [IX_payment_InvoiceId_ReceivedOn] ON [payment] ([InvoiceId], [ReceivedOn]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260909093118_Billing'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260909093118_Billing', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910042711_MediaFiles'
)
BEGIN
    ALTER TABLE [service_listing_image] ADD [MediaId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910042711_MediaFiles'
)
BEGIN
    ALTER TABLE [property_image] ADD [MediaId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910042711_MediaFiles'
)
BEGIN
    CREATE TABLE [media_file] (
        [Id] uniqueidentifier NOT NULL,
        [Kind] nvarchar(24) NOT NULL,
        [BusinessId] uniqueidentifier NULL,
        [UploadedBy] uniqueidentifier NULL,
        [OriginalName] nvarchar(260) NOT NULL,
        [ContentType] nvarchar(120) NOT NULL,
        [ByteSize] bigint NOT NULL,
        [StoragePath] nvarchar(400) NOT NULL,
        [Url] nvarchar(400) NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_media_file] PRIMARY KEY ([Id]),
        CONSTRAINT [ck_media_size] CHECK ([ByteSize] > 0),
        CONSTRAINT [FK_media_file_business_BusinessId] FOREIGN KEY ([BusinessId]) REFERENCES [business] ([Id]) ON DELETE SET NULL
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910042711_MediaFiles'
)
BEGIN
    CREATE INDEX [IX_media_file_BusinessId_Kind] ON [media_file] ([BusinessId], [Kind]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910042711_MediaFiles'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260910042711_MediaFiles', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910050132_Messages'
)
BEGIN
    CREATE TABLE [message_thread] (
        [Id] uniqueidentifier NOT NULL,
        [BusinessId] uniqueidentifier NOT NULL,
        [PropertyId] uniqueidentifier NULL,
        [ListingId] uniqueidentifier NULL,
        [CustomerId] uniqueidentifier NULL,
        [CustomerName] nvarchar(160) NOT NULL,
        [CustomerPhone] nvarchar(24) NOT NULL,
        [CustomerEmail] nvarchar(256) NULL,
        [LastMessageAt] datetimeoffset NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_message_thread] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_message_thread_business_BusinessId] FOREIGN KEY ([BusinessId]) REFERENCES [business] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_message_thread_property_PropertyId] FOREIGN KEY ([PropertyId]) REFERENCES [property] ([Id]),
        CONSTRAINT [FK_message_thread_service_listing_ListingId] FOREIGN KEY ([ListingId]) REFERENCES [service_listing] ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910050132_Messages'
)
BEGIN
    CREATE TABLE [message] (
        [Id] bigint NOT NULL IDENTITY,
        [ThreadId] uniqueidentifier NOT NULL,
        [FromOwner] bit NOT NULL,
        [Body] nvarchar(2000) NOT NULL,
        [ReadAt] datetimeoffset NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_message] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_message_message_thread_ThreadId] FOREIGN KEY ([ThreadId]) REFERENCES [message_thread] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910050132_Messages'
)
BEGIN
    CREATE INDEX [IX_message_ThreadId_CreatedAt] ON [message] ([ThreadId], [CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910050132_Messages'
)
BEGIN
    CREATE INDEX [IX_message_ThreadId_FromOwner_ReadAt] ON [message] ([ThreadId], [FromOwner], [ReadAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910050132_Messages'
)
BEGIN
    CREATE INDEX [IX_message_thread_BusinessId_LastMessageAt] ON [message_thread] ([BusinessId], [LastMessageAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910050132_Messages'
)
BEGIN
    CREATE INDEX [IX_message_thread_BusinessId_ListingId_CustomerPhone] ON [message_thread] ([BusinessId], [ListingId], [CustomerPhone]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910050132_Messages'
)
BEGIN
    CREATE INDEX [IX_message_thread_BusinessId_PropertyId_CustomerPhone] ON [message_thread] ([BusinessId], [PropertyId], [CustomerPhone]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910050132_Messages'
)
BEGIN
    CREATE INDEX [IX_message_thread_ListingId] ON [message_thread] ([ListingId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910050132_Messages'
)
BEGIN
    CREATE INDEX [IX_message_thread_PropertyId] ON [message_thread] ([PropertyId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910050132_Messages'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260910050132_Messages', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910050520_MessagePhoneKey'
)
BEGIN
    DROP INDEX [IX_message_thread_BusinessId_ListingId_CustomerPhone] ON [message_thread];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910050520_MessagePhoneKey'
)
BEGIN
    DROP INDEX [IX_message_thread_BusinessId_PropertyId_CustomerPhone] ON [message_thread];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910050520_MessagePhoneKey'
)
BEGIN
    ALTER TABLE [message_thread] ADD [CustomerPhoneKey] nvarchar(16) NOT NULL DEFAULT N'';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910050520_MessagePhoneKey'
)
BEGIN
    CREATE INDEX [IX_message_thread_BusinessId_ListingId_CustomerPhoneKey] ON [message_thread] ([BusinessId], [ListingId], [CustomerPhoneKey]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910050520_MessagePhoneKey'
)
BEGIN
    CREATE INDEX [IX_message_thread_BusinessId_PropertyId_CustomerPhoneKey] ON [message_thread] ([BusinessId], [PropertyId], [CustomerPhoneKey]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910050520_MessagePhoneKey'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260910050520_MessagePhoneKey', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910064139_Locations'
)
BEGIN
    ALTER TABLE [city] ADD [StateId] nvarchar(64) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910064139_Locations'
)
BEGIN
    CREATE TABLE [country] (
        [Id] nvarchar(48) NOT NULL,
        [Name] nvarchar(80) NOT NULL,
        [Code] nvarchar(4) NULL,
        [Currency] nvarchar(8) NULL,
        [IsActive] bit NOT NULL,
        [SortOrder] int NOT NULL,
        CONSTRAINT [PK_country] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910064139_Locations'
)
BEGIN
    CREATE TABLE [state] (
        [Id] nvarchar(64) NOT NULL,
        [CountryId] nvarchar(48) NOT NULL,
        [Name] nvarchar(80) NOT NULL,
        [IsActive] bit NOT NULL,
        [SortOrder] int NOT NULL,
        CONSTRAINT [PK_state] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_state_country_CountryId] FOREIGN KEY ([CountryId]) REFERENCES [country] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910064139_Locations'
)
BEGIN
    CREATE INDEX [IX_city_StateId_SortOrder] ON [city] ([StateId], [SortOrder]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910064139_Locations'
)
BEGIN
    CREATE INDEX [IX_country_SortOrder] ON [country] ([SortOrder]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910064139_Locations'
)
BEGIN
    CREATE INDEX [IX_state_CountryId_SortOrder] ON [state] ([CountryId], [SortOrder]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910064139_Locations'
)
BEGIN
    ALTER TABLE [city] ADD CONSTRAINT [FK_city_state_StateId] FOREIGN KEY ([StateId]) REFERENCES [state] ([Id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910064139_Locations'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260910064139_Locations', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910092547_RoomSharing'
)
BEGIN
    ALTER TABLE [message_thread] ADD [RoomId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910092547_RoomSharing'
)
BEGIN
    CREATE TABLE [room_listing] (
        [Id] uniqueidentifier NOT NULL,
        [BusinessId] uniqueidentifier NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [PropertyName] nvarchar(160) NULL,
        [RoomType] nvarchar(32) NOT NULL,
        [Gender] nvarchar(32) NOT NULL,
        [CityId] nvarchar(48) NOT NULL,
        [Locality] nvarchar(120) NULL,
        [Address] nvarchar(400) NULL,
        [RentPerBed] decimal(12,2) NOT NULL,
        [Deposit] decimal(12,2) NULL,
        [NoticeDays] smallint NULL,
        [MealsIncluded] bit NOT NULL,
        [Description] nvarchar(2000) NULL,
        [Rules] nvarchar(1000) NULL,
        [Status] nvarchar(32) NOT NULL,
        [State] nvarchar(32) NOT NULL,
        [StateChangedAt] datetimeoffset NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_room_listing] PRIMARY KEY ([Id]),
        CONSTRAINT [ck_room_rent] CHECK ([RentPerBed] > 0),
        CONSTRAINT [FK_room_listing_business_BusinessId] FOREIGN KEY ([BusinessId]) REFERENCES [business] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_room_listing_city_CityId] FOREIGN KEY ([CityId]) REFERENCES [city] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910092547_RoomSharing'
)
BEGIN
    CREATE TABLE [room_amenity] (
        [Id] bigint NOT NULL IDENTITY,
        [RoomListingId] uniqueidentifier NOT NULL,
        [Amenity] nvarchar(80) NOT NULL,
        CONSTRAINT [PK_room_amenity] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_room_amenity_room_listing_RoomListingId] FOREIGN KEY ([RoomListingId]) REFERENCES [room_listing] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910092547_RoomSharing'
)
BEGIN
    CREATE TABLE [room_bed] (
        [Id] bigint NOT NULL IDENTITY,
        [RoomListingId] uniqueidentifier NOT NULL,
        [Label] nvarchar(80) NOT NULL,
        [Status] nvarchar(32) NOT NULL,
        [OccupantName] nvarchar(120) NULL,
        [OccupiedFrom] date NULL,
        [AvailableFrom] date NULL,
        [Rent] decimal(12,2) NULL,
        [SortOrder] int NOT NULL,
        [UpdatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_room_bed] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_room_bed_room_listing_RoomListingId] FOREIGN KEY ([RoomListingId]) REFERENCES [room_listing] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910092547_RoomSharing'
)
BEGIN
    CREATE TABLE [room_image] (
        [Id] bigint NOT NULL IDENTITY,
        [RoomListingId] uniqueidentifier NOT NULL,
        [MediaId] uniqueidentifier NULL,
        [Url] nvarchar(400) NOT NULL,
        [SortOrder] int NOT NULL,
        CONSTRAINT [PK_room_image] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_room_image_room_listing_RoomListingId] FOREIGN KEY ([RoomListingId]) REFERENCES [room_listing] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910092547_RoomSharing'
)
BEGIN
    CREATE INDEX [IX_message_thread_BusinessId_RoomId_CustomerPhoneKey] ON [message_thread] ([BusinessId], [RoomId], [CustomerPhoneKey]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910092547_RoomSharing'
)
BEGIN
    CREATE INDEX [IX_message_thread_RoomId] ON [message_thread] ([RoomId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910092547_RoomSharing'
)
BEGIN
    CREATE INDEX [IX_room_amenity_RoomListingId] ON [room_amenity] ([RoomListingId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910092547_RoomSharing'
)
BEGIN
    CREATE INDEX [IX_room_bed_RoomListingId_Status] ON [room_bed] ([RoomListingId], [Status]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910092547_RoomSharing'
)
BEGIN
    CREATE INDEX [IX_room_image_RoomListingId] ON [room_image] ([RoomListingId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910092547_RoomSharing'
)
BEGIN
    CREATE INDEX [IX_room_listing_BusinessId_State] ON [room_listing] ([BusinessId], [State]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910092547_RoomSharing'
)
BEGIN
    CREATE INDEX [IX_room_listing_CityId_Status_State] ON [room_listing] ([CityId], [Status], [State]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910092547_RoomSharing'
)
BEGIN
    ALTER TABLE [message_thread] ADD CONSTRAINT [FK_message_thread_room_listing_RoomId] FOREIGN KEY ([RoomId]) REFERENCES [room_listing] ([Id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910092547_RoomSharing'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260910092547_RoomSharing', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910112003_RoomBilling'
)
BEGIN
    ALTER TABLE [room_bed] ADD [OccupantPhone] nvarchar(24) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910112003_RoomBilling'
)
BEGIN
    ALTER TABLE [invoice] ADD [BedId] bigint NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910112003_RoomBilling'
)
BEGIN
    ALTER TABLE [invoice] ADD [RoomId] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910112003_RoomBilling'
)
BEGIN
    CREATE INDEX [IX_invoice_BusinessId_BedId] ON [invoice] ([BusinessId], [BedId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260910112003_RoomBilling'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260910112003_RoomBilling', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260911064556_ModerationReview'
)
BEGIN
    ALTER TABLE [service_listing] ADD [RejectionReason] nvarchar(500) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260911064556_ModerationReview'
)
BEGIN
    ALTER TABLE [service_listing] ADD [ReviewedAt] datetimeoffset NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260911064556_ModerationReview'
)
BEGIN
    ALTER TABLE [service_listing] ADD [ReviewedBy] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260911064556_ModerationReview'
)
BEGIN
    ALTER TABLE [room_listing] ADD [RejectionReason] nvarchar(500) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260911064556_ModerationReview'
)
BEGIN
    ALTER TABLE [room_listing] ADD [ReviewedAt] datetimeoffset NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260911064556_ModerationReview'
)
BEGIN
    ALTER TABLE [room_listing] ADD [ReviewedBy] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260911064556_ModerationReview'
)
BEGIN
    ALTER TABLE [property] ADD [RejectionReason] nvarchar(500) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260911064556_ModerationReview'
)
BEGIN
    ALTER TABLE [property] ADD [ReviewedAt] datetimeoffset NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260911064556_ModerationReview'
)
BEGIN
    ALTER TABLE [property] ADD [ReviewedBy] uniqueidentifier NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260911064556_ModerationReview'
)
BEGIN
    CREATE INDEX [IX_service_listing_Status_CreatedAt] ON [service_listing] ([Status], [CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260911064556_ModerationReview'
)
BEGIN
    EXEC(N'ALTER TABLE [service_listing] ADD CONSTRAINT [ck_service_listing_reason_only_rejected] CHECK ([RejectionReason] IS NULL OR [Status] = ''Rejected'')');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260911064556_ModerationReview'
)
BEGIN
    CREATE INDEX [IX_room_listing_Status_CreatedAt] ON [room_listing] ([Status], [CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260911064556_ModerationReview'
)
BEGIN
    EXEC(N'ALTER TABLE [room_listing] ADD CONSTRAINT [ck_room_reason_only_rejected] CHECK ([RejectionReason] IS NULL OR [Status] = ''Rejected'')');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260911064556_ModerationReview'
)
BEGIN
    CREATE INDEX [IX_property_Status_CreatedAt] ON [property] ([Status], [CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260911064556_ModerationReview'
)
BEGIN
    EXEC(N'ALTER TABLE [property] ADD CONSTRAINT [ck_property_reason_only_rejected] CHECK ([RejectionReason] IS NULL OR [Status] = ''Rejected'')');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260911064556_ModerationReview'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260911064556_ModerationReview', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918091954_ContactRequests'
)
BEGIN
    CREATE TABLE [contact_request] (
        [Id] uniqueidentifier NOT NULL,
        [BusinessId] uniqueidentifier NOT NULL,
        [RequesterId] uniqueidentifier NOT NULL,
        [Channel] nvarchar(32) NOT NULL,
        [Status] nvarchar(32) NOT NULL,
        [Message] nvarchar(600) NULL,
        [Subject] nvarchar(200) NULL,
        [RejectionReason] nvarchar(400) NULL,
        [DecidedAt] datetimeoffset NULL,
        [SeenByOwner] bit NOT NULL,
        [SeenByRequester] bit NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_contact_request] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_contact_request_account_RequesterId] FOREIGN KEY ([RequesterId]) REFERENCES [account] ([Id]),
        CONSTRAINT [FK_contact_request_business_BusinessId] FOREIGN KEY ([BusinessId]) REFERENCES [business] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918091954_ContactRequests'
)
BEGIN
    CREATE INDEX [IX_contact_request_BusinessId_CreatedAt] ON [contact_request] ([BusinessId], [CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918091954_ContactRequests'
)
BEGIN
    CREATE UNIQUE INDEX [IX_contact_request_BusinessId_RequesterId_Channel] ON [contact_request] ([BusinessId], [RequesterId], [Channel]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918091954_ContactRequests'
)
BEGIN
    CREATE INDEX [IX_contact_request_RequesterId_CreatedAt] ON [contact_request] ([RequesterId], [CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918091954_ContactRequests'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260918091954_ContactRequests', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918101959_SubscriptionPlans'
)
BEGIN
    CREATE TABLE [subscription_plan] (
        [Id] uniqueidentifier NOT NULL,
        [Audience] nvarchar(32) NOT NULL,
        [Name] nvarchar(80) NOT NULL,
        [Code] nvarchar(60) NOT NULL,
        [Tagline] nvarchar(200) NULL,
        [Price] decimal(12,2) NOT NULL,
        [Period] nvarchar(32) NOT NULL,
        [WasPrice] decimal(12,2) NULL,
        [Highlighted] bit NOT NULL,
        [Active] bit NOT NULL,
        [SortOrder] int NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_subscription_plan] PRIMARY KEY ([Id]),
        CONSTRAINT [ck_subscription_plan_price] CHECK ([Price] >= 0)
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918101959_SubscriptionPlans'
)
BEGIN
    CREATE TABLE [subscription_plan_feature] (
        [Id] bigint NOT NULL IDENTITY,
        [PlanId] uniqueidentifier NOT NULL,
        [Text] nvarchar(200) NOT NULL,
        [SortOrder] int NOT NULL,
        CONSTRAINT [PK_subscription_plan_feature] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_subscription_plan_feature_subscription_plan_PlanId] FOREIGN KEY ([PlanId]) REFERENCES [subscription_plan] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918101959_SubscriptionPlans'
)
BEGIN
    CREATE UNIQUE INDEX [IX_subscription_plan_Audience_Code] ON [subscription_plan] ([Audience], [Code]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918101959_SubscriptionPlans'
)
BEGIN
    CREATE INDEX [IX_subscription_plan_Audience_SortOrder] ON [subscription_plan] ([Audience], [SortOrder]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918101959_SubscriptionPlans'
)
BEGIN
    CREATE INDEX [IX_subscription_plan_feature_PlanId_SortOrder] ON [subscription_plan_feature] ([PlanId], [SortOrder]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918101959_SubscriptionPlans'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260918101959_SubscriptionPlans', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918104158_SubscriptionsAndServiceTypes'
)
BEGIN
    ALTER TABLE [subscription_plan] ADD [MaxProperties] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918104158_SubscriptionsAndServiceTypes'
)
BEGIN
    ALTER TABLE [subscription_plan] ADD [MaxRooms] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918104158_SubscriptionsAndServiceTypes'
)
BEGIN
    ALTER TABLE [subscription_plan] ADD [MaxServiceListings] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918104158_SubscriptionsAndServiceTypes'
)
BEGIN
    ALTER TABLE [subscription_plan] ADD [MaxServiceTypes] int NOT NULL DEFAULT 0;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918104158_SubscriptionsAndServiceTypes'
)
BEGIN
    CREATE TABLE [business_service_type] (
        [Id] bigint NOT NULL IDENTITY,
        [BusinessId] uniqueidentifier NOT NULL,
        [Type] nvarchar(32) NOT NULL,
        CONSTRAINT [PK_business_service_type] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_business_service_type_business_BusinessId] FOREIGN KEY ([BusinessId]) REFERENCES [business] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918104158_SubscriptionsAndServiceTypes'
)
BEGIN
    CREATE TABLE [subscription] (
        [Id] uniqueidentifier NOT NULL,
        [AccountId] uniqueidentifier NOT NULL,
        [PlanId] uniqueidentifier NULL,
        [Status] nvarchar(32) NOT NULL,
        [StartedAt] datetimeoffset NOT NULL,
        [TrialEndsAt] datetimeoffset NOT NULL,
        [EndsAt] datetimeoffset NULL,
        [UpdatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_subscription] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_subscription_account_AccountId] FOREIGN KEY ([AccountId]) REFERENCES [account] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_subscription_subscription_plan_PlanId] FOREIGN KEY ([PlanId]) REFERENCES [subscription_plan] ([Id]) ON DELETE NO ACTION
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918104158_SubscriptionsAndServiceTypes'
)
BEGIN
    CREATE UNIQUE INDEX [IX_business_service_type_BusinessId_Type] ON [business_service_type] ([BusinessId], [Type]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918104158_SubscriptionsAndServiceTypes'
)
BEGIN
    CREATE UNIQUE INDEX [IX_subscription_AccountId] ON [subscription] ([AccountId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918104158_SubscriptionsAndServiceTypes'
)
BEGIN
    CREATE INDEX [IX_subscription_PlanId] ON [subscription] ([PlanId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918104158_SubscriptionsAndServiceTypes'
)
BEGIN
    CREATE INDEX [IX_subscription_Status_TrialEndsAt] ON [subscription] ([Status], [TrialEndsAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260918104158_SubscriptionsAndServiceTypes'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260918104158_SubscriptionsAndServiceTypes', N'8.0.11');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260921064804_SubscriptionPayments'
)
BEGIN
    CREATE TABLE [subscription_payment] (
        [Id] uniqueidentifier NOT NULL,
        [AccountId] uniqueidentifier NOT NULL,
        [PlanId] uniqueidentifier NOT NULL,
        [Channel] nvarchar(32) NOT NULL,
        [Status] nvarchar(32) NOT NULL,
        [Amount] decimal(12,2) NOT NULL,
        [Currency] nvarchar(3) NOT NULL,
        [OrderId] nvarchar(64) NULL,
        [PaymentRef] nvarchar(64) NULL,
        [Signature] nvarchar(256) NULL,
        [FailureReason] nvarchar(300) NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NOT NULL,
        [PaidAt] datetimeoffset NULL,
        CONSTRAINT [PK_subscription_payment] PRIMARY KEY ([Id]),
        CONSTRAINT [ck_subscription_payment_amount] CHECK ([Amount] >= 0),
        CONSTRAINT [FK_subscription_payment_account_AccountId] FOREIGN KEY ([AccountId]) REFERENCES [account] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_subscription_payment_subscription_plan_PlanId] FOREIGN KEY ([PlanId]) REFERENCES [subscription_plan] ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260921064804_SubscriptionPayments'
)
BEGIN
    CREATE INDEX [IX_subscription_payment_AccountId_CreatedAt] ON [subscription_payment] ([AccountId], [CreatedAt]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260921064804_SubscriptionPayments'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_subscription_payment_OrderId] ON [subscription_payment] ([OrderId]) WHERE [OrderId] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260921064804_SubscriptionPayments'
)
BEGIN
    CREATE INDEX [IX_subscription_payment_PlanId] ON [subscription_payment] ([PlanId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260921064804_SubscriptionPayments'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260921064804_SubscriptionPayments', N'8.0.11');
END;
GO

COMMIT;
GO

