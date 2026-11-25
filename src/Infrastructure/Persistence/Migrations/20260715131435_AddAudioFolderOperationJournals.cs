using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations
{
    // Adds operation and entry tables so rename intent and progress survive an interrupted process.
    /// <inheritdoc />
    public partial class AddAudioFolderOperationJournals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AudioFolderOperations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReverseOfOperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Target = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    State = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Error = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AudioFolderOperations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AudioFolderOperationEntries",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AudioFolderOperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EntryId = table.Column<string>(type: "nchar(24)", fixedLength: true, maxLength: 24, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    Sequence = table.Column<int>(type: "int", nullable: false),
                    RootKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    CatalogDiscId = table.Column<int>(type: "int", nullable: true),
                    ObservedDiscIndex = table.Column<int>(type: "int", nullable: false),
                    SourceRelativePath = table.Column<string>(type: "nvarchar(max)", nullable: false, collation: "Latin1_General_100_CI_AS"),
                    TargetRelativePath = table.Column<string>(type: "nvarchar(max)", nullable: false, collation: "Latin1_General_100_CI_AS"),
                    SourcePath = table.Column<string>(type: "nvarchar(max)", nullable: false, collation: "Latin1_General_100_CI_AS"),
                    TargetPath = table.Column<string>(type: "nvarchar(max)", nullable: false, collation: "Latin1_General_100_CI_AS"),
                    TargetNamingFormat = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    InventoryFingerprint = table.Column<string>(type: "nchar(64)", fixedLength: true, maxLength: 64, nullable: false),
                    PhysicalFilePathsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    State = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Error = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    Recovered = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AudioFolderOperationEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AudioFolderOperationEntries_AudioFolderOperations_AudioFolderOperationId",
                        column: x => x.AudioFolderOperationId,
                        principalTable: "AudioFolderOperations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AudioFolderOperationEntries_AudioFolderOperationId_EntryId",
                table: "AudioFolderOperationEntries",
                columns: new[] { "AudioFolderOperationId", "EntryId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AudioFolderOperations_CreatedAtUtc",
                table: "AudioFolderOperations",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_AudioFolderOperations_ReverseOfOperationId",
                table: "AudioFolderOperations",
                column: "ReverseOfOperationId");

            migrationBuilder.CreateIndex(
                name: "IX_AudioFolderOperations_State",
                table: "AudioFolderOperations",
                column: "State");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AudioFolderOperationEntries");

            migrationBuilder.DropTable(
                name: "AudioFolderOperations");
        }
    }
}
