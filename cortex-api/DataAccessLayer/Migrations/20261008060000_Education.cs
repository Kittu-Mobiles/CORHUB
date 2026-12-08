using EstateHub.DataAccess.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <summary>
    /// The Education module's first tables: education profile, courses with
    /// fees, batches, the Super Admin's lists and what each provider ticked.
    ///
    /// Safe to run twice: the API applies the same SQL on start-up.
    /// </summary>
    [DbContext(typeof(EstateHubContext))]
    [Migration("20261008060000_Education")]
    public partial class Education : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SchemaPatches.Education);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "education_provider_option");
            migrationBuilder.DropTable(name: "education_option");
            migrationBuilder.DropTable(name: "education_batch");
            migrationBuilder.DropTable(name: "education_course");
            migrationBuilder.DropTable(name: "education_profile");
        }
    }
}
