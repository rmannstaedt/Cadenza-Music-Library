using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261125201758_AddGenreChangeReceipts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "GenreChangeReceipts",
            columns: table => new
            {
                OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Signature = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GenreChangeReceipts", x => x.OperationId);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "GenreChangeReceipts");
    }
}
