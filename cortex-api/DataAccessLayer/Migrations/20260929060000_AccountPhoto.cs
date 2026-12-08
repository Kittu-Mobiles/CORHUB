using EstateHub.DataAccess.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <summary>
    /// A profile photo on every account — users and owners alike.
    ///
    /// Written to be safe to run twice: the API also adds this column itself on
    /// start-up (see Program.cs), so a database that already has it must not
    /// fail here.
    /// </summary>
    [DbContext(typeof(EstateHubContext))]
    [Migration("20260929060000_AccountPhoto")]
    public partial class AccountPhoto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SchemaPatches.AccountPhoto);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PhotoUrl",
                table: "account");
        }
    }
}
