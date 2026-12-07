using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NuttyTree.NetDaemon.Infrastructure.Database.Migrations;

/// <inheritdoc />
public partial class RemoveElectronicsTimeColumns : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "MinutesEarned",
            table: "ToDoListItems");

        migrationBuilder.DropColumn(
            name: "ReviewUid",
            table: "ToDoListItems");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "MinutesEarned",
            table: "ToDoListItems",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<Guid>(
            name: "ReviewUid",
            table: "ToDoListItems",
            type: "uniqueidentifier",
            nullable: true);
    }
}
