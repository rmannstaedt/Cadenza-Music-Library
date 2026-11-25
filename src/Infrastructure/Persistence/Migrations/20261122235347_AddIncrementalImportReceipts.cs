using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations;

// Adds durable receipts so an incremental import can identify a prior committed operation after retry.
/// <inheritdoc />
public partial class _20261122235347_AddIncrementalImportReceipts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "IncrementalImportReceipts",
            columns: table => new
            {
                OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PlanSignature = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                AddedDiscCount = table.Column<int>(type: "int", nullable: false),
                UpdatedDiscCount = table.Column<int>(type: "int", nullable: false),
                AddedTrackCount = table.Column<int>(type: "int", nullable: false),
                UpdatedTrackCount = table.Column<int>(type: "int", nullable: false),
                SkippedDiscCount = table.Column<int>(type: "int", nullable: false),
                SkippedTrackCount = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_IncrementalImportReceipts", x => x.OperationId);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "IncrementalImportReceipts");
    }
}
