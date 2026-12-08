using EstateHub.DataAccess.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <summary>
    /// The payment receipt (screenshot) a payer uploads: where it is stored,
    /// its fingerprint (one use per image), and what was read from it.
    ///
    /// Safe to run twice: the API applies the same SQL on start-up.
    /// </summary>
    [DbContext(typeof(EstateHubContext))]
    [Migration("20260929100000_PaymentReceipt")]
    public partial class PaymentReceipt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SchemaPatches.PaymentReceipt);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "IF EXISTS (SELECT 1 FROM sys.indexes WHERE [name] = 'IX_subscription_payment_ReceiptHash') " +
                "DROP INDEX [IX_subscription_payment_ReceiptHash] ON [subscription_payment];");
            migrationBuilder.DropColumn(name: "ReceiptText", table: "subscription_payment");
            migrationBuilder.DropColumn(name: "ReceiptAmount", table: "subscription_payment");
            migrationBuilder.DropColumn(name: "ReceiptHash", table: "subscription_payment");
            migrationBuilder.DropColumn(name: "ReceiptUrl", table: "subscription_payment");
        }
    }
}
