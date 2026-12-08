using EstateHub.DataAccess.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <summary>
    /// The advance an owner asks for on a service, and on each booking what
    /// was owed, how it was paid, the receipt, and the bill it produced.
    ///
    /// Safe to run twice: the API applies the same SQL on start-up.
    /// </summary>
    [DbContext(typeof(EstateHubContext))]
    [Migration("20261006090000_ServiceAdvance")]
    public partial class ServiceAdvance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SchemaPatches.ServiceAdvance);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "AdvanceInvoiceId", table: "service_booking");
            migrationBuilder.DropColumn(name: "AdvancePaidAt", table: "service_booking");
            migrationBuilder.DropColumn(name: "AdvanceReceiptHash", table: "service_booking");
            migrationBuilder.DropColumn(name: "AdvanceReceiptUrl", table: "service_booking");
            migrationBuilder.DropColumn(name: "AdvanceRef", table: "service_booking");
            migrationBuilder.DropColumn(name: "AdvanceMethod", table: "service_booking");
            migrationBuilder.DropColumn(name: "AdvanceAmount", table: "service_booking");
            migrationBuilder.DropColumn(name: "AdvanceAmount", table: "service_listing");
        }
    }
}
