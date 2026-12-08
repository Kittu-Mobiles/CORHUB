using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class ModerationReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RejectionReason",
                table: "service_listing",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReviewedAt",
                table: "service_listing",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReviewedBy",
                table: "service_listing",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RejectionReason",
                table: "room_listing",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReviewedAt",
                table: "room_listing",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReviewedBy",
                table: "room_listing",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RejectionReason",
                table: "property",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReviewedAt",
                table: "property",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReviewedBy",
                table: "property",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_service_listing_Status_CreatedAt",
                table: "service_listing",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_service_listing_reason_only_rejected",
                table: "service_listing",
                sql: "[RejectionReason] IS NULL OR [Status] = 'Rejected'");

            migrationBuilder.CreateIndex(
                name: "IX_room_listing_Status_CreatedAt",
                table: "room_listing",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_room_reason_only_rejected",
                table: "room_listing",
                sql: "[RejectionReason] IS NULL OR [Status] = 'Rejected'");

            migrationBuilder.CreateIndex(
                name: "IX_property_Status_CreatedAt",
                table: "property",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_property_reason_only_rejected",
                table: "property",
                sql: "[RejectionReason] IS NULL OR [Status] = 'Rejected'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_service_listing_Status_CreatedAt",
                table: "service_listing");

            migrationBuilder.DropCheckConstraint(
                name: "ck_service_listing_reason_only_rejected",
                table: "service_listing");

            migrationBuilder.DropIndex(
                name: "IX_room_listing_Status_CreatedAt",
                table: "room_listing");

            migrationBuilder.DropCheckConstraint(
                name: "ck_room_reason_only_rejected",
                table: "room_listing");

            migrationBuilder.DropIndex(
                name: "IX_property_Status_CreatedAt",
                table: "property");

            migrationBuilder.DropCheckConstraint(
                name: "ck_property_reason_only_rejected",
                table: "property");

            migrationBuilder.DropColumn(
                name: "RejectionReason",
                table: "service_listing");

            migrationBuilder.DropColumn(
                name: "ReviewedAt",
                table: "service_listing");

            migrationBuilder.DropColumn(
                name: "ReviewedBy",
                table: "service_listing");

            migrationBuilder.DropColumn(
                name: "RejectionReason",
                table: "room_listing");

            migrationBuilder.DropColumn(
                name: "ReviewedAt",
                table: "room_listing");

            migrationBuilder.DropColumn(
                name: "ReviewedBy",
                table: "room_listing");

            migrationBuilder.DropColumn(
                name: "RejectionReason",
                table: "property");

            migrationBuilder.DropColumn(
                name: "ReviewedAt",
                table: "property");

            migrationBuilder.DropColumn(
                name: "ReviewedBy",
                table: "property");
        }
    }
}
