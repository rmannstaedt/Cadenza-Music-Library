using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations
{
    // Removes obsolete parenthetical-folder evidence so supported naming rules can rescan it.
    /// <inheritdoc />
    public partial class RemoveLegacyParentheticalAudioFolderLocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM [DiscFolderLocations]
                WHERE [NamingFormat] = N'LegacyParenthetical';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Deleted location observations are reproducible by an explicit filesystem refresh.
        }
    }
}
