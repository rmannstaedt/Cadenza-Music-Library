using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations
{
    // Moves filing metadata onto the disc and preserves a representative value from older tracks.
    /// <inheritdoc />
    public partial class MoveFiledUnderToDisc : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FiledUnder",
                table: "Discs",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true,
                collation: "Latin1_General_100_CI_AS");

            migrationBuilder.Sql(
                """
                UPDATE [d]
                SET [FiledUnder] = [chosen].[FiledUnder]
                FROM [Discs] AS [d]
                OUTER APPLY
                (
                    SELECT TOP(1) NULLIF(LTRIM(RTRIM([t].[FiledUnder])), N'') AS [FiledUnder]
                    FROM [Tracks] AS [t]
                    WHERE [t].[DiscId] = [d].[Id]
                        AND NULLIF(LTRIM(RTRIM([t].[FiledUnder])), N'') IS NOT NULL
                    ORDER BY [t].[TrackIndex], [t].[Id]
                ) AS [chosen]
                WHERE [chosen].[FiledUnder] IS NOT NULL;
                """);

            migrationBuilder.DropColumn(
                name: "FiledUnder",
                table: "Tracks");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FiledUnder",
                table: "Tracks",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true,
                collation: "Latin1_General_100_CI_AS");

            migrationBuilder.Sql(
                """
                UPDATE [t]
                SET [FiledUnder] = [d].[FiledUnder]
                FROM [Tracks] AS [t]
                INNER JOIN [Discs] AS [d] ON [d].[Id] = [t].[DiscId]
                WHERE [d].[FiledUnder] IS NOT NULL;
                """);

            migrationBuilder.DropColumn(
                name: "FiledUnder",
                table: "Discs");
        }
    }
}
