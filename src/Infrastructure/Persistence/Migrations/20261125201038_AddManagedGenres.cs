using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations;

// Adds catalog genre definitions and associates existing storage history by its stable root keys.
public partial class _20261125201038_AddManagedGenres : Migration
{
    private const string InitialGenres = """
        (N'Baroque', N'Baroque', N'Composition'),
        (N'Christmas', N'Christmas', N'Disc'),
        (N'Classical', N'Classical', N'Composition'),
        (N'ClassicCompilations', N'Classical Compilations', N'Composition'),
        (N'Compilations', N'Modern Compilations', N'Disc'),
        (N'Ethnic', N'Ethnic', N'Disc'),
        (N'Folk', N'Folk', N'Disc'),
        (N'Gregorian', N'Gregorian', N'Composition'),
        (N'HeavyMetal', N'Heavy Metal', N'Disc'),
        (N'JazzNeo', N'Jazz & Neo', N'Disc'),
        (N'Modern', N'Modern', N'Disc'),
        (N'MusicalPlays', N'Musical & Plays', N'Disc'),
        (N'Neoclassical', N'Neoclassical', N'Composition'),
        (N'NewAge', N'New Age', N'Disc'),
        (N'Russian', N'Russian', N'Disc'),
        (N'SingerSongwriter', N'Singer-Songwriter', N'Disc'),
        (N'SoundsOther', N'Sounds & Other', N'Disc'),
        (N'Techno', N'Techno', N'Disc')
        """;

