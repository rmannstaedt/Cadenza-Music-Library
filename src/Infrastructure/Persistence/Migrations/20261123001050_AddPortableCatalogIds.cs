using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations;

// Adds portable disc and track identities for matching native backups independently of SQL keys.
/// <inheritdoc />
public partial class _20261123001050_AddPortableCatalogIds : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "PortableId",
            table: "Tracks",
            type: "uniqueidentifier",
            nullable: false,
            defaultValueSql: "NEWID()");

        migrationBuilder.AddColumn<Guid>(
            name: "PortableId",
            table: "Discs",
            type: "uniqueidentifier",
            nullable: false,
            defaultValueSql: "NEWID()");

        migrationBuilder.CreateIndex(
            name: "IX_Tracks_PortableId",
            table: "Tracks",
            column: "PortableId",
            unique: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_Tracks_PortableId",
            table: "Tracks",
            sql: "[PortableId] <> '00000000-0000-0000-0000-000000000000'");

        migrationBuilder.CreateIndex(
            name: "IX_Discs_PortableId",
            table: "Discs",
            column: "PortableId",
            unique: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_Discs_PortableId",
            table: "Discs",
            sql: "[PortableId] <> '00000000-0000-0000-0000-000000000000'");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Tracks_PortableId",
            table: "Tracks");

        migrationBuilder.DropCheckConstraint(
            name: "CK_Tracks_PortableId",
            table: "Tracks");

        migrationBuilder.DropIndex(
            name: "IX_Discs_PortableId",
            table: "Discs");

        migrationBuilder.DropCheckConstraint(
            name: "CK_Discs_PortableId",
            table: "Discs");

        migrationBuilder.DropColumn(
            name: "PortableId",
            table: "Tracks");

        migrationBuilder.DropColumn(
            name: "PortableId",
            table: "Discs");
    }
}
