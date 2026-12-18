#nullable enable

using System;
using System.Linq;
using System.Text.Json;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Extensions;
using Xunit;

namespace NuttyTree.NetDaemon.Infrastructure.UnitTests.HomeAssistant;

public class CalendarEntityExtensions_Tests
{
    // Events as returned by the calendar.get_events action of Home Assistant
    private const string Response = """
        {"calendar.family":{"events":[
          {"start":"2026-12-19T14:00:00-06:00","end":"2026-12-19T15:00:00-06:00","summary":"Bruder Christmas","description":"Bring food","location":"2343 166th St E\nFaribault, MN 55021\nUSA","status":"confirmed"},
          {"start":"2026-12-20","end":"2026-12-21","summary":"Chris in the Kids Room","status":"confirmed"},
          {"start":"2026-12-20T18:00:00-06:00","end":"2026-12-20T18:15:00-06:00","summary":"Family Meeting","location":"Home","status":"confirmed"},
          {"start":"2027-02-06","end":"2027-02-14","summary":"Roblealto Mission Trip","location":"Campamento Roble Alto, Costa Rica","status":"confirmed"},
          {"start":"2026-12-21T00:00:00-06:00","end":"2026-12-22T00:00:00-06:00","summary":"Timed event that lasts a day","status":"confirmed"}
        ]}}
        """;

    [Fact]
    public void ParseEvents_DateOnlyStart_IsAllDay()
    {
        var appointments = CalendarEntityExtensions.ParseEvents(JsonElement.Parse(Response));

        Assert.Equal(
            [false, true, false, true, false],
            appointments.Select(a => a.IsAllDay));
    }

    [Fact]
    public void ParseEvents_ReadsTheEventFields()
    {
        var appointments = CalendarEntityExtensions.ParseEvents(JsonElement.Parse(Response));

        var appointment = appointments[0];
        Assert.Equal("Bruder Christmas", appointment.Summary);
        Assert.Equal("Bring food", appointment.Description);
        Assert.Equal("2343 166th St E\nFaribault, MN 55021\nUSA", appointment.Location);
        Assert.Equal(new DateTime(2026, 12, 19, 20, 0, 0, DateTimeKind.Utc), appointment.Start);
        Assert.Equal(new DateTime(2026, 12, 19, 21, 0, 0, DateTimeKind.Utc), appointment.End);
    }

    [Fact]
    public void ParseEvents_EventWithoutLocationOrDescription_HasEmptyValues()
    {
        var appointments = CalendarEntityExtensions.ParseEvents(JsonElement.Parse(Response));

        Assert.Equal(string.Empty, appointments[1].Location);
        Assert.Equal(string.Empty, appointments[1].Description);
    }

    [Fact]
    public void ParseEvents_NoEvents_ReturnsNothing()
    {
        Assert.Empty(CalendarEntityExtensions.ParseEvents(JsonElement.Parse("""{"calendar.family":{"events":[]}}""")));
    }
}
