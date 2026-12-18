using NuttyTree.NetDaemon.Application.AppointmentReminders.Extensions;
using NuttyTree.NetDaemon.Infrastructure.Database.Entities;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;
using static NuttyTree.NetDaemon.Application.AppointmentReminders.AppointmentConstants;

namespace NuttyTree.NetDaemon.Application.AppointmentReminders;

/// <summary>
/// Works out which reminders are announced so that the same people are not told more than once to go to the same place.
/// <list type="bullet">
/// <item>People that are already at the place for an earlier appointment (it ended no more than the grouping minutes before the
/// start) do not need to be told to leave for the next one.</item>
/// <item>The people that do need to leave ride together if the appointments start within the grouping minutes of the first one
/// that is announced, they are told to leave for the first one and the others are not announced.</item>
/// <item>An appointment without people is for everyone but its announcement is not for specific people.</item>
/// </list>
/// </summary>
public static class AppointmentGrouping
{
    /// <summary>
    /// The announcements, by the id of the appointment that is announced. The other appointments are not announced, they are either
    /// part of one of the announcements or everybody going is already there.
    /// </summary>
    public static IReadOnlyDictionary<string, ReminderGroup> GetReminderGroups(IEnumerable<AppointmentEntity> appointments, LocationCoordinates? homeLocation)
    {
        var groups = new Dictionary<string, ReminderGroup>();
        var awayAppointments = new List<AppointmentEntity>();
        foreach (var appointment in appointments)
        {
            if (IsAtHome(appointment, homeLocation))
            {
                // Nobody goes anywhere so there is nothing to group
                var people = appointment.GetPeople();
                groups[appointment.Id] = new ReminderGroup(appointment, [appointment], people, people.Count == 0, appointment.Priority);
            }
            else
            {
                awayAppointments.Add(appointment);
            }
        }

        foreach (var place in GroupByPlace(awayAppointments))
        {
            AddReminderGroups(place.OrderBy(a => a.StartDateTime).ThenBy(a => a.Id, StringComparer.Ordinal), groups);
        }

        return groups;
    }

    private static bool IsAtHome(AppointmentEntity appointment, LocationCoordinates? homeLocation)
        => homeLocation != null && appointment.HasLocationCoordinates() && appointment.GetLocationCoordinates().Equals(homeLocation);

    private static List<List<AppointmentEntity>> GroupByPlace(IEnumerable<AppointmentEntity> appointments)
    {
        var places = new List<List<AppointmentEntity>>();
        foreach (var appointment in appointments)
        {
            var matches = places.Where(p => p.Any(a => IsSamePlace(a, appointment))).ToList();
            if (matches.Count == 0)
            {
                places.Add([appointment]);
                continue;
            }

            // The appointment can connect places that were not the same until now
            matches[0].Add(appointment);
            foreach (var other in matches.Skip(1))
            {
                matches[0].AddRange(other);
                places.Remove(other);
            }
        }

        return places;
    }

    private static bool IsSamePlace(AppointmentEntity first, AppointmentEntity second)
    {
        if (first.HasLocationCoordinates() && second.HasLocationCoordinates())
        {
            return first.GetLocationCoordinates().GetDistanceMiles(second.GetLocationCoordinates()) <= SamePlaceMiles;
        }

        // Without coordinates all that is known about the place is the address
        return !string.IsNullOrWhiteSpace(first.Location)
            && string.Equals(NormalizeAddress(first.Location), NormalizeAddress(second.Location), StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeAddress(string? address)
        => string.Join(' ', (address ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    // The appointments are all at the same place in the order that they start
    private static void AddReminderGroups(IEnumerable<AppointmentEntity> appointments, Dictionary<string, ReminderGroup> groups)
    {
        var builders = new List<GroupBuilder>();
        var presentUntil = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        foreach (var appointment in appointments)
        {
            var people = appointment.GetPeople();
            var isGeneric = people.Count == 0;
            var attendees = isGeneric ? Everyone : people;

            var peopleToLeave = attendees
                .Where(p => !presentUntil.TryGetValue(p, out var end) || end.AddMinutes(GroupingMinutes) < appointment.StartDateTime)
                .ToList();
            if (peopleToLeave.Count > 0)
            {
                var builder = builders.LastOrDefault(b => b.Anchor.StartDateTime.AddMinutes(GroupingMinutes) >= appointment.StartDateTime);
                if (builder == null)
                {
                    builder = new GroupBuilder(appointment);
                    builders.Add(builder);
                }

                builder.Add(appointment, peopleToLeave, isGeneric);
            }

            var appointmentEnd = appointment.EndDateTime ?? appointment.StartDateTime.AddMinutes(DefaultAppointmentMinutes);
            foreach (var person in attendees)
            {
                if (!presentUntil.TryGetValue(person, out var end) || end < appointmentEnd)
                {
                    presentUntil[person] = appointmentEnd;
                }
            }
        }

        foreach (var builder in builders)
        {
            groups[builder.Anchor.Id] = builder.Build();
        }
    }

    // Everybody that is named goes in the same order every time
    private static int GetPersonOrder(string person)
    {
        var index = Everyone.ToList().FindIndex(p => string.Equals(p, person, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? Everyone.Count : index;
    }

    private sealed class GroupBuilder
    {
        private readonly List<AppointmentEntity> appointments = [];

        private readonly HashSet<string> people = new(StringComparer.OrdinalIgnoreCase);

        private bool isGeneric;

        public GroupBuilder(AppointmentEntity anchor)
        {
            Anchor = anchor;
        }

        public AppointmentEntity Anchor { get; }

        public void Add(AppointmentEntity appointment, IEnumerable<string> peopleToLeave, bool appointmentIsGeneric)
        {
            appointments.Add(appointment);
            people.UnionWith(peopleToLeave);
            isGeneric |= appointmentIsGeneric;
        }

        public ReminderGroup Build()
            => new(
                Anchor,
                appointments,
                people.OrderBy(GetPersonOrder).ThenBy(p => p, StringComparer.OrdinalIgnoreCase).ToList(),
                isGeneric,
                appointments.Any(a => a.Priority));
    }
}
