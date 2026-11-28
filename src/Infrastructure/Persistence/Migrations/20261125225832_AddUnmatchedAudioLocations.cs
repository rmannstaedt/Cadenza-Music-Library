using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261125225832_AddUnmatchedAudioLocations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "UnmatchedAudioLocations",
            columns: table => new
            {
                AudioStorageRootId = table.Column<int>(type: "int", nullable: false),
                RelativePathKey = table.Column<string>(type: "nchar(64)", fixedLength: true, maxLength: 64, nullable: false),
                RelativePath = table.Column<string>(type: "nvarchar(max)", nullable: false, collation: "Latin1_General_100_CI_AS"),
                ObservedDiscIndex = table.Column<int>(type: "int", nullable: true),
                IsFolder = table.Column<bool>(type: "bit", nullable: false),
                LastSeenUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UnmatchedAudioLocations", x => new { x.AudioStorageRootId, x.RelativePathKey });
                table.ForeignKey(
                    name: "FK_UnmatchedAudioLocations_AudioStorageRoots_AudioStorageRootId",
                    column: x => x.AudioStorageRootId,
                    principalTable: "AudioStorageRoots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "UnmatchedAudioLocations");
    }
}
