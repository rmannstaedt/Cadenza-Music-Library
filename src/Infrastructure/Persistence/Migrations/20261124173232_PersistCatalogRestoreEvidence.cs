using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations;

// Adds durable evidence for original backup values and inventory that needed repair during restore.
/// <inheritdoc />
public partial class _20261124173232_PersistCatalogRestoreEvidence : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CatalogRestoreEvidence",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Kind = table.Column<int>(type: "int", nullable: false),
                DiscPortableId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                TrackPortableId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ObservedDiscIndex = table.Column<int>(type: "int", nullable: true),
                Field = table.Column<string>(type: "nvarchar(max)", nullable: true),
                RootKey = table.Column<string>(type: "nvarchar(max)", nullable: true),
                RelativePath = table.Column<string>(type: "nvarchar(max)", nullable: true),
                Reason = table.Column<string>(type: "nvarchar(max)", nullable: false),
                OriginalJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                StoredJson = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CatalogRestoreEvidence", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CatalogRestoreEvidence_DiscPortableId",
            table: "CatalogRestoreEvidence",
            column: "DiscPortableId");

        migrationBuilder.CreateIndex(
            name: "IX_CatalogRestoreEvidence_TrackPortableId",
            table: "CatalogRestoreEvidence",
            column: "TrackPortableId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            IF EXISTS (SELECT 1 FROM dbo.CatalogRestoreEvidence)
                THROW 51000, 'This catalog contains original restore evidence. Restore the pre-upgrade SQL backup to roll back without discarding that evidence.', 1;
            """);

        migrationBuilder.DropTable(
            name: "CatalogRestoreEvidence");
    }
}
