using System.Globalization;
using NuttyTree.NetDaemon.Application.AppointmentReminders.Options;
using NuttyTree.NetDaemon.Infrastructure.Database.Entities;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;
using static NuttyTree.NetDaemon.Application.AppointmentReminders.AppointmentConstants;

namespace NuttyTree.NetDaemon.Application.AppointmentReminders.Extensions;

internal static class AppointmentReminderExtensions
{
    public static void CancelReminder(this AppointmentEntity appointment)
    {
        appointment.NextAnnouncementType = -1;
        appointment.NextAnnouncement = null;
        appointment.NextTravelTimeUpdate = null;
    }

    public static DateTime GetArriveDateTime(this AppointmentEntity appointment)
        => appointment.StartDateTime.AddMinutes(-1 * appointment.ArriveLeadMinutes ?? 0);

    public static DateTime GetLeaveDateTime(this AppointmentEntity appointment)
        => appointment.GetArriveDateTime()
            .AddMinutes(-1 * (appointment.TravelMinutes ?? DefaultTravelMinutes));

    public static void SetTravelTime(this AppointmentEntity appointment, TravelTime? travelTime, AppointmentRemindersOptions options)
    {
        if (travelTime == null)
        {
            // We couldn't determine the travel time so try again soon and in the meantime announce based on the default travel time
            appointment.NextTravelTimeUpdate = DateTime.UtcNow.AddMinutes(5);
            appointment.SetNextAnnouncementDateTime();
        }
        else
        {
            appointment.TravelMiles = travelTime.Miles;
            appointment.TravelMinutes = travelTime.Minutes;
            if (travelTime.Miles > options.MaxReminderMiles)
            {
                appointment.CancelReminder();
            }
            else
            {
                var arriveDateTime = appointment.GetArriveDateTime();
                appointment.NextTravelTimeUpdate = appointment.GetLocationCoordinates().Equals(options.HomeLocation)
                    ? null
                    : arriveDateTime.AddHours(-5) > DateTime.UtcNow
                        ? arriveDateTime.AddHours(-4)
                        : DateTime.UtcNow.AddMinutes(5);
                appointment.SetNextAnnouncementDateTime();
            }
        }
    }

    public static void SetLocationNotFound(this AppointmentEntity appointment)
    {
        // Announce based on the default travel time and look for the location again later, unless we have already given up
        appointment.NextTravelTimeUpdate = appointment.LocationLookupAttempts < MaxLocationLookupAttempts
            ? (appointment.LastLocationLookup ?? DateTime.UtcNow).AddMinutes(LocationLookupRetryMinutes)
            : null;
        appointment.SetNextAnnouncementDateTime();
    }

    public static void SetDefaultAnnouncementTypes(this AppointmentEntity appointment, params int[] announcementTypes)
    {
        appointment.AnnouncementTypes ??= string.Join(',', announcementTypes);
    }

    public static List<int> GetAnnouncementTypes(this AppointmentEntity appointment)
    {
        var announcementTypes = appointment.AnnouncementTypes == null
            ? new List<int>()
            : appointment.AnnouncementTypes
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Distinct()
                .Where(t => int.TryParse(t, out var typeInt) && typeInt >= 0 && typeInt <= 120)
                .Select(t => int.Parse(t, CultureInfo.InvariantCulture))
                .OrderByDescending(t => t)
                .ToList();
        announcementTypes.Add(-1);
        return announcementTypes;
    }

    public static void SetNextAnnouncementType(this AppointmentEntity appointment)
    {
        appointment.NextAnnouncementType = appointment.GetAnnouncementTypes()
            .First(t => t <= (appointment.NextAnnouncementType ?? 120));
    }

    public static string GetReminderMessage(this AppointmentEntity appointment, AppointmentRemindersOptions options)
    {
        var isAtHome = appointment.GetLocationCoordinates().Equals(options.HomeLocation);
        var reminderMessage = string.Empty;

        if (appointment.Person == null)
        {
            reminderMessage += "you";
            reminderMessage += isAtHome ? " have " : " need to leave for ";
        }
        else
        {
            reminderMessage += appointment.Person;
            reminderMessage += isAtHome ? " has " : " needs to leave for ";
        }

        if (appointment.TravelMinutes == null && !isAtHome)
        {
            return $"I could not determine the travel time for {appointment.Summary}, but {(appointment.Person == null ? "you need" : $"{appointment.Person} needs")} to be there in approximately {FormatMinutes((appointment.NextAnnouncementType ?? 0) + DefaultTravelMinutes)}";
        }

        reminderMessage += appointment.Summary;

        reminderMessage += appointment.NextAnnouncementType switch
        {
            120 => $" in {(isAtHome ? null : "approximately")} 2 hours",
            90 => $" in {(isAtHome ? null : "approximately")} 1 and a half hours",
            60 => $" in {(isAtHome ? null : "approximately")} 1 hour",
            0 => $" right now",
            _ => $" in {(isAtHome ? null : "approximately")} {appointment.NextAnnouncementType} minutes",
        };

        return reminderMessage;
    }

    public static void UpdateNextAnnouncementTypeAndTime(this AppointmentEntity appointment)
    {
        appointment.LastAnnouncement = DateTime.UtcNow;
        appointment.NextAnnouncementType = appointment.GetAnnouncementTypes()
            .First(t => t < appointment.NextAnnouncementType);
        appointment.SetNextAnnouncementDateTime();
    }

    private static void SetNextAnnouncementDateTime(this AppointmentEntity appointment)
    {
        appointment.NextAnnouncement = appointment.NextAnnouncementType == -1
            ? null
            : appointment.GetLeaveDateTime()
                .AddMinutes(-1 * (int?)appointment.NextAnnouncementType ?? 0);
    }

    private static string FormatMinutes(int minutes)
    {
        var hours = minutes / 60;
        var remainingMinutes = minutes % 60;
        var hoursText = hours == 1 ? "1 hour" : $"{hours} hours";
        return hours == 0
            ? $"{remainingMinutes} minutes"
            : remainingMinutes == 0
                ? hoursText
                : $"{hoursText} and {remainingMinutes} minutes";
    }
}
