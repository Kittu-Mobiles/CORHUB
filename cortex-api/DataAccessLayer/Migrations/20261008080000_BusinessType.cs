using EstateHub.DataAccess.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <summary>
    /// The type an owner chose at sign-up — Home, Education or Services —
    /// stored on the business.
    ///
    /// Safe to run twice: the API applies the same SQL on start-up.
    /// </summary>
    [DbContext(typeof(EstateHubContext))]
    [Migration("20261008080000_BusinessType")]
    public partial class BusinessType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SchemaPatches.BusinessType);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "GroupId", table: "business");
        }
    }
}
