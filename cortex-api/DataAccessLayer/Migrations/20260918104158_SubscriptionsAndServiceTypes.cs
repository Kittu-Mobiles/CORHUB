using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class SubscriptionsAndServiceTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MaxProperties",
                table: "subscription_plan",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxRooms",
                table: "subscription_plan",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxServiceListings",
                table: "subscription_plan",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxServiceTypes",
                table: "subscription_plan",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "business_service_type",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Type = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_business_service_type", x => x.Id);
                    table.ForeignKey(
                        name: "FK_business_service_type_business_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "business",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "subscription",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    TrialEndsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    EndsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_subscription", x => x.Id);
                    table.ForeignKey(
                        name: "FK_subscription_account_AccountId",
                        column: x => x.AccountId,
                        principalTable: "account",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_subscription_subscription_plan_PlanId",
                        column: x => x.PlanId,
                        principalTable: "subscription_plan",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_business_service_type_BusinessId_Type",
                table: "business_service_type",
                columns: new[] { "BusinessId", "Type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_subscription_AccountId",
                table: "subscription",
                column: "AccountId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_subscription_PlanId",
                table: "subscription",
                column: "PlanId");

            migrationBuilder.CreateIndex(
                name: "IX_subscription_Status_TrialEndsAt",
                table: "subscription",
                columns: new[] { "Status", "TrialEndsAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "business_service_type");

            migrationBuilder.DropTable(
                name: "subscription");

            migrationBuilder.DropColumn(
                name: "MaxProperties",
                table: "subscription_plan");

            migrationBuilder.DropColumn(
                name: "MaxRooms",
                table: "subscription_plan");

            migrationBuilder.DropColumn(
                name: "MaxServiceListings",
                table: "subscription_plan");

            migrationBuilder.DropColumn(
                name: "MaxServiceTypes",
                table: "subscription_plan");
        }
    }
}
