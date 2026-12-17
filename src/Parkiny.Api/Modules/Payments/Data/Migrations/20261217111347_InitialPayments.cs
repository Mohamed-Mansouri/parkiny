using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Parkiny.Api.Modules.Payments.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "payments");

            migrationBuilder.CreateTable(
                name: "BookingCharges",
                schema: "payments",
                columns: table => new
                {
                    BookingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DriverId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParkingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SpaceType = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    HourlyMillimes = table.Column<int>(type: "int", nullable: false),
                    Quarters = table.Column<int>(type: "int", nullable: false),
                    AmountMillimes = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BookingCharges", x => x.BookingId);
                    table.CheckConstraint("CK_BookingCharges_Quarters", "[Quarters] BETWEEN 1 AND 96");
                });

            migrationBuilder.CreateTable(
                name: "Payments",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Reference = table.Column<string>(type: "char(12)", unicode: false, fixedLength: true, maxLength: 12, nullable: false),
                    BookingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DriverId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParkingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AmountMillimes = table.Column<int>(type: "int", nullable: false),
                    Provider = table.Column<string>(type: "nvarchar(12)", maxLength: 12, nullable: false),
                    GatewayOrderId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    State = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    SettledAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RefundState = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    RefundReason = table.Column<string>(type: "nvarchar(12)", maxLength: 12, nullable: true),
                    RefundRequestedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RefundedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RefundTries = table.Column<int>(type: "int", nullable: false),
                    RefundNextTryAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RefundLastError = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    SimulatedOutcome = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Payments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Rates",
                schema: "payments",
                columns: table => new
                {
                    ParkingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SpaceType = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    HourlyMillimes = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Rates", x => new { x.ParkingId, x.SpaceType });
                    table.CheckConstraint("CK_Rates_HourlyMillimes", "[HourlyMillimes] BETWEEN 100 AND 100000");
                });

            migrationBuilder.CreateIndex(
                name: "IX_BookingCharges_Driver",
                schema: "payments",
                table: "BookingCharges",
                column: "DriverId");

            migrationBuilder.CreateIndex(
                name: "IX_Payments_Booking",
                schema: "payments",
                table: "Payments",
                column: "BookingId");

            migrationBuilder.CreateIndex(
                name: "IX_Payments_Booking_LiveSuccess",
                schema: "payments",
                table: "Payments",
                column: "BookingId",
                unique: true,
                filter: "[State] = 'Succeeded' AND [RefundState] = 'None'");

            migrationBuilder.CreateIndex(
                name: "IX_Payments_Driver_Started",
                schema: "payments",
                table: "Payments",
                columns: new[] { "DriverId", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Payments_GatewayOrderId",
                schema: "payments",
                table: "Payments",
                column: "GatewayOrderId",
                unique: true,
                filter: "[GatewayOrderId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Payments_Parking_Settled",
                schema: "payments",
                table: "Payments",
                columns: new[] { "ParkingId", "SettledAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Payments_Reference",
                schema: "payments",
                table: "Payments",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Payments_Refund_Due",
                schema: "payments",
                table: "Payments",
                columns: new[] { "RefundState", "RefundNextTryAt" },
                filter: "[RefundState] = 'Requested'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BookingCharges",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "Payments",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "Rates",
                schema: "payments");
        }
    }
}
