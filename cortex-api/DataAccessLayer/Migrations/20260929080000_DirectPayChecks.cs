using EstateHub.DataAccess.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <summary>
    /// Automatic checks on direct plan payments: a CheckedAt date, the
    /// subscription as it was before the payment (so "Not received" can undo
    /// it), and a unique index so a transaction id is only ever used once.
    ///
    /// Safe to run twice: the API applies the same SQL on start-up.
    /// </summary>
    [DbContext(typeof(EstateHubContext))]
    [Migration("20260929080000_DirectPayChecks")]
    public partial class DirectPayChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SchemaPatches.DirectPayChecks);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "IF EXISTS (SELECT 1 FROM sys.indexes WHERE [name] = 'UX_subscription_payment_DirectRef') " +
                "DROP INDEX [UX_subscription_payment_DirectRef] ON [subscription_payment];");
            migrationBuilder.DropColumn(name: "PrevEndsAt", table: "subscription_payment");
            migrationBuilder.DropColumn(name: "PrevStartedAt", table: "subscription_payment");
            migrationBuilder.DropColumn(name: "PrevStatus", table: "subscription_payment");
            migrationBuilder.DropColumn(name: "PrevPlanId", table: "subscription_payment");
            migrationBuilder.DropColumn(name: "CheckedAt", table: "subscription_payment");
        }
    }
}
