using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Parkiny.Api.Modules.Payments.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPriceSuggestions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PriceSuggestions",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParkingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SpaceType = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    OldMillimes = table.Column<int>(type: "int", nullable: false),
                    SuggestedMillimes = table.Column<int>(type: "int", nullable: false),
                    Source = table.Column<string>(type: "nvarchar(5)", maxLength: 5, nullable: false),
                    Confidence = table.Column<string>(type: "nvarchar(6)", maxLength: 6, nullable: true),
                    Limited = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false),
                    ReasonCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    OccupancyPercent = table.Column<int>(type: "int", nullable: true),
                    ReasonFr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ReasonEn = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    InsufficientData = table.Column<bool>(type: "bit", nullable: false),
                    AiNote = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Decision = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: false),
                    DecidedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    DecidedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PriceSuggestions", x => x.Id);
                    table.CheckConstraint("CK_PriceSuggestions_OldMillimes", "[OldMillimes] BETWEEN 100 AND 100000");
                    table.CheckConstraint("CK_PriceSuggestions_SuggestedMillimes", "[SuggestedMillimes] BETWEEN 100 AND 100000");
                });

            migrationBuilder.CreateIndex(
                name: "IX_PriceSuggestions_Parking_Created",
                schema: "payments",
                table: "PriceSuggestions",
                columns: new[] { "ParkingId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PriceSuggestions_Parking_Undecided",
                schema: "payments",
                table: "PriceSuggestions",
                column: "ParkingId",
                filter: "[Decision] = 'None'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PriceSuggestions",
                schema: "payments");
        }
    }
}
