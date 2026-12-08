using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class Messages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "message_thread",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PropertyId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ListingId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CustomerName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    CustomerPhone = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    CustomerEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    LastMessageAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_message_thread", x => x.Id);
                    table.ForeignKey(
                        name: "FK_message_thread_business_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "business",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_message_thread_property_PropertyId",
                        column: x => x.PropertyId,
                        principalTable: "property",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_message_thread_service_listing_ListingId",
                        column: x => x.ListingId,
                        principalTable: "service_listing",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "message",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ThreadId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FromOwner = table.Column<bool>(type: "bit", nullable: false),
                    Body = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    ReadAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_message", x => x.Id);
                    table.ForeignKey(
                        name: "FK_message_message_thread_ThreadId",
                        column: x => x.ThreadId,
                        principalTable: "message_thread",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_message_ThreadId_CreatedAt",
                table: "message",
                columns: new[] { "ThreadId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_message_ThreadId_FromOwner_ReadAt",
                table: "message",
                columns: new[] { "ThreadId", "FromOwner", "ReadAt" });

            migrationBuilder.CreateIndex(
                name: "IX_message_thread_BusinessId_LastMessageAt",
                table: "message_thread",
                columns: new[] { "BusinessId", "LastMessageAt" });

            migrationBuilder.CreateIndex(
                name: "IX_message_thread_BusinessId_ListingId_CustomerPhone",
                table: "message_thread",
                columns: new[] { "BusinessId", "ListingId", "CustomerPhone" });

            migrationBuilder.CreateIndex(
                name: "IX_message_thread_BusinessId_PropertyId_CustomerPhone",
                table: "message_thread",
                columns: new[] { "BusinessId", "PropertyId", "CustomerPhone" });

            migrationBuilder.CreateIndex(
                name: "IX_message_thread_ListingId",
                table: "message_thread",
                column: "ListingId");

            migrationBuilder.CreateIndex(
                name: "IX_message_thread_PropertyId",
                table: "message_thread",
                column: "PropertyId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "message");

            migrationBuilder.DropTable(
                name: "message_thread");
        }
    }
}
