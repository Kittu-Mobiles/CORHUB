using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class AddPropertyLocation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "Lat",
                table: "property",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Lng",
                table: "property",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Lat",
                table: "property");

            migrationBuilder.DropColumn(
                name: "Lng",
                table: "property");
        }
    }
}
