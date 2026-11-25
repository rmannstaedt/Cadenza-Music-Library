using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Cadenza.Infrastructure.Persistence.Migrations
{
    // Adds stable audio root bindings for the remaining genre and tier combinations.
    /// <inheritdoc />
    public partial class AddAllGenreAudioStorageRoots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "AudioStorageRoots",
                columns: new[] { "Id", "DisplayName", "IsEnabled", "Key", "LastFailedScanUtc", "LastSuccessfulScanUtc", "PreferencePriority", "Role", "RootPath" },
                values: new object[,]
                {
                    { 4, "CD-RIP", true, "BaroqueCdRip", null, null, 2, "Staging", "F:\\CD-RIP\\BAROQUE" },
                    { 5, "MUSIC", true, "BaroqueMusic", null, null, 0, "Curated", "F:\\MUSIC\\BAROQUE" },
                    { 6, "LESS GOOD", true, "BaroqueMusicLessGood", null, null, 1, "Secondary", "F:\\MUSIC - LESS GOOD\\BAROQUE" },
                    { 7, "CD-RIP", true, "ChristmasCdRip", null, null, 2, "Staging", "F:\\CD-RIP\\CHRISTMAS" },
                    { 8, "MUSIC", true, "ChristmasMusic", null, null, 0, "Curated", "F:\\MUSIC\\CHRISTMAS" },
                    { 9, "LESS GOOD", true, "ChristmasMusicLessGood", null, null, 1, "Secondary", "F:\\MUSIC - LESS GOOD\\CHRISTMAS" },
                    { 10, "CD-RIP", true, "ClassicalCdRip", null, null, 2, "Staging", "F:\\CD-RIP\\CLASSICAL" },
                    { 11, "MUSIC", true, "ClassicalMusic", null, null, 0, "Curated", "F:\\MUSIC\\CLASSICAL" },
                    { 12, "LESS GOOD", true, "ClassicalMusicLessGood", null, null, 1, "Secondary", "F:\\MUSIC - LESS GOOD\\CLASSICAL" },
                    { 13, "CD-RIP", true, "ClassicCompilationsCdRip", null, null, 2, "Staging", "F:\\CD-RIP\\CLASSICAL COMPILATIONS" },
                    { 14, "MUSIC", true, "ClassicCompilationsMusic", null, null, 0, "Curated", "F:\\MUSIC\\CLASSICAL COMPILATIONS" },
                    { 15, "LESS GOOD", true, "ClassicCompilationsMusicLessGood", null, null, 1, "Secondary", "F:\\MUSIC - LESS GOOD\\CLASSICAL COMPILATIONS" },
                    { 16, "CD-RIP", true, "EthnicCdRip", null, null, 2, "Staging", "F:\\CD-RIP\\ETHNIC" },
                    { 17, "MUSIC", true, "EthnicMusic", null, null, 0, "Curated", "F:\\MUSIC\\ETHNIC" },
                    { 18, "LESS GOOD", true, "EthnicMusicLessGood", null, null, 1, "Secondary", "F:\\MUSIC - LESS GOOD\\ETHNIC" },
                    { 19, "CD-RIP", true, "FolkCdRip", null, null, 2, "Staging", "F:\\CD-RIP\\FOLK" },
                    { 20, "MUSIC", true, "FolkMusic", null, null, 0, "Curated", "F:\\MUSIC\\FOLK" },
                    { 21, "LESS GOOD", true, "FolkMusicLessGood", null, null, 1, "Secondary", "F:\\MUSIC - LESS GOOD\\FOLK" },
                    { 22, "CD-RIP", true, "GregorianCdRip", null, null, 2, "Staging", "F:\\CD-RIP\\GREGORIAN" },
                    { 23, "MUSIC", true, "GregorianMusic", null, null, 0, "Curated", "F:\\MUSIC\\GREGORIAN" },
                    { 24, "LESS GOOD", true, "GregorianMusicLessGood", null, null, 1, "Secondary", "F:\\MUSIC - LESS GOOD\\GREGORIAN" },
                    { 25, "CD-RIP", true, "HeavyMetalCdRip", null, null, 2, "Staging", "F:\\CD-RIP\\HEAVY METAL" },
                    { 26, "MUSIC", true, "HeavyMetalMusic", null, null, 0, "Curated", "F:\\MUSIC\\HEAVY METAL" },
                    { 27, "LESS GOOD", true, "HeavyMetalMusicLessGood", null, null, 1, "Secondary", "F:\\MUSIC - LESS GOOD\\HEAVY METAL" },
                    { 28, "CD-RIP", true, "JazzNeoCdRip", null, null, 2, "Staging", "F:\\CD-RIP\\JAZZ & NEO" },
                    { 29, "MUSIC", true, "JazzNeoMusic", null, null, 0, "Curated", "F:\\MUSIC\\JAZZ & NEO" },
                    { 30, "LESS GOOD", true, "JazzNeoMusicLessGood", null, null, 1, "Secondary", "F:\\MUSIC - LESS GOOD\\JAZZ & NEO" },
                    { 31, "CD-RIP", true, "ModernCdRip", null, null, 2, "Staging", "F:\\CD-RIP\\MODERN" },
                    { 32, "MUSIC", true, "ModernMusic", null, null, 0, "Curated", "F:\\MUSIC\\MODERN" },
                    { 33, "LESS GOOD", true, "ModernMusicLessGood", null, null, 1, "Secondary", "F:\\MUSIC - LESS GOOD\\MODERN" },
                    { 34, "CD-RIP", true, "CompilationsCdRip", null, null, 2, "Staging", "F:\\CD-RIP\\MODERN COMPILATIONS" },
                    { 35, "MUSIC", true, "CompilationsMusic", null, null, 0, "Curated", "F:\\MUSIC\\MODERN COMPILATIONS" },
                    { 36, "LESS GOOD", true, "CompilationsMusicLessGood", null, null, 1, "Secondary", "F:\\MUSIC - LESS GOOD\\MODERN COMPILATIONS" },
                    { 37, "CD-RIP", true, "MusicalPlaysCdRip", null, null, 2, "Staging", "F:\\CD-RIP\\MUSICAL & PLAYS" },
                    { 38, "MUSIC", true, "MusicalPlaysMusic", null, null, 0, "Curated", "F:\\MUSIC\\MUSICAL & PLAYS" },
                    { 39, "LESS GOOD", true, "MusicalPlaysMusicLessGood", null, null, 1, "Secondary", "F:\\MUSIC - LESS GOOD\\MUSICAL & PLAYS" },
                    { 40, "CD-RIP", true, "NewAgeCdRip", null, null, 2, "Staging", "F:\\CD-RIP\\NEW AGE" },
                    { 41, "MUSIC", true, "NewAgeMusic", null, null, 0, "Curated", "F:\\MUSIC\\NEW AGE" },
                    { 42, "LESS GOOD", true, "NewAgeMusicLessGood", null, null, 1, "Secondary", "F:\\MUSIC - LESS GOOD\\NEW AGE" },
                    { 43, "CD-RIP", true, "RussianCdRip", null, null, 2, "Staging", "F:\\CD-RIP\\RUSSIAN" },
                    { 44, "MUSIC", true, "RussianMusic", null, null, 0, "Curated", "F:\\MUSIC\\RUSSIAN" },
                    { 45, "LESS GOOD", true, "RussianMusicLessGood", null, null, 1, "Secondary", "F:\\MUSIC - LESS GOOD\\RUSSIAN" },
                    { 46, "CD-RIP", true, "SingerSongwriterCdRip", null, null, 2, "Staging", "F:\\CD-RIP\\SINGER-SONGWRITER" },
                    { 47, "MUSIC", true, "SingerSongwriterMusic", null, null, 0, "Curated", "F:\\MUSIC\\SINGER-SONGWRITER" },
                    { 48, "LESS GOOD", true, "SingerSongwriterMusicLessGood", null, null, 1, "Secondary", "F:\\MUSIC - LESS GOOD\\SINGER-SONGWRITER" },
                    { 49, "CD-RIP", true, "SoundsOtherCdRip", null, null, 2, "Staging", "F:\\CD-RIP\\SOUNDS & OTHER" },
                    { 50, "MUSIC", true, "SoundsOtherMusic", null, null, 0, "Curated", "F:\\MUSIC\\SOUNDS & OTHER" },
                    { 51, "LESS GOOD", true, "SoundsOtherMusicLessGood", null, null, 1, "Secondary", "F:\\MUSIC - LESS GOOD\\SOUNDS & OTHER" },
                    { 52, "CD-RIP", true, "TechnoCdRip", null, null, 2, "Staging", "F:\\CD-RIP\\TECHNO" },
                    { 53, "MUSIC", true, "TechnoMusic", null, null, 0, "Curated", "F:\\MUSIC\\TECHNO" },
                    { 54, "LESS GOOD", true, "TechnoMusicLessGood", null, null, 1, "Secondary", "F:\\MUSIC - LESS GOOD\\TECHNO" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 4);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 5);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 6);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 7);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 8);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 9);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 10);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 11);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 12);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 13);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 14);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 15);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 16);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 17);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 18);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 19);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 20);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 21);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 22);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 23);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 24);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 25);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 26);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 27);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 28);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 29);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 30);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 31);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 32);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 33);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 34);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 35);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 36);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 37);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 38);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 39);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 40);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 41);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 42);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 43);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 44);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 45);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 46);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 47);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 48);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 49);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 50);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 51);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 52);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 53);

            migrationBuilder.DeleteData(
                table: "AudioStorageRoots",
                keyColumn: "Id",
                keyValue: 54);
        }
    }
}
