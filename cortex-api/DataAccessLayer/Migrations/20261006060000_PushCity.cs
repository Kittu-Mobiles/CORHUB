using EstateHub.DataAccess.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <summary>
    /// The city each notified browser is set to, so a new property, service or
    /// room can be announced to the people looking in that city.
    ///
    /// Safe to run twice: the API applies the same SQL on start-up.
    /// </summary>
    [DbContext(typeof(EstateHubContext))]
    [Migration("20261006060000_PushCity")]
    public partial class PushCity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SchemaPatches.PushCity);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "IF EXISTS (SELECT 1 FROM sys.indexes WHERE [name] = 'IX_push_subscription_CityId') " +
                "DROP INDEX [IX_push_subscription_CityId] ON [push_subscription];");
            migrationBuilder.DropColumn(name: "CityId", table: "push_subscription");
        }
    }
}
