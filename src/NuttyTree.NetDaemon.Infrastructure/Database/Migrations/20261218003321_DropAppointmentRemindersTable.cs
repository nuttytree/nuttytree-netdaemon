using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NuttyTree.NetDaemon.Infrastructure.Database.Migrations;

/// <summary>
/// Phase 2 of removing the end of appointment reminders: drops the AppointmentReminders table and the
/// Appointments.EndDateTime column, which have not been used since the reminders moved onto the appointments, and the
/// Appointments.IsAllDay column which nothing used.
/// </summary>
/// <inheritdoc />
public partial class DropAppointmentRemindersTable : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AppointmentReminders");

        migrationBuilder.DropColumn(
            name: "EndDateTime",
            table: "Appointments");

        migrationBuilder.DropColumn(
            name: "IsAllDay",
            table: "Appointments");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "EndDateTime",
            table: "Appointments",
            type: "datetime2",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "IsAllDay",
            table: "Appointments",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "AppointmentReminders",
            columns: table => new
            {
                Id = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Type = table.Column<int>(type: "int", nullable: false),
                ArriveLeadMinutes = table.Column<int>(type: "int", nullable: true),
                AnnouncementTypes = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                NextAnnouncementType = table.Column<int>(type: "int", nullable: true),
                NextAnnouncement = table.Column<DateTime>(type: "datetime2", nullable: true),
                LastAnnouncement = table.Column<DateTime>(type: "datetime2", nullable: true),
                Priority = table.Column<bool>(type: "bit", nullable: false),
                TravelMiles = table.Column<double>(type: "float", nullable: true),
                TravelMinutes = table.Column<double>(type: "float", nullable: true),
                NextTravelTimeUpdate = table.Column<DateTime>(type: "datetime2", nullable: true),
                AppointmentId = table.Column<string>(type: "nvarchar(100)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AppointmentReminders", x => x.Id);
                table.ForeignKey(
                    name: "FK_AppointmentReminders_Appointments_AppointmentId",
                    column: x => x.AppointmentId,
                    principalTable: "Appointments",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AppointmentReminders_AppointmentId",
            table: "AppointmentReminders",
            column: "AppointmentId");

        // Put back the start reminder of every appointment from the fields on the appointment (type 0 is the start reminder)
        migrationBuilder.Sql(
            """
            INSERT INTO AppointmentReminders
                (Id, Type, ArriveLeadMinutes, AnnouncementTypes, NextAnnouncementType, NextAnnouncement, LastAnnouncement, Priority, TravelMiles, TravelMinutes, NextTravelTimeUpdate, AppointmentId)
            SELECT
                a.Id + '-Start', 0, a.ArriveLeadMinutes, a.AnnouncementTypes, a.NextAnnouncementType, a.NextAnnouncement, a.LastAnnouncement, a.Priority, a.TravelMiles, a.TravelMinutes, a.NextTravelTimeUpdate, a.Id
            FROM Appointments a
            """);
    }
}
