using EstateHub.DataAccess.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstateHub.DataAccess.Migrations
{
    /// <summary>
    /// Room bookings with an advance paid straight to the owner, and the
    /// owner's UPI / QR / bank details. Safe to run on a database where the
    /// API has already created these tables on start-up.
    /// </summary>
    [DbContext(typeof(EstateHubContext))]
    [Migration("20260929070000_RoomBookings")]
    public partial class RoomBookings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SchemaPatches.RoomBookings);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "room_booking");
            migrationBuilder.DropTable(name: "business_payout");
        }
    }
}
