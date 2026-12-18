using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;
using static NuttyTree.NetDaemon.Application.AppointmentReminders.AppointmentConstants;

namespace NuttyTree.NetDaemon.Application.AppointmentReminders.Options;

internal sealed class AppointmentRemindersOptions
{
    public int AppointmentUpdatesSchedulePeriod { get; set; } = 60;

    public string? HomeAddress { get; set; }

    public LocationCoordinates? HomeLocation { get; set; }

    public string? IgnoreScoutsAppointmntRegex { get; set; }

    public int MaxReminderMiles { get; set; } = 100;

    // How long before the start of an appointment people get there, for people that are not in the lead minutes by person
    public int DefaultStartLeadMinutes { get; set; } = 5;

    public Dictionary<string, int> PersonLeadMinutes { get; set; } = new(StringComparer.OrdinalIgnoreCase) { [Melissa] = 10 };

    public bool NotificationOfExceptions { get; set; } = true;

    public int GetLeadMinutes(string person)
        => PersonLeadMinutes.TryGetValue(person, out var minutes) ? minutes : DefaultStartLeadMinutes;
}
