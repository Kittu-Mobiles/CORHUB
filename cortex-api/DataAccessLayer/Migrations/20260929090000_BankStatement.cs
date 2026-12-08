using EstateHub.DataAccess.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <summary>
    /// Money-received lines from the Super Admin's uploaded bank statements,
    /// used to confirm each plan payment's transaction id and amount.
    ///
    /// Safe to run twice: the API applies the same SQL on start-up.
    /// </summary>
    [DbContext(typeof(EstateHubContext))]
    [Migration("20260929090000_BankStatement")]
    public partial class BankStatement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SchemaPatches.BankStatement);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "bank_statement_line");
        }
    }
}
