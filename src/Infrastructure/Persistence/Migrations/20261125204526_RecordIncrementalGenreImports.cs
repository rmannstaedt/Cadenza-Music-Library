using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261125204526_RecordIncrementalGenreImports : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "AddedGenreCount",
            table: "IncrementalImportReceipts",
            type: "int",
            nullable: false,
            defaultValue: 0);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "AddedGenreCount",
            table: "IncrementalImportReceipts");
    }
}
