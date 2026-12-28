using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using NetDaemon.HassModel;
using NuttyTree.NetDaemon.Application.AppointmentReminders.Options;
using NuttyTree.NetDaemon.Application.People;
using NuttyTree.NetDaemon.Infrastructure.Database.Entities;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;
using static NuttyTree.NetDaemon.Application.AppointmentReminders.AppointmentConstants;

namespace NuttyTree.NetDaemon.Application.AppointmentReminders.Extensions;

internal static partial class AppointmentEntityExtensions
{
    public static string? GetOverrideValue(this AppointmentEntity appointment, string valueName)
    {
        return appointment.Description?
                .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Split(':', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                .Where(sl => sl.Length == 2)
                .FirstOrDefault(sl => sl[0].CaseInsensitiveEquals(valueName))?
                .Last();
    }

    public static bool TryGetOverrideValue(this AppointmentEntity appointment, string valueName, [MaybeNullWhen(false)] out string value)
    {
        value = GetOverrideValue(appointment, valueName);
        return value != null;
    }

    public static bool? GetBoolOverrideValue(this AppointmentEntity appointment, string valueName)
    {
        var stringValue = appointment.GetOverrideValue(valueName);
        return stringValue == null ? null : stringValue.CaseInsensitiveEquals("true") || stringValue.CaseInsensitiveEquals("yes");
    }

    public static bool TryGetBoolOverrideValue(this AppointmentEntity appointment, string valueName, out bool value)
    {
        var maybeValue = appointment.GetBoolOverrideValue(valueName);
        value = maybeValue ?? false;
        return maybeValue != null;
    }

    public static int? GetIntOverrideValue(this AppointmentEntity appointment, string valueName)
    {
        var stringValue = appointment.GetOverrideValue(valueName);
        return stringValue == null
            ? null
            : int.TryParse(stringValue, out var intValue)
                ? intValue
                : null;
    }

    public static bool TryGetIntOverrideValue(this AppointmentEntity appointment, string valueName, out int value)
    {
        var maybeValue = appointment.GetIntOverrideValue(valueName);
        value = maybeValue ?? 0;
        return maybeValue != null;
    }

    public static bool HasChanged(this AppointmentEntity existing, Appointment updated)
    {
        if (existing.Id != updated.Id)
        {
            throw new InvalidOperationException("Not the same appointment");
        }

        return existing.Description != updated.Description;
    }

    public static AppointmentEntity Update(this AppointmentEntity existing, Appointment updated)
    {
        if (existing.Id != updated.Id)
        {
            throw new InvalidOperationException("Not the same appointment");
        }

        existing.Description = updated.Description;
        existing.EndDateTime = updated.End;

        return existing;
    }

    public static IReadOnlyList<string> GetPeople(this AppointmentEntity appointment)
        => PeopleList.Parse(appointment.People);

    public static void SetAppointmentPeople(this AppointmentEntity appointment)
    {
        if (appointment.Calendar == ScoutsCalendarEntityId)
        {
            appointment.People = Mayson;
        }
        else if (appointment.Calendar == ChrisChurchCalendarEntityId)
        {
            appointment.People = Chris;
        }
        else if (appointment.Calendar == MaysonChurchCalendarEntityId)
        {
            appointment.People = Mayson;
        }
        else if (appointment.TryGetOverrideValue("People", out var people) || appointment.TryGetOverrideValue("Person", out people))
        {
            appointment.People = PeopleList.Join(PeopleList.Order(PeopleList.Parse(people).Select(NormalizeName)));
        }
        else
        {
            // "Chris' dentist", "Melissa's dentist" or "Chris' and Melissa's dinner" is for those people, and is read as "his dentist"
            var match = PossessiveSummary().Match(appointment.Summary);
            if (match.Success)
            {
                // Every name but the last can have its own possessive: "Chris' and Melissa's"
                var names = PeopleList.Order(PeopleList.Parse(match.Groups["names"].Value)
                    .Select(n => NormalizeName(PossessiveSuffix().Replace(n, string.Empty)))
                    .Distinct())
                    .ToList();
                appointment.People = PeopleList.Join(names);
                appointment.Summary = $"{GetPronoun(names)} {appointment.Summary[match.Length..]}";
            }
        }
    }

    // The summary of a church event is generic ("Kids Sunday Morning Programing") but its description says what is being done:
    // "Little Yellow: Nursery (10:20am Service)  - Lead Teacher" is announced as "Little Yellow Nursery"
    public static void SetChurchAssignmentSummary(this AppointmentEntity appointment)
    {
        if (!IsChurchCalendar(appointment.Calendar))
        {
            return;
        }

        var firstLine = appointment.Description?
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault();
        if (firstLine == null)
        {
            return;
        }

        var name = Parentheses().Replace(firstLine, " ");
        var roleStart = name.IndexOf(" - ", StringComparison.Ordinal);
        if (roleStart >= 0)
        {
            name = name[..roleStart];
        }

        name = string.Join(' ', name.Replace(':', ' ').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (name.Length > 0)
        {
            appointment.Summary = name;
        }
    }

    public static LocationCoordinates? GetKnownLocationCoordinates(this AppointmentEntity appointment, AppointmentRemindersOptions options)
    {
        if (IsChurchCalendar(appointment.Calendar))
        {
            return RidgewoodChurchLocation;
        }

        if (appointment.Calendar == FamilyCalendarEntityId &&
            (appointment.Location!.Replace(" ", string.Empty, StringComparison.Ordinal)
                !.Contains(options.HomeAddress!.Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase)
                    || string.Equals(appointment.Location, "Home", StringComparison.OrdinalIgnoreCase)))
        {
            return options.HomeLocation;
        }
        else if (appointment.Calendar == FamilyCalendarEntityId &&
            appointment.Location!.Replace(" ", string.Empty, StringComparison.Ordinal)
                !.Contains("RidgewoodChurch", StringComparison.OrdinalIgnoreCase))
        {
            return RidgewoodChurchLocation;
        }
        else if (appointment.Calendar == ScoutsCalendarEntityId &&
            (appointment.Location!.Contains("Various Sites in EP", StringComparison.OrdinalIgnoreCase)
            || appointment.Location.Contains("Other or TBD", StringComparison.OrdinalIgnoreCase)
            || appointment.Location.Contains("Pax Christi", StringComparison.OrdinalIgnoreCase)))
        {
            // If any these values are in the location odds are it will be at the Church or somewhere close so drive time will be similar
            return DefaultScoutsLocation;
        }
        else if (appointment.Calendar == ScoutsCalendarEntityId &&
            (appointment.Location!.Contains("Zoom", StringComparison.OrdinalIgnoreCase)
            || appointment.Location.Contains("Online", StringComparison.OrdinalIgnoreCase)))
        {
            // If it is online it will be at home
            return options.HomeLocation;
        }

        return null;
    }

    public static void SetLocationCoordinates(this AppointmentEntity appointment, LocationCoordinates coordinates)
    {
        appointment.Latitude = coordinates.Latitude;
        appointment.Longitude = coordinates.Longitude;
    }

    public static bool HasLocationCoordinates(this AppointmentEntity appointment)
        => appointment.Latitude.HasValue
            && appointment.Longitude.HasValue
            && !appointment.GetLocationCoordinates().Equals(LocationCoordinates.Empty);

    public static bool CanLookUpLocation(this AppointmentEntity appointment)
        => appointment.LocationLookupAttempts < MaxLocationLookupAttempts
            && (appointment.LastLocationLookup == null || appointment.LastLocationLookup <= DateTime.UtcNow.AddMinutes(-LocationLookupRetryMinutes));

    public static LocationCoordinates GetLocationCoordinates(this AppointmentEntity appointment)
    {
        return new LocationCoordinates
        {
            Latitude = appointment.Latitude ?? 0,
            Longitude = appointment.Longitude ?? 0,
        };
    }

    public static void SetAppointmentReminderOptions(this AppointmentEntity appointment, AppointmentRemindersOptions options, IHaContext haContext)
    {
        appointment.SetDefaultAnnouncementTypes(120, 60, 30, 15, 0);
        appointment.ArriveLeadMinutes = appointment.GetLeadMinutes(options, haContext);

        if (appointment.Calendar == FamilyCalendarEntityId)
        {
            if (appointment.TryGetOverrideValue("Reminders", out var reminders))
            {
                appointment.AnnouncementTypes = reminders;
            }

            if (appointment.TryGetBoolOverrideValue("Priority", out var priority))
            {
                appointment.Priority = priority;
            }
        }

        if (appointment.Calendar == ScoutsCalendarEntityId && !string.IsNullOrWhiteSpace(options.IgnoreScoutsAppointmntRegex) && new Regex(options.IgnoreScoutsAppointmntRegex).IsMatch(appointment.Summary))
        {
            appointment.CancelReminder();
        }

        appointment.SetNextAnnouncementType();

        appointment.NextTravelTimeUpdate = appointment.NextAnnouncementType == -1 ? null : DateTime.MinValue;
    }

    private static string NormalizeName(string name)
    {
        foreach (var knownName in new[] { Chris, Melissa, Mayson })
        {
            if (name.CaseInsensitiveEquals(knownName))
            {
                return knownName;
            }
        }

        return name;
    }

    private static string GetPronoun(List<string> names)
    {
        if (names.Count > 1)
        {
            return "their";
        }

        return names[0] == Melissa ? "her" : "his";
    }

    [GeneratedRegex(@"\([^)]*\)")]
    private static partial Regex Parentheses();

    [GeneratedRegex(@"['’]s?$")]
    private static partial Regex PossessiveSuffix();

    [GeneratedRegex(@"^(?<names>(?:chris|melissa|mayson)(?:['’]s?)?(?:\s*(?:,|&|\band\b)\s*(?:chris|melissa|mayson))*)['’]s?\s+", RegexOptions.IgnoreCase)]
    private static partial Regex PossessiveSummary();
}
