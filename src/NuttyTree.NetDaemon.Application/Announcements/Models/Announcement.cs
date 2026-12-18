using NuttyTree.NetDaemon.Application.People;

namespace NuttyTree.NetDaemon.Application.Announcements.Models;

internal sealed class Announcement
{
    public Announcement(
        string message,
        AnnouncementType type,
        AnnouncementPriority priority,
        string? person)
    {
        Message = message;
        Type = type;
        Priority = priority;
        People = PeopleList.Parse(person);
    }

    public DateTime QueuedAt { get; } = DateTime.UtcNow;

    public TaskCompletionSource IsComplete { get; } = new TaskCompletionSource();

    public string Message { get; }

    public AnnouncementType Type { get; }

    public AnnouncementPriority Priority { get; }

    public IReadOnlyList<string> People { get; }
}
