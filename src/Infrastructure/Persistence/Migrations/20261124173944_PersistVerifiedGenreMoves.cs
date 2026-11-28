using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations;

// Stores pending verified genre moves and batch receipts across scans and process restarts.
/// <inheritdoc />
public partial class _20261124173944_PersistVerifiedGenreMoves : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AudioGenreBatchReceipts",
            columns: table => new
            {
                BatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OutcomeJson = table.Column<string>(type: "nvarchar(max)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AudioGenreBatchReceipts", x => x.BatchId);
            });

        migrationBuilder.CreateTable(
            name: "AudioGenreMoveIssues",
            columns: table => new
            {
                DiscId = table.Column<int>(type: "int", nullable: false),
                DestinationGenre = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                FoldersJson = table.Column<string>(type: "nvarchar(max)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AudioGenreMoveIssues", x => x.DiscId);
                table.ForeignKey(
                    name: "FK_AudioGenreMoveIssues_Discs_DiscId",
                    column: x => x.DiscId,
                    principalTable: "Discs",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF EXISTS (SELECT 1 FROM dbo.AudioGenreMoveIssues)
                THROW 51000, 'This catalog contains pending verified genre moves. Restore the pre-upgrade SQL backup to roll back without discarding that evidence.', 1;
            """);

        migrationBuilder.DropTable(
            name: "AudioGenreBatchReceipts");

        migrationBuilder.DropTable(
            name: "AudioGenreMoveIssues");
    }
}
