using EstateHub.DataAccess.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <summary>
    /// What the Education upload page adds to a course: the catalogue service
    /// it was added under, trainers, live projects, placement support, the fee
    /// options and its pictures.
    ///
    /// Safe to run twice: the API applies the same SQL on start-up.
    /// </summary>
    [DbContext(typeof(EstateHubContext))]
    [Migration("20261013070000_EducationCourseDetails")]
    public partial class EducationCourseDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SchemaPatches.EducationCourseDetails);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var column in new[]
                     {
                         "Photos", "FeePlans", "PlacementSupport", "LiveProjectsNote", "LiveProjects",
                         "Trainers", "CatalogueServiceId"
                     })
            {
                migrationBuilder.DropColumn(name: column, table: "education_course");
            }
        }
    }
}
