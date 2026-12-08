using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class RoomBilling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "OccupantPhone",
                table: "room_bed",
                type: "nvarchar(24)",
                maxLength: 24,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "BedId",
                table: "invoice",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RoomId",
                table: "invoice",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoice_BusinessId_BedId",
                table: "invoice",
                columns: new[] { "BusinessId", "BedId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_invoice_BusinessId_BedId",
                table: "invoice");

            migrationBuilder.DropColumn(
                name: "OccupantPhone",
                table: "room_bed");

            migrationBuilder.DropColumn(
                name: "BedId",
                table: "invoice");

            migrationBuilder.DropColumn(
                name: "RoomId",
                table: "invoice");
        }
    }
}
