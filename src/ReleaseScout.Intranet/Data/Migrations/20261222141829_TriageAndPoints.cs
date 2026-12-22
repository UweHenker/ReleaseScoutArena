using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ReleaseScout.Intranet.Data.Migrations
{
    /// <inheritdoc />
    public partial class TriageAndPoints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DuplicateOfId",
                table: "Reports",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Quarter",
                table: "Reports",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "Reports",
                type: "TEXT",
                nullable: false,
                defaultValue: "Open");

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "Reports",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Quarter",
                table: "Points",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            // Bestehende Meldungen und Buchungen dem Quartal ihres Eingangs zuordnen.
            migrationBuilder.Sql("""
                UPDATE "Reports" SET "Quarter" = CAST(strftime('%Y', "ReceivedAtUtc", 'localtime') AS INTEGER) * 10
                    + (CAST(strftime('%m', "ReceivedAtUtc", 'localtime') AS INTEGER) + 2) / 3;
                """);
            migrationBuilder.Sql("""
                UPDATE "Points" SET "Quarter" = COALESCE(
                    (SELECT "Quarter" FROM "Reports" WHERE "Reports"."Id" = "Points"."ReportId"),
                    CAST(strftime('%Y', "CreatedAtUtc", 'localtime') AS INTEGER) * 10
                        + (CAST(strftime('%m', "CreatedAtUtc", 'localtime') AS INTEGER) + 2) / 3);
                """);

            migrationBuilder.CreateTable(
                name: "Events",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ReportId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", nullable: false),
                    ParticipantId = table.Column<int>(type: "INTEGER", nullable: false),
                    AtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Text = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Events", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Events_Participants_ParticipantId",
                        column: x => x.ParticipantId,
                        principalTable: "Participants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Events_Reports_ReportId",
                        column: x => x.ReportId,
                        principalTable: "Reports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Missions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Title = table.Column<string>(type: "TEXT", nullable: false),
                    Task = table.Column<string>(type: "TEXT", nullable: false),
                    ReleaseBuildId = table.Column<int>(type: "INTEGER", nullable: false),
                    IsOpen = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Missions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Missions_Releases_ReleaseBuildId",
                        column: x => x.ReleaseBuildId,
                        principalTable: "Releases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Rules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ProductId = table.Column<string>(type: "TEXT", nullable: false),
                    Points = table.Column<int>(type: "INTEGER", nullable: false),
                    Reason = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedById = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Rules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Rules_Participants_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Participants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Reports_DuplicateOfId",
                table: "Reports",
                column: "DuplicateOfId");

            migrationBuilder.CreateIndex(
                name: "IX_Reports_Quarter_Status",
                table: "Reports",
                columns: new[] { "Quarter", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Points_ProductId_Quarter",
                table: "Points",
                columns: new[] { "ProductId", "Quarter" });

            migrationBuilder.CreateIndex(
                name: "IX_Events_ParticipantId",
                table: "Events",
                column: "ParticipantId");

            migrationBuilder.CreateIndex(
                name: "IX_Events_ReportId",
                table: "Events",
                column: "ReportId");

            migrationBuilder.CreateIndex(
                name: "IX_Missions_ReleaseBuildId",
                table: "Missions",
                column: "ReleaseBuildId");

            migrationBuilder.CreateIndex(
                name: "IX_Rules_CreatedById",
                table: "Rules",
                column: "CreatedById");

            migrationBuilder.AddForeignKey(
                name: "FK_Reports_Reports_DuplicateOfId",
                table: "Reports",
                column: "DuplicateOfId",
                principalTable: "Reports",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Reports_Reports_DuplicateOfId",
                table: "Reports");

            migrationBuilder.DropTable(
                name: "Events");

            migrationBuilder.DropTable(
                name: "Missions");

            migrationBuilder.DropTable(
                name: "Rules");

            migrationBuilder.DropIndex(
                name: "IX_Reports_DuplicateOfId",
                table: "Reports");

            migrationBuilder.DropIndex(
                name: "IX_Reports_Quarter_Status",
                table: "Reports");

            migrationBuilder.DropIndex(
                name: "IX_Points_ProductId_Quarter",
                table: "Points");

            migrationBuilder.DropColumn(
                name: "DuplicateOfId",
                table: "Reports");

            migrationBuilder.DropColumn(
                name: "Quarter",
                table: "Reports");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "Reports");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "Reports");

            migrationBuilder.DropColumn(
                name: "Quarter",
                table: "Points");
        }
    }
}
