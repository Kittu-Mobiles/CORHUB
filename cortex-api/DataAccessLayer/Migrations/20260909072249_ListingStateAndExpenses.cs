using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class ListingStateAndExpenses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "State",
                table: "service_listing",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "StateChangedAt",
                table: "service_listing",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ClosedAmount",
                table: "property",
                type: "decimal(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "State",
                table: "property",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "StateChangedAt",
                table: "property",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "expense",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Category = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: false),
                    SpentOn = table.Column<DateOnly>(type: "date", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_expense", x => x.Id);
                    table.CheckConstraint("ck_expense_amount", "[Amount] > 0");
                    table.ForeignKey(
                        name: "FK_expense_business_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "business",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_service_listing_BusinessId_State",
                table: "service_listing",
                columns: new[] { "BusinessId", "State" });

            migrationBuilder.CreateIndex(
                name: "IX_property_BusinessId_State",
                table: "property",
                columns: new[] { "BusinessId", "State" });

            migrationBuilder.CreateIndex(
                name: "IX_expense_BusinessId_SpentOn",
                table: "expense",
                columns: new[] { "BusinessId", "SpentOn" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "expense");

            migrationBuilder.DropIndex(
                name: "IX_service_listing_BusinessId_State",
                table: "service_listing");

            migrationBuilder.DropIndex(
                name: "IX_property_BusinessId_State",
                table: "property");

            migrationBuilder.DropColumn(
                name: "State",
                table: "service_listing");

            migrationBuilder.DropColumn(
                name: "StateChangedAt",
                table: "service_listing");

            migrationBuilder.DropColumn(
                name: "ClosedAmount",
                table: "property");

            migrationBuilder.DropColumn(
                name: "State",
                table: "property");

            migrationBuilder.DropColumn(
                name: "StateChangedAt",
                table: "property");
        }
    }
}
