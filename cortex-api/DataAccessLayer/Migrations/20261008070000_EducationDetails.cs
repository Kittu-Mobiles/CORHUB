using EstateHub.DataAccess.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <summary>
    /// Education staff and yearly results, seats available and topics on a
    /// course, and the states and countries a consultant serves.
    ///
    /// Safe to run twice: the API applies the same SQL on start-up.
    /// </summary>
    [DbContext(typeof(EstateHubContext))]
    [Migration("20261008070000_EducationDetails")]
    public partial class EducationDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SchemaPatches.EducationDetails);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "education_result");
            migrationBuilder.DropTable(name: "education_staff");
            migrationBuilder.DropColumn(name: "StaffCount", table: "education_profile");
            migrationBuilder.DropColumn(name: "StudentCount", table: "education_profile");
            migrationBuilder.DropColumn(name: "CountriesServed", table: "education_profile");
            migrationBuilder.DropColumn(name: "StatesServed", table: "education_profile");
            migrationBuilder.DropColumn(name: "Topics", table: "education_course");
            migrationBuilder.DropColumn(name: "SeatsAvailable", table: "education_course");
        }
    }
}
