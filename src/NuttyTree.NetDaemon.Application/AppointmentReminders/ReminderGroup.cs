using NuttyTree.NetDaemon.Infrastructure.Database.Entities;

namespace NuttyTree.NetDaemon.Application.AppointmentReminders;

/// <summary>
/// An announcement, it is made at the time the first appointment needs to be left for.
/// </summary>
/// <param name="Anchor">The first appointment, its reminders are the ones that are announced.</param>
/// <param name="Appointments">All the appointments that the announcement is for, in the order that they start.</param>
/// <param name="People">The people that need to leave.</param>
/// <param name="IsGeneric">One of the appointments has no people so the announcement is not for specific people.</param>
/// <param name="Priority">One of the appointments has a priority reminder.</param>
public sealed record ReminderGroup(
    AppointmentEntity Anchor,
    IReadOnlyList<AppointmentEntity> Appointments,
    IReadOnlyList<string> People,
    bool IsGeneric,
    bool Priority);
