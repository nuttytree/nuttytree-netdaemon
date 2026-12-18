using System.Globalization;
using System.Text.Json;
using NuttyTree.NetDaemon.Infrastructure.Extensions;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;

namespace NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Extensions;

public static class CalendarEntityExtensions
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static Task<IList<Appointment>> GetEventsAsync(this CalendarEntity entity, DateTime start, TimeSpan duration)
        => GetEventsAsync(entity, start, start.Add(duration));

    public static async Task<IList<Appointment>> GetEventsAsync(this CalendarEntity entity, DateTime? start = null, DateTime? end = null)
    {
        ArgumentNullException.ThrowIfNull(entity, nameof(entity));

        var response = await entity.HaContext.CallServiceWithResponseAsync(
            "calendar",
            "get_events",
            entity.ToServiceTarget(),
            new { start_date_time = $"{start ?? DateTime.Now:yyyy-MM-ddTH:mm:ssZ}", end_date_time = $"{end ?? DateTime.MaxValue:yyyy-MM-ddTH:mm:ssZ}" });
        var appointments = response == null ? [] : ParseEvents(response.Value);
        appointments.ForEach(a => a.SetCalendar(entity.EntityId));

        return appointments;
    }

    // The response has the events of each calendar that was asked for: { "calendar.family": { "events": [ ... ] } }
    internal static List<Appointment> ParseEvents(JsonElement response)
    {
        var events = response.EnumerateObject().First().Value.GetProperty("events");
        var appointments = events.Deserialize<List<Appointment>>(SerializerOptions)!;

        // The start of an all day event is a date (2026-12-20), which is lost when it is converted to a date and time
        foreach (var (appointment, calendarEvent) in appointments.Zip(events.EnumerateArray()))
        {
            appointment.IsAllDay = calendarEvent.TryGetProperty("start", out var start)
                && start.ValueKind == JsonValueKind.String
                && DateOnly.TryParseExact(start.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
        }

        return appointments;
    }
}