    private const string PreviousGenreValues = """
        (N'Classic', N'Classical'),
        (N'Classic Compilations', N'ClassicCompilations'),
        (N'ClassicalCompilations', N'ClassicCompilations'),
        (N'ModernCompilations', N'Compilations'),
        (N'Musical', N'MusicalPlays'),
        (N'Musical and Plays', N'MusicalPlays'),
        (N'0', N'Unknown'),
        (N'1', N'Baroque'),
        (N'2', N'Classical'),
        (N'3', N'Romantic'),
        (N'4', N'Modern'),
        (N'5', N'Contemporary'),
        (N'6', N'Opera'),
        (N'7', N'Vocal'),
        (N'8', N'Chamber'),
        (N'9', N'Christmas'),
        (N'10', N'Compilations'),
        (N'11', N'Ethnic'),
        (N'12', N'Folk'),
        (N'13', N'Gregorian'),
        (N'14', N'HeavyMetal'),
        (N'15', N'JazzNeo'),
        (N'16', N'MusicalPlays'),
        (N'17', N'Neoclassical'),
        (N'18', N'NewAge'),
        (N'19', N'Russian'),
        (N'20', N'SingerSongwriter'),
        (N'21', N'SoundsOther'),
        (N'22', N'Techno'),
        (N'23', N'ClassicCompilations'),
        (N'99', N'Other'),
        (N'Romantic', N'Romantic'),
        (N'Contemporary', N'Contemporary'),
        (N'Opera', N'Opera'),
        (N'Vocal', N'Vocal'),
        (N'Chamber', N'Chamber'),
        (N'Unknown', N'Unknown'),
        (N'Other', N'Other'),
        (N'', N'Unknown')
        """;

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Genres",
            columns: table => new
            {
                Key = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Name = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                Type = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                CreditPolicy = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                IsRetired = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Genres", x => x.Key);
            });

        migrationBuilder.CreateTable(
            name: "GenreSourceBindings",
            columns: table => new
            {
                AudioStorageRootId = table.Column<int>(type: "int", nullable: false),
                Genre = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                LegacyFolderName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GenreSourceBindings", x => x.AudioStorageRootId);
                table.ForeignKey(
                    name: "FK_GenreSourceBindings_AudioStorageRoots_AudioStorageRootId",
                    column: x => x.AudioStorageRootId,
                    principalTable: "AudioStorageRoots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_GenreSourceBindings_Genres_Genre",
                    column: x => x.Genre,
                    principalTable: "Genres",
                    principalColumn: "Key",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.Sql($"""
            INSERT INTO dbo.Genres ([Key], [Name], [Type], [CreditPolicy], [IsRetired])
            SELECT seed.[Key], seed.[Name], seed.[Type], N'RequireComposerOrPerformer', 0
            FROM (VALUES {InitialGenres}) AS seed ([Key], [Name], [Type]);

            INSERT INTO dbo.GenreSourceBindings ([AudioStorageRootId], [Genre], [LegacyFolderName])
            SELECT root.Id, genre.[Key], UPPER(genre.[Name])
            FROM dbo.AudioStorageRoots AS root
            INNER JOIN dbo.Genres AS genre ON root.[Key] IN (
                genre.[Key] + N'CdRip', genre.[Key] + N'Music', genre.[Key] + N'MusicLessGood');

            WITH Spellings AS (
                SELECT [Key] AS Spelling, [Key] AS Genre FROM dbo.Genres
                UNION
                SELECT [Name], [Key] FROM dbo.Genres
                UNION
                SELECT Spelling, Genre FROM (VALUES {PreviousGenreValues}) AS legacy (Spelling, Genre)
            )
            UPDATE track SET Genre = spellings.Genre
            FROM dbo.Tracks AS track
            INNER JOIN Spellings AS spellings ON TRIM(track.Genre) = spellings.Spelling;

            INSERT INTO dbo.CatalogRestoreEvidence (
                Kind, DiscPortableId, TrackPortableId, ObservedDiscIndex, Field, Reason, OriginalJson, StoredJson)
            SELECT 1, disc.PortableId, track.PortableId, disc.DiscIndex, N'Genre',
                N'Choose a genre for this track.', N'"' + STRING_ESCAPE(track.Genre, 'json') + N'"', N'"Unknown"'
            FROM dbo.Tracks AS track
            INNER JOIN dbo.Discs AS disc ON disc.Id = track.DiscId
            WHERE NOT EXISTS (SELECT 1 FROM dbo.Genres AS genre WHERE genre.[Key] = track.Genre)
                AND track.Genre NOT IN (N'Unknown', N'Other', N'Romantic', N'Contemporary', N'Opera', N'Vocal', N'Chamber')
                AND NOT EXISTS (
                    SELECT 1 FROM dbo.CatalogRestoreEvidence AS prior
                    WHERE prior.Kind = 1 AND prior.TrackPortableId = track.PortableId AND prior.Field = N'Genre');

            UPDATE track SET Genre = N'Unknown'
            FROM dbo.Tracks AS track
            WHERE NOT EXISTS (SELECT 1 FROM dbo.Genres AS genre WHERE genre.[Key] = track.Genre)
                AND track.Genre NOT IN (N'Unknown', N'Other', N'Romantic', N'Contemporary', N'Opera', N'Vocal', N'Chamber');
            """);

        migrationBuilder.CreateIndex(
            name: "IX_Genres_Name",
            table: "Genres",
            column: "Name",
            unique: true,
            filter: "[IsRetired] = 0");

        migrationBuilder.CreateIndex(
            name: "IX_GenreSourceBindings_Genre",
            table: "GenreSourceBindings",
            column: "Genre");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql($"""
            IF (SELECT COUNT(*) FROM dbo.Genres) <> 18
                OR EXISTS (
                    SELECT 1 FROM dbo.Genres AS genre
                    LEFT JOIN (VALUES {InitialGenres}) AS seed ([Key], [Name], [Type])
                        ON genre.[Key] = seed.[Key]
                    WHERE seed.[Key] IS NULL
                        OR genre.[Name] COLLATE Latin1_General_100_BIN2 <> seed.[Name]
                        OR genre.[Type] <> seed.[Type]
                        OR genre.[CreditPolicy] <> N'RequireComposerOrPerformer'
                        OR genre.IsRetired = 1)
                OR EXISTS (SELECT 1 FROM dbo.Tracks WHERE Genre = N'Unassigned')
                OR EXISTS (
                    SELECT 1 FROM dbo.GenreSourceBindings AS source
                    INNER JOIN dbo.Genres AS genre ON genre.[Key] = source.Genre
                    INNER JOIN dbo.AudioStorageRoots AS root ON root.Id = source.AudioStorageRootId
                    WHERE source.LegacyFolderName IS NULL
                        OR source.LegacyFolderName <> UPPER(genre.[Name])
                        OR root.[Key] NOT IN (
                            source.Genre + N'CdRip', source.Genre + N'Music', source.Genre + N'MusicLessGood'))
            BEGIN
                THROW 51000, 'The previous version cannot represent the saved genre definitions, assignments, or sources. Use the pre-upgrade backup to return to that version.', 1;
            END;
            """);

        migrationBuilder.DropTable(
            name: "GenreSourceBindings");

        migrationBuilder.DropTable(
            name: "Genres");
    }
}
