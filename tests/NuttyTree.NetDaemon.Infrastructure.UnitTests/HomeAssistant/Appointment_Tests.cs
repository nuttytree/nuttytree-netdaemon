using System;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;
using Xunit;

namespace NuttyTree.NetDaemon.Infrastructure.UnitTests.HomeAssistant;

public class Appointment_Tests
{
    private static readonly DateTime Start = new(2026, 1, 5, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Constructor_NullDescriptionAndLocation_BecomeEmpty()
    {
        var appointment = Create(location: null);

        Assert.Equal(string.Empty, appointment.Description);
        Assert.Equal(string.Empty, appointment.Location);
    }

    [Fact]
    public void Constructor_ConvertsTimesToUtc()
    {
        var local = new DateTime(2026, 1, 5, 10, 0, 0, DateTimeKind.Local);

        var appointment = Create(start: local, end: local.AddHours(1));

        Assert.Equal(DateTimeKind.Utc, appointment.Start.Kind);
        Assert.Equal(local.ToUniversalTime(), appointment.Start);
        Assert.Equal(local.AddHours(1).ToUniversalTime(), appointment.End);
    }

    [Fact]
    public void Id_CalendarNotSet_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => Create().Id);
    }

    [Fact]
    public void SetCalendar_SetsCalendarAndStableSha256Id()
    {
        var first = Create();
        var second = Create();

        first.SetCalendar("calendar.family");
        second.SetCalendar("calendar.family");

        Assert.Equal("calendar.family", first.Calendar);
        Assert.Equal(64, first.Id.Length);
        Assert.Equal(first.Id, second.Id);
    }

    [Fact]
    public void SetCalendar_DifferentCalendarOrSummary_ProducesDifferentIds()
    {
        var family = Create();
        var scouts = Create();
        var other = Create(summary: "Other");
        family.SetCalendar("calendar.family");
        scouts.SetCalendar("calendar.scouts");
        other.SetCalendar("calendar.family");

        Assert.NotEqual(family.Id, scouts.Id);
        Assert.NotEqual(family.Id, other.Id);
    }

    [Fact]
    public void SetCalendar_CalledTwice_Throws()
    {
        var appointment = Create();
        appointment.SetCalendar("calendar.family");

        Assert.Throws<InvalidOperationException>(() => appointment.SetCalendar("calendar.family"));
    }

    [Theory]
    [InlineData(0, 0, 23, 59, true)]
    [InlineData(0, 0, 23, 55, true)]
    [InlineData(0, 0, 23, 54, false)]
    [InlineData(9, 0, 23, 59, false)]
    [InlineData(0, 0, 12, 0, false)]
    public void IsAllDay_ReturnsExpected(int startHour, int startMinute, int endHour, int endMinute, bool expected)
    {
        var day = new DateTime(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc);

        var appointment = Create(start: day.AddHours(startHour).AddMinutes(startMinute), end: day.AddHours(endHour).AddMinutes(endMinute));

        Assert.Equal(expected, appointment.IsAllDay);
    }

    private static Appointment Create(string summary = "Dentist", string? location = "Office", DateTime? start = null, DateTime? end = null)
        => new(summary, null, location, start ?? Start, end ?? Start.AddHours(1));
}
