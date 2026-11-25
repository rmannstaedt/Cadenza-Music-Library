using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations
{
    // Renames the retained folder table and dependent keys to match the disc-owned inventory model.
    /// <inheritdoc />
    public partial class RenameDiscFileLocationsToDiscFolderLocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AudioFileLocations_DiscFileLocations_DiscFileLocationId",
                table: "AudioFileLocations");

            migrationBuilder.DropForeignKey(
                name: "FK_DiscFileLocations_AudioStorageRoots_AudioStorageRootId",
                table: "DiscFileLocations");

            migrationBuilder.DropForeignKey(
                name: "FK_DiscFileLocations_Discs_DiscId",
                table: "DiscFileLocations");

            migrationBuilder.DropPrimaryKey(
                name: "PK_DiscFileLocations",
                table: "DiscFileLocations");

            migrationBuilder.RenameTable(
                name: "DiscFileLocations",
                newName: "DiscFolderLocations");

            migrationBuilder.RenameColumn(
                name: "DiscFileLocationId",
                table: "AudioFileLocations",
                newName: "DiscFolderLocationId");

            migrationBuilder.RenameIndex(
                name: "IX_AudioFileLocations_DiscFileLocationId_RelativeFilePathKey",
                table: "AudioFileLocations",
                newName: "IX_AudioFileLocations_DiscFolderLocationId_RelativeFilePathKey");

            migrationBuilder.RenameIndex(
                name: "IX_DiscFileLocations_AudioStorageRootId_RelativeFolderPathKey",
                table: "DiscFolderLocations",
                newName: "IX_DiscFolderLocations_AudioStorageRootId_RelativeFolderPathKey");

            migrationBuilder.RenameIndex(
                name: "IX_DiscFileLocations_DiscId",
                table: "DiscFolderLocations",
                newName: "IX_DiscFolderLocations_DiscId");

            migrationBuilder.RenameIndex(
                name: "IX_DiscFileLocations_ObservedDiscIndex",
                table: "DiscFolderLocations",
                newName: "IX_DiscFolderLocations_ObservedDiscIndex");

            migrationBuilder.AddPrimaryKey(
                name: "PK_DiscFolderLocations",
                table: "DiscFolderLocations",
                column: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_DiscFolderLocations_AudioStorageRoots_AudioStorageRootId",
                table: "DiscFolderLocations",
                column: "AudioStorageRootId",
                principalTable: "AudioStorageRoots",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_DiscFolderLocations_Discs_DiscId",
                table: "DiscFolderLocations",
                column: "DiscId",
                principalTable: "Discs",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_AudioFileLocations_DiscFolderLocations_DiscFolderLocationId",
                table: "AudioFileLocations",
                column: "DiscFolderLocationId",
                principalTable: "DiscFolderLocations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AudioFileLocations_DiscFolderLocations_DiscFolderLocationId",
                table: "AudioFileLocations");

            migrationBuilder.DropForeignKey(
                name: "FK_DiscFolderLocations_AudioStorageRoots_AudioStorageRootId",
                table: "DiscFolderLocations");

            migrationBuilder.DropForeignKey(
                name: "FK_DiscFolderLocations_Discs_DiscId",
                table: "DiscFolderLocations");

            migrationBuilder.DropPrimaryKey(
                name: "PK_DiscFolderLocations",
                table: "DiscFolderLocations");

            migrationBuilder.RenameTable(
                name: "DiscFolderLocations",
                newName: "DiscFileLocations");

            migrationBuilder.RenameColumn(
                name: "DiscFolderLocationId",
                table: "AudioFileLocations",
                newName: "DiscFileLocationId");

            migrationBuilder.RenameIndex(
                name: "IX_AudioFileLocations_DiscFolderLocationId_RelativeFilePathKey",
                table: "AudioFileLocations",
                newName: "IX_AudioFileLocations_DiscFileLocationId_RelativeFilePathKey");

            migrationBuilder.RenameIndex(
                name: "IX_DiscFolderLocations_AudioStorageRootId_RelativeFolderPathKey",
                table: "DiscFileLocations",
                newName: "IX_DiscFileLocations_AudioStorageRootId_RelativeFolderPathKey");

            migrationBuilder.RenameIndex(
                name: "IX_DiscFolderLocations_DiscId",
                table: "DiscFileLocations",
                newName: "IX_DiscFileLocations_DiscId");

            migrationBuilder.RenameIndex(
                name: "IX_DiscFolderLocations_ObservedDiscIndex",
                table: "DiscFileLocations",
                newName: "IX_DiscFileLocations_ObservedDiscIndex");

            migrationBuilder.AddPrimaryKey(
                name: "PK_DiscFileLocations",
                table: "DiscFileLocations",
                column: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_DiscFileLocations_AudioStorageRoots_AudioStorageRootId",
                table: "DiscFileLocations",
                column: "AudioStorageRootId",
                principalTable: "AudioStorageRoots",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_DiscFileLocations_Discs_DiscId",
                table: "DiscFileLocations",
                column: "DiscId",
                principalTable: "Discs",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_AudioFileLocations_DiscFileLocations_DiscFileLocationId",
                table: "AudioFileLocations",
                column: "DiscFileLocationId",
                principalTable: "DiscFileLocations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
