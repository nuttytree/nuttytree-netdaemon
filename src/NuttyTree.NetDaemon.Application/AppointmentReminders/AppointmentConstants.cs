using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;

namespace NuttyTree.NetDaemon.Application.AppointmentReminders;

internal static class AppointmentConstants
{
    public const string FamilyCalendarEntityId = "calendar.family";

    public const string ScoutsCalendarEntityId = "calendar.troop_479";

    public const string ChrisChurchCalendarEntityId = "calendar.chris_church";

    public const string MaysonChurchCalendarEntityId = "calendar.mayson_church";

    public const string RidgewoodChurchName = "Ridgewood Church";

    public const string Chris = nameof(Chris);

    public const string Melissa = nameof(Melissa);

    public const string Mayson = nameof(Mayson);

    // Used to time announcements when the travel time could not be determined, most places we go are fairly close
    public const int DefaultTravelMinutes = 15;

    // When an address can't be found, retry a few times in case the map data changes, then give up and keep using the default travel time
    public const int MaxLocationLookupAttempts = 5;

    public const int LocationLookupRetryMinutes = 60;

    // Appointments at the same place that start within this many minutes of the first one are gone to together, and
    // people are still at the place for the next appointment if they only left this many minutes of it
    public const int GroupingMinutes = 30;

    // Appointments this close together are at the same place
    public const double SamePlaceMiles = 0.25;

    // How long an appointment lasts when its end time is not known
    public const int DefaultAppointmentMinutes = 60;

    // Who is going to an appointment that has no people, and the order that people are named in
    public static readonly IReadOnlyList<string> Everyone = [Melissa, Chris, Mayson];

    public static readonly LocationCoordinates RidgewoodChurchLocation = new() { Latitude = 44.923126220703125, Longitude = -93.50469207763672 };

    public static readonly LocationCoordinates DefaultScoutsLocation = new() { Latitude = 44.83056640625, Longitude = -93.43046569824219 };

    public static bool IsChurchCalendar(string calendar)
        => calendar == ChrisChurchCalendarEntityId || calendar == MaysonChurchCalendarEntityId;
}
