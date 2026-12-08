using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class RoomSharing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "RoomId",
                table: "message_thread",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "room_listing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    PropertyName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: true),
                    RoomType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Gender = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CityId = table.Column<string>(type: "nvarchar(48)", maxLength: 48, nullable: false),
                    Locality = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    Address = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    RentPerBed = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: false),
                    Deposit = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: true),
                    NoticeDays = table.Column<short>(type: "smallint", nullable: true),
                    MealsIncluded = table.Column<bool>(type: "bit", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Rules = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    State = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    StateChangedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_room_listing", x => x.Id);
                    table.CheckConstraint("ck_room_rent", "[RentPerBed] > 0");
                    table.ForeignKey(
                        name: "FK_room_listing_business_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "business",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_room_listing_city_CityId",
                        column: x => x.CityId,
                        principalTable: "city",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "room_amenity",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RoomListingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Amenity = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_room_amenity", x => x.Id);
                    table.ForeignKey(
                        name: "FK_room_amenity_room_listing_RoomListingId",
                        column: x => x.RoomListingId,
                        principalTable: "room_listing",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "room_bed",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RoomListingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Label = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    OccupantName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    OccupiedFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    AvailableFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    Rent = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_room_bed", x => x.Id);
                    table.ForeignKey(
                        name: "FK_room_bed_room_listing_RoomListingId",
                        column: x => x.RoomListingId,
                        principalTable: "room_listing",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "room_image",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RoomListingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MediaId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Url = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_room_image", x => x.Id);
                    table.ForeignKey(
                        name: "FK_room_image_room_listing_RoomListingId",
                        column: x => x.RoomListingId,
                        principalTable: "room_listing",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_message_thread_BusinessId_RoomId_CustomerPhoneKey",
                table: "message_thread",
                columns: new[] { "BusinessId", "RoomId", "CustomerPhoneKey" });

            migrationBuilder.CreateIndex(
                name: "IX_message_thread_RoomId",
                table: "message_thread",
                column: "RoomId");

            migrationBuilder.CreateIndex(
                name: "IX_room_amenity_RoomListingId",
                table: "room_amenity",
                column: "RoomListingId");

            migrationBuilder.CreateIndex(
                name: "IX_room_bed_RoomListingId_Status",
                table: "room_bed",
                columns: new[] { "RoomListingId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_room_image_RoomListingId",
                table: "room_image",
                column: "RoomListingId");

            migrationBuilder.CreateIndex(
                name: "IX_room_listing_BusinessId_State",
                table: "room_listing",
                columns: new[] { "BusinessId", "State" });

            migrationBuilder.CreateIndex(
                name: "IX_room_listing_CityId_Status_State",
                table: "room_listing",
                columns: new[] { "CityId", "Status", "State" });

            migrationBuilder.AddForeignKey(
                name: "FK_message_thread_room_listing_RoomId",
                table: "message_thread",
                column: "RoomId",
                principalTable: "room_listing",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_message_thread_room_listing_RoomId",
                table: "message_thread");

            migrationBuilder.DropTable(
                name: "room_amenity");

            migrationBuilder.DropTable(
                name: "room_bed");

            migrationBuilder.DropTable(
                name: "room_image");

            migrationBuilder.DropTable(
                name: "room_listing");

            migrationBuilder.DropIndex(
                name: "IX_message_thread_BusinessId_RoomId_CustomerPhoneKey",
                table: "message_thread");

            migrationBuilder.DropIndex(
                name: "IX_message_thread_RoomId",
                table: "message_thread");

            migrationBuilder.DropColumn(
                name: "RoomId",
                table: "message_thread");
        }
    }
}
