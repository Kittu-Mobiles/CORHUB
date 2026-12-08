using EstateHub.DataAccess.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <summary>
    /// CorHub's one-time approval of a business: where it stands, what was
    /// said, and the log of every step. A provider that is already published
    /// when this runs is taken as approved, so nothing live disappears.
    ///
    /// Safe to run twice: the API applies the same SQL on start-up.
    /// </summary>
    [DbContext(typeof(EstateHubContext))]
    [Migration("20261008130000_BusinessApproval")]
    public partial class BusinessApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SchemaPatches.BusinessApproval);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "business_approval_event");
            foreach (var column in new[]
                     {
                         "ApprovalStatus", "ApprovalDecidedBy", "ApprovalDecidedAt", "ApprovalSubmittedAt", "ApprovalNote"
                     })
            {
                migrationBuilder.DropColumn(name: column, table: "business");
            }
        }
    }
}
