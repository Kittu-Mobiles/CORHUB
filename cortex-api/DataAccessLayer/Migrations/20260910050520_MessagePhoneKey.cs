using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class MessagePhoneKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_message_thread_BusinessId_ListingId_CustomerPhone",
                table: "message_thread");

            migrationBuilder.DropIndex(
                name: "IX_message_thread_BusinessId_PropertyId_CustomerPhone",
                table: "message_thread");

            migrationBuilder.AddColumn<string>(
                name: "CustomerPhoneKey",
                table: "message_thread",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_message_thread_BusinessId_ListingId_CustomerPhoneKey",
                table: "message_thread",
                columns: new[] { "BusinessId", "ListingId", "CustomerPhoneKey" });

            migrationBuilder.CreateIndex(
                name: "IX_message_thread_BusinessId_PropertyId_CustomerPhoneKey",
                table: "message_thread",
                columns: new[] { "BusinessId", "PropertyId", "CustomerPhoneKey" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_message_thread_BusinessId_ListingId_CustomerPhoneKey",
                table: "message_thread");

            migrationBuilder.DropIndex(
                name: "IX_message_thread_BusinessId_PropertyId_CustomerPhoneKey",
                table: "message_thread");

            migrationBuilder.DropColumn(
                name: "CustomerPhoneKey",
                table: "message_thread");

            migrationBuilder.CreateIndex(
                name: "IX_message_thread_BusinessId_ListingId_CustomerPhone",
                table: "message_thread",
                columns: new[] { "BusinessId", "ListingId", "CustomerPhone" });

            migrationBuilder.CreateIndex(
                name: "IX_message_thread_BusinessId_PropertyId_CustomerPhone",
                table: "message_thread",
                columns: new[] { "BusinessId", "PropertyId", "CustomerPhone" });
        }
    }
}
