using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "account",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    PasswordHash = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    FullName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    Phone = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    Role = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Initials = table.Column<string>(type: "nvarchar(4)", maxLength: 4, nullable: true),
                    Colour = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    LastLoginAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_account", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "city",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(48)", maxLength: 48, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    State = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Landmark = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_city", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "moderation_event",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Entity = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    EntityId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FromStatus = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    ToStatus = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_moderation_event", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "service_group",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Blurb = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Icon = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Accent = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Tint = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    LineColour = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_service_group", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "business",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TradeName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    Tagline = table.Column<string>(type: "nvarchar(240)", maxLength: 240, nullable: true),
                    About = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    TradingSince = table.Column<short>(type: "smallint", nullable: true),
                    Phone = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    Whatsapp = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    Address = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Colour = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: true),
                    Initials = table.Column<string>(type: "nvarchar(4)", maxLength: 4, nullable: true),
                    IsVerified = table.Column<bool>(type: "bit", nullable: false),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    VerifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_business", x => x.Id);
                    table.CheckConstraint("ck_business_since", "[TradingSince] IS NULL OR ([TradingSince] BETWEEN 1900 AND 2100)");
                    table.ForeignKey(
                        name: "FK_business_account_OwnerId",
                        column: x => x.OwnerId,
                        principalTable: "account",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "service_section",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    GroupId = table.Column<string>(type: "nvarchar(32)", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Tagline = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    BandStyle = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_service_section", x => x.Id);
                    table.ForeignKey(
                        name: "FK_service_section_service_group_GroupId",
                        column: x => x.GroupId,
                        principalTable: "service_group",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "business_city",
                columns: table => new
                {
                    BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CityId = table.Column<string>(type: "nvarchar(48)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_business_city", x => new { x.BusinessId, x.CityId });
                    table.ForeignKey(
                        name: "FK_business_city_business_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "business",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_business_city_city_CityId",
                        column: x => x.CityId,
                        principalTable: "city",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "business_document",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(240)", maxLength: 240, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ByteSize = table.Column<long>(type: "bigint", nullable: true),
                    Url = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: false),
                    UploadedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_business_document", x => x.Id);
                    table.ForeignKey(
                        name: "FK_business_document_business_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "business",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "business_hours",
                columns: table => new
                {
                    BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Day = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Opens = table.Column<TimeOnly>(type: "time", nullable: true),
                    Closes = table.Column<TimeOnly>(type: "time", nullable: true),
                    IsClosed = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_business_hours", x => new { x.BusinessId, x.Day });
                    table.CheckConstraint("ck_business_hours_present", "[IsClosed] = 1 OR ([Opens] IS NOT NULL AND [Closes] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_business_hours_business_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "business",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "business_locality",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CityId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_business_locality", x => x.Id);
                    table.ForeignKey(
                        name: "FK_business_locality_business_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "business",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "business_photo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Url = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: false),
                    AltText = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_business_photo", x => x.Id);
                    table.ForeignKey(
                        name: "FK_business_photo_business_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "business",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "property",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Category = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Listing = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Price = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    Locality = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    CityId = table.Column<string>(type: "nvarchar(48)", nullable: false),
                    Area = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: true),
                    AreaUnit = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    Beds = table.Column<short>(type: "smallint", nullable: true),
                    Baths = table.Column<short>(type: "smallint", nullable: true),
                    Furnishing = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Facing = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    Approval = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Seats = table.Column<short>(type: "smallint", nullable: true),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CoverFrom = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: true),
                    CoverTo = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: true),
                    ViewCount = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_property", x => x.Id);
                    table.CheckConstraint("ck_property_coworking_is_rental", "[Category] <> 'Coworking' OR [Listing] = 'Rent'");
                    table.CheckConstraint("ck_property_price", "[Price] >= 0");
                    table.CheckConstraint("ck_property_seats_only_coworking", "[Seats] IS NULL OR [Category] = 'Coworking'");
                    table.ForeignKey(
                        name: "FK_property_business_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "business",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_property_city_CityId",
                        column: x => x.CityId,
                        principalTable: "city",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "service_category",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    GroupId = table.Column<string>(type: "nvarchar(32)", nullable: false),
                    SectionId = table.Column<long>(type: "bigint", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Tagline = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Icon = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsFeatured = table.Column<bool>(type: "bit", nullable: false),
                    TileLabel = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Route = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_service_category", x => x.Id);
                    table.ForeignKey(
                        name: "FK_service_category_service_group_GroupId",
                        column: x => x.GroupId,
                        principalTable: "service_group",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_service_category_service_section_SectionId",
                        column: x => x.SectionId,
                        principalTable: "service_section",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "property_amenity",
                columns: table => new
                {
                    PropertyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Amenity = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_property_amenity", x => new { x.PropertyId, x.Amenity });
                    table.ForeignKey(
                        name: "FK_property_amenity_property_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "property",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "property_document",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PropertyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(240)", maxLength: 240, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ByteSize = table.Column<long>(type: "bigint", nullable: true),
                    Url = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: false),
                    UploadedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_property_document", x => x.Id);
                    table.ForeignKey(
                        name: "FK_property_document_property_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "property",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "property_image",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PropertyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Url = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: false),
                    AltText = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_property_image", x => x.Id);
                    table.ForeignKey(
                        name: "FK_property_image_property_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "property",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "business_category",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CategoryId = table.Column<string>(type: "nvarchar(64)", nullable: false),
                    PriceFrom = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: true),
                    PriceUnit = table.Column<string>(type: "nvarchar(48)", maxLength: 48, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_business_category", x => x.Id);
                    table.ForeignKey(
                        name: "FK_business_category_business_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "business",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_business_category_service_category_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "service_category",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "catalogue_service",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CategoryId = table.Column<string>(type: "nvarchar(64)", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_catalogue_service", x => x.Id);
                    table.ForeignKey(
                        name: "FK_catalogue_service_service_category_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "service_category",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "business_category_service",
                columns: table => new
                {
                    BusinessCategoryId = table.Column<long>(type: "bigint", nullable: false),
                    ServiceId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_business_category_service", x => new { x.BusinessCategoryId, x.ServiceId });
                    table.ForeignKey(
                        name: "FK_business_category_service_business_category_BusinessCategoryId",
                        column: x => x.BusinessCategoryId,
                        principalTable: "business_category",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_business_category_service_catalogue_service_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "catalogue_service",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "lead",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CustomerName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    CustomerPhone = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CustomerEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    CityId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Locality = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    Origin = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    GroupId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CategoryId = table.Column<string>(type: "nvarchar(64)", nullable: true),
                    ServiceId = table.Column<long>(type: "bigint", nullable: true),
                    ListingId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PropertyId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Requirement = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    BudgetNote = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: true),
                    Urgency = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lead", x => x.Id);
                    table.CheckConstraint("ck_lead_origin_target", "([Origin] = 'Property' AND [PropertyId] IS NOT NULL) OR ([Origin] = 'ServiceListing' AND [ListingId] IS NOT NULL) OR ([Origin] = 'Category' AND [CategoryId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_lead_account_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "account",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_lead_catalogue_service_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "catalogue_service",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_lead_service_category_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "service_category",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "service_listing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GroupId = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CategoryId = table.Column<string>(type: "nvarchar(64)", nullable: false),
                    ServiceId = table.Column<long>(type: "bigint", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Price = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: true),
                    PriceUnit = table.Column<string>(type: "nvarchar(48)", maxLength: 48, nullable: true),
                    Pricing = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CityId = table.Column<string>(type: "nvarchar(48)", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ViewCount = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_service_listing", x => x.Id);
                    table.CheckConstraint("ck_service_listing_price_present", "[Pricing] = 'Quote' OR [Price] IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_service_listing_business_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "business",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_service_listing_catalogue_service_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "catalogue_service",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_service_listing_city_CityId",
                        column: x => x.CityId,
                        principalTable: "city",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_service_listing_service_category_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "service_category",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "lead_recipient",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LeadId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    IsSeen = table.Column<bool>(type: "bit", nullable: false),
                    SeenAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RespondedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ClosedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lead_recipient", x => x.Id);
                    table.ForeignKey(
                        name: "FK_lead_recipient_business_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "business",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_lead_recipient_lead_LeadId",
                        column: x => x.LeadId,
                        principalTable: "lead",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "service_listing_highlight",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ListingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Text = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_service_listing_highlight", x => x.Id);
                    table.ForeignKey(
                        name: "FK_service_listing_highlight_service_listing_ListingId",
                        column: x => x.ListingId,
                        principalTable: "service_listing",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "service_listing_image",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ListingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Url = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: false),
                    AltText = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_service_listing_image", x => x.Id);
                    table.ForeignKey(
                        name: "FK_service_listing_image_service_listing_ListingId",
                        column: x => x.ListingId,
                        principalTable: "service_listing",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "service_listing_locality",
                columns: table => new
                {
                    ListingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_service_listing_locality", x => new { x.ListingId, x.Name });
                    table.ForeignKey(
                        name: "FK_service_listing_locality_service_listing_ListingId",
                        column: x => x.ListingId,
                        principalTable: "service_listing",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lead_note",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    LeadRecipientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AuthorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Body = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lead_note", x => x.Id);
                    table.ForeignKey(
                        name: "FK_lead_note_lead_recipient_LeadRecipientId",
                        column: x => x.LeadRecipientId,
                        principalTable: "lead_recipient",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_account_Email",
                table: "account",
                column: "Email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_business_OwnerId",
                table: "business",
                column: "OwnerId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_business_category_BusinessId_CategoryId",
                table: "business_category",
                columns: new[] { "BusinessId", "CategoryId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_business_category_CategoryId",
                table: "business_category",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_business_category_service_ServiceId",
                table: "business_category_service",
                column: "ServiceId");

            migrationBuilder.CreateIndex(
                name: "IX_business_city_CityId",
                table: "business_city",
                column: "CityId");

            migrationBuilder.CreateIndex(
                name: "IX_business_document_BusinessId",
                table: "business_document",
                column: "BusinessId");

            migrationBuilder.CreateIndex(
                name: "IX_business_locality_BusinessId_Name",
                table: "business_locality",
                columns: new[] { "BusinessId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_business_photo_BusinessId_SortOrder",
                table: "business_photo",
                columns: new[] { "BusinessId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_catalogue_service_CategoryId_Name",
                table: "catalogue_service",
                columns: new[] { "CategoryId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_lead_CategoryId_CityId",
                table: "lead",
                columns: new[] { "CategoryId", "CityId" });

            migrationBuilder.CreateIndex(
                name: "IX_lead_CreatedAt",
                table: "lead",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_lead_CustomerId",
                table: "lead",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_lead_ServiceId",
                table: "lead",
                column: "ServiceId");

            migrationBuilder.CreateIndex(
                name: "IX_lead_note_LeadRecipientId_CreatedAt",
                table: "lead_note",
                columns: new[] { "LeadRecipientId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_lead_recipient_BusinessId_Status_CreatedAt",
                table: "lead_recipient",
                columns: new[] { "BusinessId", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_lead_recipient_LeadId_BusinessId",
                table: "lead_recipient",
                columns: new[] { "LeadId", "BusinessId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_moderation_event_Entity_EntityId_CreatedAt",
                table: "moderation_event",
                columns: new[] { "Entity", "EntityId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_property_BusinessId",
                table: "property",
                column: "BusinessId");

            migrationBuilder.CreateIndex(
                name: "IX_property_CityId",
                table: "property",
                column: "CityId");

            migrationBuilder.CreateIndex(
                name: "IX_property_Status_Category_CityId",
                table: "property",
                columns: new[] { "Status", "Category", "CityId" });

            migrationBuilder.CreateIndex(
                name: "IX_property_document_PropertyId",
                table: "property_document",
                column: "PropertyId");

            migrationBuilder.CreateIndex(
                name: "IX_property_image_PropertyId_SortOrder",
                table: "property_image",
                columns: new[] { "PropertyId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_service_category_GroupId",
                table: "service_category",
                column: "GroupId");

            migrationBuilder.CreateIndex(
                name: "IX_service_category_SectionId",
                table: "service_category",
                column: "SectionId");

            migrationBuilder.CreateIndex(
                name: "IX_service_listing_BusinessId",
                table: "service_listing",
                column: "BusinessId");

            migrationBuilder.CreateIndex(
                name: "IX_service_listing_CategoryId",
                table: "service_listing",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_service_listing_CityId",
                table: "service_listing",
                column: "CityId");

            migrationBuilder.CreateIndex(
                name: "IX_service_listing_ServiceId",
                table: "service_listing",
                column: "ServiceId");

            migrationBuilder.CreateIndex(
                name: "IX_service_listing_Status_CategoryId_CityId",
                table: "service_listing",
                columns: new[] { "Status", "CategoryId", "CityId" });

            migrationBuilder.CreateIndex(
                name: "IX_service_listing_highlight_ListingId",
                table: "service_listing_highlight",
                column: "ListingId");

            migrationBuilder.CreateIndex(
                name: "IX_service_listing_image_ListingId_SortOrder",
                table: "service_listing_image",
                columns: new[] { "ListingId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_service_section_GroupId_Name",
                table: "service_section",
                columns: new[] { "GroupId", "Name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "business_category_service");

            migrationBuilder.DropTable(
                name: "business_city");

            migrationBuilder.DropTable(
                name: "business_document");

            migrationBuilder.DropTable(
                name: "business_hours");

            migrationBuilder.DropTable(
                name: "business_locality");

            migrationBuilder.DropTable(
                name: "business_photo");

            migrationBuilder.DropTable(
                name: "lead_note");

            migrationBuilder.DropTable(
                name: "moderation_event");

            migrationBuilder.DropTable(
                name: "property_amenity");

            migrationBuilder.DropTable(
                name: "property_document");

            migrationBuilder.DropTable(
                name: "property_image");

            migrationBuilder.DropTable(
                name: "service_listing_highlight");

            migrationBuilder.DropTable(
                name: "service_listing_image");

            migrationBuilder.DropTable(
                name: "service_listing_locality");

            migrationBuilder.DropTable(
                name: "business_category");

            migrationBuilder.DropTable(
                name: "lead_recipient");

            migrationBuilder.DropTable(
                name: "property");

            migrationBuilder.DropTable(
                name: "service_listing");

            migrationBuilder.DropTable(
                name: "lead");

            migrationBuilder.DropTable(
                name: "business");

            migrationBuilder.DropTable(
                name: "city");

            migrationBuilder.DropTable(
                name: "catalogue_service");

            migrationBuilder.DropTable(
                name: "account");

            migrationBuilder.DropTable(
                name: "service_category");

            migrationBuilder.DropTable(
                name: "service_section");

            migrationBuilder.DropTable(
                name: "service_group");
        }
    }
}
