using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Parkiny.Api.Modules.Bookings.Data.Migrations
{
    /// <inheritdoc />
    public partial class PaymentStates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Bookings_Driver_End",
                schema: "bookings",
                table: "Bookings");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_Space_Time",
                schema: "bookings",
                table: "Bookings");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_Vehicle_Time",
                schema: "bookings",
                table: "Bookings");

            migrationBuilder.AddColumn<DateTime>(
                name: "PaymentDueUtc",
                schema: "bookings",
                table: "Bookings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_Driver_End",
                schema: "bookings",
                table: "Bookings",
                columns: new[] { "DriverId", "EndUtc" },
                filter: "[Status] <> 'Cancelled' AND [Status] <> 'Expired'");

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_Pending_Due",
                schema: "bookings",
                table: "Bookings",
                column: "PaymentDueUtc",
                filter: "[Status] = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_Space_Time",
                schema: "bookings",
                table: "Bookings",
                columns: new[] { "SpaceId", "StartUtc", "EndUtc" },
                filter: "[Status] <> 'Cancelled' AND [Status] <> 'Expired'");

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_Vehicle_Time",
                schema: "bookings",
                table: "Bookings",
                columns: new[] { "VehicleId", "StartUtc", "EndUtc" },
                filter: "[Status] <> 'Cancelled' AND [Status] <> 'Expired'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Bookings_Driver_End",
                schema: "bookings",
                table: "Bookings");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_Pending_Due",
                schema: "bookings",
                table: "Bookings");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_Space_Time",
                schema: "bookings",
                table: "Bookings");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_Vehicle_Time",
                schema: "bookings",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "PaymentDueUtc",
                schema: "bookings",
                table: "Bookings");

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_Driver_End",
                schema: "bookings",
                table: "Bookings",
                columns: new[] { "DriverId", "EndUtc" },
                filter: "[Status] <> 'Cancelled'");

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_Space_Time",
                schema: "bookings",
                table: "Bookings",
                columns: new[] { "SpaceId", "StartUtc", "EndUtc" },
                filter: "[Status] <> 'Cancelled'");

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_Vehicle_Time",
                schema: "bookings",
                table: "Bookings",
                columns: new[] { "VehicleId", "StartUtc", "EndUtc" },
                filter: "[Status] <> 'Cancelled'");
        }
    }
}
