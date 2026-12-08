using EstateHub.DataAccess.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <summary>
    /// Placements by year and success stories; what a consultant's service
    /// adds (the kind of service, the visa type, countries, process and
    /// timeline); and the latest placement figure kept on the profile.
    ///
    /// Safe to run twice: the API applies the same SQL on start-up.
    /// </summary>
    [DbContext(typeof(EstateHubContext))]
    [Migration("20261008110000_EducationAdvanced")]
    public partial class EducationAdvanced : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SchemaPatches.EducationAdvanced);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "education_story");
            migrationBuilder.DropTable(name: "education_placement");
            foreach (var column in new[] { "Timeline", "Process", "Countries", "VisaType", "ServiceKind" })
            {
                migrationBuilder.DropColumn(name: column, table: "education_course");
            }
            migrationBuilder.DropColumn(name: "PlacementYear", table: "education_profile");
            migrationBuilder.DropColumn(name: "PlacementPercent", table: "education_profile");
        }
    }
}
