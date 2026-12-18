using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NuttyTree.NetDaemon.Infrastructure.Database.Migrations;

/// <summary>
/// Phase 1 of removing the end of appointment reminders: an appointment has a single reminder so its fields move from
/// the AppointmentReminders table to the Appointments table. The data of the start reminders is copied and the end
/// reminders are not needed. The AppointmentReminders table and the Appointments.EndDateTime column are no longer used
/// but are left in place so this release can be rolled back, they are dropped by the next migration.
/// </summary>
/// <inheritdoc />
public partial class MoveRemindersToAppointments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "AnnouncementTypes",
            table: "Appointments",
            type: "nvarchar(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "ArriveLeadMinutes",
            table: "Appointments",
            type: "int",
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "LastAnnouncement",
            table: "Appointments",
            type: "datetime2",
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "NextAnnouncement",
            table: "Appointments",
            type: "datetime2",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "NextAnnouncementType",
            table: "Appointments",
            type: "int",
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "NextTravelTimeUpdate",
            table: "Appointments",
            type: "datetime2",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "Priority",
            table: "Appointments",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<double>(
            name: "TravelMiles",
            table: "Appointments",
            type: "float",
            nullable: true);

        migrationBuilder.AddColumn<double>(
            name: "TravelMinutes",
            table: "Appointments",
            type: "float",
            nullable: true);

        // Type 0 is the start reminder
        migrationBuilder.Sql(
            """
            UPDATE a
            SET a.AnnouncementTypes = r.AnnouncementTypes,
                a.ArriveLeadMinutes = r.ArriveLeadMinutes,
                a.LastAnnouncement = r.LastAnnouncement,
                a.NextAnnouncement = r.NextAnnouncement,
                a.NextAnnouncementType = r.NextAnnouncementType,
                a.NextTravelTimeUpdate = r.NextTravelTimeUpdate,
                a.Priority = r.Priority,
                a.TravelMiles = r.TravelMiles,
                a.TravelMinutes = r.TravelMinutes
            FROM Appointments a
            INNER JOIN AppointmentReminders r ON r.AppointmentId = a.Id AND r.Type = 0
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The AppointmentReminders table was left in place so the reminders are put back from the appointments
        migrationBuilder.Sql(
            """
            UPDATE r
            SET r.AnnouncementTypes = a.AnnouncementTypes,
                r.ArriveLeadMinutes = a.ArriveLeadMinutes,
                r.LastAnnouncement = a.LastAnnouncement,
                r.NextAnnouncement = a.NextAnnouncement,
                r.NextAnnouncementType = a.NextAnnouncementType,
                r.NextTravelTimeUpdate = a.NextTravelTimeUpdate,
                r.Priority = a.Priority,
                r.TravelMiles = a.TravelMiles,
                r.TravelMinutes = a.TravelMinutes
            FROM AppointmentReminders r
            INNER JOIN Appointments a ON a.Id = r.AppointmentId
            WHERE r.Type = 0
            """);

        migrationBuilder.DropColumn(
            name: "AnnouncementTypes",
            table: "Appointments");

        migrationBuilder.DropColumn(
            name: "ArriveLeadMinutes",
            table: "Appointments");

        migrationBuilder.DropColumn(
            name: "LastAnnouncement",
            table: "Appointments");

        migrationBuilder.DropColumn(
            name: "NextAnnouncement",
            table: "Appointments");

        migrationBuilder.DropColumn(
            name: "NextAnnouncementType",
            table: "Appointments");

        migrationBuilder.DropColumn(
            name: "NextTravelTimeUpdate",
            table: "Appointments");

        migrationBuilder.DropColumn(
            name: "Priority",
            table: "Appointments");

        migrationBuilder.DropColumn(
            name: "TravelMiles",
            table: "Appointments");

        migrationBuilder.DropColumn(
            name: "TravelMinutes",
            table: "Appointments");
    }
}
