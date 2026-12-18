using System.Globalization;
using NetDaemon.HassModel;
using NuttyTree.NetDaemon.Application.AppointmentReminders.Options;
using NuttyTree.NetDaemon.Application.People;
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

    /// <summary>
    /// How many minutes before it starts that the people get to an appointment. It is what the appointment says (LeadTime) or none
    /// when it is at home, and otherwise the longest of the lead times of the people that are going and are home, or of all of the
    /// people going when none of them are home. An appointment without people is for everyone.
    /// When the appointment is the first one of an announcement that other people ride along with it is the longest of that and the
    /// lead times of the people that are leaving, because they all get there for the first appointment.
    /// </summary>
    public static int GetLeadMinutes(this AppointmentEntity appointment, AppointmentRemindersOptions options, IHaContext haContext, ReminderGroup? group = null)
    {
        var leadMinutes = GetOwnLeadMinutes(appointment, options, haContext);
        if (group == null || group.Anchor != appointment || appointment.GetLocationCoordinates().Equals(options.HomeLocation))
        {
            return leadMinutes;
        }

        return Math.Max(leadMinutes, GetPeopleLeadMinutes(group.People, options, haContext));
    }

    /// <summary>
    /// Who is home changes so the lead time is worked out again, and the announcements are moved when it is not the same. Returns
    /// whether it changed.
    /// </summary>
    public static bool UpdateLeadMinutes(this AppointmentEntity appointment, AppointmentRemindersOptions options, IHaContext haContext, ReminderGroup? group = null)
    {
        var leadMinutes = appointment.GetLeadMinutes(options, haContext, group);
        if (appointment.ArriveLeadMinutes == leadMinutes)
        {
            return false;
        }

        appointment.ArriveLeadMinutes = leadMinutes;
        appointment.SetNextAnnouncementDateTime();
        return true;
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

    // The message is for the people given, or all of the people of the appointment, and for the summaries given, or the appointment
    public static string GetReminderMessage(
        this AppointmentEntity appointment,
        AppointmentRemindersOptions options,
        IReadOnlyList<string>? people = null,
        IReadOnlyList<string>? summaries = null)
    {
        people = PeopleList.Order(people ?? appointment.GetPeople());
        var summary = summaries == null ? appointment.Summary : PeopleList.ToSentence(summaries);
        var isAtHome = appointment.GetLocationCoordinates().Equals(options.HomeLocation);
        var reminderMessage = string.Empty;

        if (people.Count == 0)
        {
            reminderMessage += "you";
            reminderMessage += isAtHome ? " have " : " need to leave for ";
        }
        else
        {
            reminderMessage += PeopleList.ToSentence(people);
            reminderMessage += (isAtHome, people.Count > 1) switch
            {
                (true, false) => " has ",
                (true, true) => " have ",
                (false, false) => " needs to leave for ",
                (false, true) => " need to leave for ",
            };
        }

        if (appointment.TravelMinutes == null && !isAtHome)
        {
            var subject = people.Count == 0 ? "you need" : people.Count == 1 ? $"{people[0]} needs" : $"{PeopleList.ToSentence(people)} need";
            return $"I could not determine the travel time for {summary}, but {subject} to be there in approximately {FormatMinutes((appointment.NextAnnouncementType ?? 0) + DefaultTravelMinutes)}";
        }

        reminderMessage += summary;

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

    // An announcement that is part of another appointment's is moved on without it being the last one that was announced
    public static void UpdateNextAnnouncementTypeAndTime(this AppointmentEntity appointment, bool announced = true)
    {
        if (announced)
        {
            appointment.LastAnnouncement = DateTime.UtcNow;
        }

        appointment.NextAnnouncementType = appointment.GetAnnouncementTypes()
            .First(t => t < appointment.NextAnnouncementType);
        appointment.SetNextAnnouncementDateTime();
    }

    private static int GetOwnLeadMinutes(AppointmentEntity appointment, AppointmentRemindersOptions options, IHaContext haContext)
    {
        if (appointment.Calendar == FamilyCalendarEntityId && appointment.TryGetIntOverrideValue("LeadTime", out var leadTime))
        {
            return leadTime;
        }

        return appointment.GetLocationCoordinates().Equals(options.HomeLocation)
            ? 0
            : GetPeopleLeadMinutes(appointment.GetPeople(), options, haContext);
    }

    // The longest of the people that are home, or of all of them when none are. Without people it is everyone.
    private static int GetPeopleLeadMinutes(IReadOnlyList<string> people, AppointmentRemindersOptions options, IHaContext haContext)
    {
        if (people.Count == 0)
        {
            people = Everyone;
        }

        var peopleAtHome = haContext.GetPeopleAtHome(people);
        return (peopleAtHome.Count > 0 ? peopleAtHome : people).Max(options.GetLeadMinutes);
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
