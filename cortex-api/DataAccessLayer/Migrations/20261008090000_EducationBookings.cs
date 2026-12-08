using EstateHub.DataAccess.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <summary>
    /// Campus visits, demo classes and counselling as bookings, and the
    /// providers a user has saved.
    ///
    /// Safe to run twice: the API applies the same SQL on start-up.
    /// </summary>
    [DbContext(typeof(EstateHubContext))]
    [Migration("20261008090000_EducationBookings")]
    public partial class EducationBookings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SchemaPatches.EducationBookings);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "saved_provider");
            foreach (var column in new[]
                     {
                         "ProposedNote", "ProposedAt", "MeetingLink", "Visitors", "ParentName", "StudentName",
                         "BatchName", "CourseName", "CourseId", "Place", "Purpose"
                     })
            {
                migrationBuilder.DropColumn(name: column, table: "service_booking");
            }
        }
    }
}
