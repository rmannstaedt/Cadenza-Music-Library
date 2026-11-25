using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Cadenza.Infrastructure.Persistence.Migrations
{
    // Introduces the first SQL inventory for storage roots, disc folders, and physical track associations.
    /// <inheritdoc />
    public partial class AddAudioFileLocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AudioStorageRoots",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Key = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    DisplayName = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    RootPath = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    Role = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    PreferencePriority = table.Column<int>(type: "int", nullable: false),
                    IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    LastSuccessfulScanUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastFailedScanUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AudioStorageRoots", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DiscFileLocations",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DiscId = table.Column<int>(type: "int", nullable: true),
                    ObservedDiscIndex = table.Column<int>(type: "int", nullable: false),
                    AudioStorageRootId = table.Column<int>(type: "int", nullable: false),
                    RelativeFolderPath = table.Column<string>(type: "nvarchar(max)", nullable: false, collation: "Latin1_General_100_CI_AS"),
                    RelativeFolderPathKey = table.Column<string>(type: "nchar(64)", fixedLength: true, maxLength: 64, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    SegmentSuffix = table.Column<string>(type: "nvarchar(1)", maxLength: 1, nullable: true, collation: "Latin1_General_100_CI_AS"),
                    NamingFormat = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    LastSeenUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastVerifiedUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiscFileLocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DiscFileLocations_AudioStorageRoots_AudioStorageRootId",
                        column: x => x.AudioStorageRootId,
                        principalTable: "AudioStorageRoots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DiscFileLocations_Discs_DiscId",
                        column: x => x.DiscId,
                        principalTable: "Discs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "TrackFileLocations",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TrackId = table.Column<int>(type: "int", nullable: true),
                    DiscFileLocationId = table.Column<long>(type: "bigint", nullable: false),
                    ObservedTrackIndex = table.Column<int>(type: "int", nullable: false),
                    RelativeFilePath = table.Column<string>(type: "nvarchar(max)", nullable: false, collation: "Latin1_General_100_CI_AS"),
                    RelativeFilePathKey = table.Column<string>(type: "nchar(64)", fixedLength: true, maxLength: 64, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    IsPreferred = table.Column<bool>(type: "bit", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    LastSeenUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastVerifiedUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrackFileLocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TrackFileLocations_DiscFileLocations_DiscFileLocationId",
                        column: x => x.DiscFileLocationId,
                        principalTable: "DiscFileLocations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_TrackFileLocations_Tracks_TrackId",
                        column: x => x.TrackId,
                        principalTable: "Tracks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.InsertData(
                table: "AudioStorageRoots",
                columns: new[] { "Id", "DisplayName", "IsEnabled", "Key", "LastFailedScanUtc", "LastSuccessfulScanUtc", "PreferencePriority", "Role", "RootPath" },
                values: new object[,]
                {
                    { 1, "CD-RIP", true, "NeoclassicalCdRip", null, null, 2, "Staging", "F:\\CD-RIP\\NEOCLASSICAL" },
                    { 2, "MUSIC", true, "NeoclassicalMusic", null, null, 0, "Curated", "F:\\MUSIC\\NEOCLASSICAL" },
                    { 3, "LESS GOOD", true, "NeoclassicalMusicLessGood", null, null, 1, "Secondary", "F:\\MUSIC - LESS GOOD\\NEOCLASSICAL" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_AudioStorageRoots_Key",
                table: "AudioStorageRoots",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AudioStorageRoots_RootPath",
                table: "AudioStorageRoots",
                column: "RootPath",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DiscFileLocations_AudioStorageRootId_RelativeFolderPathKey",
                table: "DiscFileLocations",
                columns: new[] { "AudioStorageRootId", "RelativeFolderPathKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DiscFileLocations_DiscId",
                table: "DiscFileLocations",
                column: "DiscId");

            migrationBuilder.CreateIndex(
                name: "IX_DiscFileLocations_ObservedDiscIndex",
                table: "DiscFileLocations",
                column: "ObservedDiscIndex");

            migrationBuilder.CreateIndex(
                name: "IX_TrackFileLocations_DiscFileLocationId_RelativeFilePathKey",
                table: "TrackFileLocations",
                columns: new[] { "DiscFileLocationId", "RelativeFilePathKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TrackFileLocations_TrackId",
                table: "TrackFileLocations",
                column: "TrackId");

            migrationBuilder.CreateIndex(
                name: "IX_TrackFileLocations_TrackId_IsPreferred",
                table: "TrackFileLocations",
                columns: new[] { "TrackId", "IsPreferred" },
                unique: true,
                filter: "[TrackId] IS NOT NULL AND [IsPreferred] = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TrackFileLocations");

            migrationBuilder.DropTable(
                name: "DiscFileLocations");

            migrationBuilder.DropTable(
                name: "AudioStorageRoots");
        }
    }
}
