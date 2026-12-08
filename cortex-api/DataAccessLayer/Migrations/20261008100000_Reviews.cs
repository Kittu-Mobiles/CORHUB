using EstateHub.DataAccess.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <summary>
    /// Ratings and reviews: one review per customer per business, and the
    /// score kept on the business so lists can sort and filter by it.
    ///
    /// Safe to run twice: the API applies the same SQL on start-up.
    /// </summary>
    [DbContext(typeof(EstateHubContext))]
    [Migration("20261008100000_Reviews")]
    public partial class Reviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SchemaPatches.Reviews);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "review");
            migrationBuilder.DropColumn(name: "RatingCount", table: "business");
            migrationBuilder.DropColumn(name: "RatingAvg", table: "business");
        }
    }
}
