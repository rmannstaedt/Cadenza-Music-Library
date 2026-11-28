using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations
{
    // Seeds the persisted next disc number so later deletes cannot cause a number to be reused.
    /// <inheritdoc />
    public partial class AddCatalogState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CatalogState",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    NextDiscIndex = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CatalogState", x => x.Id);
                });

            migrationBuilder.Sql(
                """
                INSERT INTO CatalogState (Id, NextDiscIndex)
                SELECT 1, COALESCE(MAX(DiscIndex), 0) + 1
                FROM Discs
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CatalogState");
        }
    }
}
