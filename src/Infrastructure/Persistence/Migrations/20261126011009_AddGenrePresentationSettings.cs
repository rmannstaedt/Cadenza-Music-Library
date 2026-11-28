using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261126011009_AddGenrePresentationSettings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "GenrePresentation",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false),
                CuratedLabel = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                StagingLabel = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                SecondaryLabel = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GenrePresentation", x => x.Id);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "GenrePresentation");
    }
}
