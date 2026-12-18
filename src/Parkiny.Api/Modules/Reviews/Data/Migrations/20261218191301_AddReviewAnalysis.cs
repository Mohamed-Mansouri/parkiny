using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Parkiny.Api.Modules.Reviews.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddReviewAnalysis : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ReviewAnalyses",
                schema: "feedback",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParkingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Source = table.Column<byte>(type: "tinyint", nullable: false),
                    AiNote = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReviewCount = table.Column<int>(type: "int", nullable: false),
                    PositivePercent = table.Column<byte>(type: "tinyint", nullable: false),
                    NeutralPercent = table.Column<byte>(type: "tinyint", nullable: false),
                    NegativePercent = table.Column<byte>(type: "tinyint", nullable: false),
                    SummaryFr = table.Column<string>(type: "nvarchar(600)", maxLength: 600, nullable: true),
                    SummaryEn = table.Column<string>(type: "nvarchar(600)", maxLength: 600, nullable: true),
                    SuggestionsJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ThemesJson = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReviewAnalyses", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ReviewTags",
                schema: "feedback",
                columns: table => new
                {
                    ReviewId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AnalysisId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParkingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sentiment = table.Column<byte>(type: "tinyint", nullable: false),
                    Themes = table.Column<short>(type: "smallint", nullable: false),
                    Stamp = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FlagCode = table.Column<byte>(type: "tinyint", nullable: true),
                    FlagReasonFr = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    FlagReasonEn = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReviewTags", x => x.ReviewId);
                    table.CheckConstraint("CK_ReviewTags_Flag", "([FlagCode] IS NULL AND [FlagReasonFr] IS NULL AND [FlagReasonEn] IS NULL) OR ([FlagCode] IS NOT NULL AND [FlagReasonFr] IS NOT NULL AND [FlagReasonEn] IS NOT NULL)");
                    table.CheckConstraint("CK_ReviewTags_Themes", "[Themes] BETWEEN 1 AND 255");
                    table.ForeignKey(
                        name: "FK_ReviewTags_ReviewAnalyses_AnalysisId",
                        column: x => x.AnalysisId,
                        principalSchema: "feedback",
                        principalTable: "ReviewAnalyses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReviewAnalyses_Parking",
                schema: "feedback",
                table: "ReviewAnalyses",
                column: "ParkingId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReviewTags_AnalysisId",
                schema: "feedback",
                table: "ReviewTags",
                column: "AnalysisId");

            migrationBuilder.CreateIndex(
                name: "IX_ReviewTags_Parking",
                schema: "feedback",
                table: "ReviewTags",
                column: "ParkingId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReviewTags",
                schema: "feedback");

            migrationBuilder.DropTable(
                name: "ReviewAnalyses",
                schema: "feedback");
        }
    }
}
