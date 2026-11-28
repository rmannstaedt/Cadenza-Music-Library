using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations;

// Keeps derived display positions separate from catalog track data and backup history.
public partial class _20261125004216_AddMusicIndexTrackPositions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MusicIndexTrackPositions",
            columns: table => new
            {
                TrackId = table.Column<int>(type: "int", nullable: false),
                DiscId = table.Column<int>(type: "int", nullable: false),
                DisplayPosition = table.Column<int>(type: "int", nullable: false),
                TrackLastModified = table.Column<DateTime>(type: "datetime2", nullable: false),
                OrderVersion = table.Column<byte[]>(type: "binary(32)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MusicIndexTrackPositions", x => x.TrackId)
                    .Annotation("SqlServer:Clustered", false);
                table.CheckConstraint("CK_MusicIndexTrackPositions_Positive", "[DisplayPosition] > 0");
                table.ForeignKey(
                    name: "FK_MusicIndexTrackPositions_Tracks_TrackId",
                    column: x => x.TrackId,
                    principalTable: "Tracks",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "UX_MusicIndexTrackPositions_Disc_Position",
            table: "MusicIndexTrackPositions",
            columns: new[] { "DiscId", "DisplayPosition" },
            unique: true)
            .Annotation("SqlServer:Clustered", true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "MusicIndexTrackPositions");
    }
}
