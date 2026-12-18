using NetDaemon.HassModel;
using NuttyTree.NetDaemon.Application.AppointmentReminders.Extensions;
using NuttyTree.NetDaemon.Application.AppointmentReminders.Options;
using NuttyTree.NetDaemon.Application.People;

namespace NuttyTree.NetDaemon.Application.AppointmentReminders;

internal static class ReminderGroupExtensions
{
    /// <summary>
    /// What is said for an announcement and who it is for. Only the people that are home are told that they need to leave, so
    /// somebody that is on their way from work is not named. The announcement is for all of the people, it is not made at all if
    /// none of them are home. An announcement that is not for specific people is not for anyone in particular.
    /// </summary>
    public static (string Message, string? People) GetAnnouncement(this ReminderGroup group, AppointmentRemindersOptions options, IHaContext haContext)
    {
        var people = group.IsGeneric ? [] : group.People;
        var peopleAtHome = haContext.GetPeopleAtHome(people);

        // The announcement is dropped when nobody is home so the people to name only matter if somebody comes home before it is made
        var message = group.Anchor.GetReminderMessage(
            options,
            peopleAtHome.Count > 0 ? peopleAtHome : people,
            group.Appointments.Select(a => a.Summary).ToList());
        return (message, PeopleList.Join(people));
    }
}
