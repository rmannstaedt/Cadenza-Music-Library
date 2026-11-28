using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations;

// Limits root-path uniqueness to enabled bindings so inactive history can retain a previously used directory.
/// <inheritdoc />
public partial class _20261124171651_AllowInactiveAudioStoragePathReuse : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_AudioStorageRoots_RootPath",
            table: "AudioStorageRoots");

        migrationBuilder.CreateIndex(
            name: "IX_AudioStorageRoots_RootPath",
            table: "AudioStorageRoots",
            column: "RootPath",
            unique: true,
            filter: "[IsEnabled] = 1");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF EXISTS (SELECT RootPath FROM dbo.AudioStorageRoots GROUP BY RootPath HAVING COUNT(*) > 1)
                THROW 51000, 'SQL storage history shares a path. Rebind the conflicting roots or restore the pre-upgrade SQL backup before rolling back.', 1;
            """);

        migrationBuilder.DropIndex(
            name: "IX_AudioStorageRoots_RootPath",
            table: "AudioStorageRoots");

        migrationBuilder.CreateIndex(
            name: "IX_AudioStorageRoots_RootPath",
            table: "AudioStorageRoots",
            column: "RootPath",
            unique: true);
    }
}
