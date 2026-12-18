using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NuttyTree.NetDaemon.Infrastructure.Database.Migrations;

/// <summary>
/// An appointment can be for several people so Appointments.Person becomes Appointments.People, a comma separated list
/// that has room for more than one name. The name of an existing appointment is a list of one person.
/// </summary>
/// <inheritdoc />
public partial class RenamePersonToPeople : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RenameColumn(
            name: "Person",
            table: "Appointments",
            newName: "People");

        migrationBuilder.AlterColumn<string>(
            name: "People",
            table: "Appointments",
            type: "nvarchar(100)",
            maxLength: 100,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "nvarchar(20)",
            oldMaxLength: 20,
            oldNullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Only the first person of an appointment can be kept, and a list that is too long for the column is cut off
        migrationBuilder.Sql(
            """
            UPDATE Appointments
            SET People = LEFT(CASE WHEN CHARINDEX(',', People) > 0 THEN LEFT(People, CHARINDEX(',', People) - 1) ELSE People END, 20)
            WHERE People IS NOT NULL
            """);

        migrationBuilder.AlterColumn<string>(
            name: "People",
            table: "Appointments",
            type: "nvarchar(20)",
            maxLength: 20,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "nvarchar(100)",
            oldMaxLength: 100,
            oldNullable: true);

        migrationBuilder.RenameColumn(
            name: "People",
            table: "Appointments",
            newName: "Person");
    }
}
