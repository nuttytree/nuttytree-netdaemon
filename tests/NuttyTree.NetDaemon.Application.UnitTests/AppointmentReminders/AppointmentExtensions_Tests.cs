#nullable enable

using System;
using NuttyTree.NetDaemon.Application.AppointmentReminders.Extensions;
using NuttyTree.NetDaemon.Infrastructure.Database.Entities;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;
using Xunit;

namespace NuttyTree.NetDaemon.Application.UnitTests.AppointmentReminders;

public class AppointmentExtensions_Tests
{
    private static readonly DateTime Start = new(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void GetOverrideValue_FindsValueCaseInsensitivelyAndTrimmed()
    {
        var appointment = CreateEntity(description: "Bring snacks\n LeadTime : 20 \nPriority: yes");

        Assert.Equal("20", appointment.GetOverrideValue("leadtime"));
        Assert.Equal("yes", appointment.GetOverrideValue("PRIORITY"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no overrides here")]
    [InlineData("LeadTime: 1: 2")]
    public void GetOverrideValue_NotPresent_ReturnsNull(string? description)
    {
        Assert.Null(CreateEntity(description: description).GetOverrideValue("LeadTime"));
    }

    [Theory]
    [InlineData("Priority: true", true)]
    [InlineData("Priority: YES", true)]
    [InlineData("Priority: no", false)]
    [InlineData("Priority: maybe", false)]
    public void GetBoolOverrideValue_ParsesTrueAndYes(string description, bool expected)
    {
        Assert.Equal(expected, CreateEntity(description: description).GetBoolOverrideValue("Priority"));
    }

    [Fact]
    public void GetBoolOverrideValue_NotPresent_ReturnsNull()
    {
        Assert.Null(CreateEntity().GetBoolOverrideValue("Priority"));
        Assert.False(CreateEntity().TryGetBoolOverrideValue("Priority", out _));
    }

    [Fact]
    public void GetIntOverrideValue_ParsesNumbersAndIgnoresInvalid()
    {
        Assert.Equal(20, CreateEntity(description: "LeadTime: 20").GetIntOverrideValue("LeadTime"));
        Assert.Null(CreateEntity(description: "LeadTime: soon").GetIntOverrideValue("LeadTime"));
        Assert.False(CreateEntity(description: "LeadTime: soon").TryGetIntOverrideValue("LeadTime", out _));
        Assert.True(CreateEntity(description: "LeadTime: 7").TryGetIntOverrideValue("LeadTime", out var value));
        Assert.Equal(7, value);
    }

    [Fact]
    public void SetAppointmentPerson_ScoutsCalendar_IsMayson()
    {
        var appointment = CreateEntity(calendar: "calendar.troop_479", summary: "Campout");

        appointment.SetAppointmentPerson();

        Assert.Equal("Mayson", appointment.Person);
    }

    [Fact]
    public void SetAppointmentPerson_PersonOverride_Wins()
    {
        var appointment = CreateEntity(summary: "Chris' meeting", description: "Person: Melissa");

        appointment.SetAppointmentPerson();

        Assert.Equal("Melissa", appointment.Person);
        Assert.Equal("Chris' meeting", appointment.Summary);
    }

    [Theory]
    [InlineData("Chris' dentist", "Chris", "his dentist")]
    [InlineData("Melissa's dentist", "Melissa", "her dentist")]
    [InlineData("Mayson's dentist", "Mayson", "his dentist")]
    public void SetAppointmentPerson_PossessiveSummary_SetsPersonAndRewritesSummary(string summary, string person, string expectedSummary)
    {
        var appointment = CreateEntity(summary: summary);

        appointment.SetAppointmentPerson();

        Assert.Equal(person, appointment.Person);
        Assert.Equal(expectedSummary, appointment.Summary);
    }

    [Fact]
    public void SetAppointmentPerson_NoPersonInSummary_LeavesPersonUnset()
    {
        var appointment = CreateEntity(summary: "Dentist");

        appointment.SetAppointmentPerson();

        Assert.Null(appointment.Person);
    }

    [Fact]
    public void HasChanged_DescriptionOrEndChanged_IsTrue()
    {
        var existing = CreateEntity(id: CreateAppointment().Id, description: "old");

        Assert.False(existing.HasChanged(CreateAppointment(description: "old")));
        Assert.True(existing.HasChanged(CreateAppointment(description: "new")));
        Assert.True(existing.HasChanged(CreateAppointment(description: "old", end: Start.AddHours(2))));
    }

    [Fact]
    public void HasChanged_And_Update_DifferentAppointment_Throw()
    {
        var existing = CreateEntity(id: "other");
        var updated = CreateAppointment();

        Assert.Throws<InvalidOperationException>(() => existing.HasChanged(updated));
        Assert.Throws<InvalidOperationException>(() => existing.Update(updated));
    }

    [Fact]
    public void Update_CopiesDescriptionEndAndAllDay()
    {
        var updated = CreateAppointment(description: "new", end: Start.AddHours(2));
        var existing = CreateEntity(id: updated.Id, description: "old");

        var result = existing.Update(updated);

        Assert.Same(existing, result);
        Assert.Equal("new", existing.Description);
        Assert.Equal(Start.AddHours(2), existing.EndDateTime);
    }

    [Fact]
    public void ToAppointmentEntity_CopiesFieldsAndCreatesStartAndEndReminders()
    {
        var appointment = CreateAppointment(description: "Hello");

        var entity = appointment.ToAppointmentEntity();

        Assert.Equal(appointment.Id, entity.Id);
        Assert.Equal("calendar.family", entity.Calendar);
        Assert.Equal("Dentist", entity.Summary);
        Assert.Equal(appointment.Start, entity.StartDateTime);
        Assert.Equal($"{appointment.Id}-Start", entity.GetStartReminder().Id);
        Assert.Equal($"{appointment.Id}-End", entity.GetEndReminder().Id);
    }

    [Fact]
    public void ToAppointmentEntity_HtmlDescription_IsConvertedToPlainText()
    {
        var appointment = CreateAppointment(description: "<p>Line one<br>Line two &amp; more</p>");

        var entity = appointment.ToAppointmentEntity();

        Assert.Equal($"Line one{Environment.NewLine}Line two & more", entity.Description);
    }

    [Fact]
    public void HasLocationCoordinates_RequiresNonEmptyCoordinates()
    {
        var appointment = CreateEntity();
        Assert.False(appointment.HasLocationCoordinates());

        appointment.Latitude = 0;
        appointment.Longitude = 0;
        Assert.False(appointment.HasLocationCoordinates());

        appointment.Latitude = 44.5;
        appointment.Longitude = -93.5;
        Assert.True(appointment.HasLocationCoordinates());
    }

    [Fact]
    public void CanLookUpLocation_NeverLookedUp_IsTrue()
    {
        Assert.True(CreateEntity().CanLookUpLocation());
    }

    [Fact]
    public void CanLookUpLocation_LookedUpLessThanAnHourAgo_IsFalse()
    {
        var appointment = CreateEntity();
        appointment.LocationLookupAttempts = 1;
        appointment.LastLocationLookup = DateTime.UtcNow.AddMinutes(-30);

        Assert.False(appointment.CanLookUpLocation());
    }

    [Fact]
    public void CanLookUpLocation_LookedUpAnHourAgo_IsTrue()
    {
        var appointment = CreateEntity();
        appointment.LocationLookupAttempts = 1;
        appointment.LastLocationLookup = DateTime.UtcNow.AddMinutes(-61);

        Assert.True(appointment.CanLookUpLocation());
    }

    [Fact]
    public void CanLookUpLocation_FiveAttemptsMade_IsFalseEvenAfterAnHour()
    {
        var appointment = CreateEntity();
        appointment.LocationLookupAttempts = 5;
        appointment.LastLocationLookup = DateTime.UtcNow.AddHours(-5);

        Assert.False(appointment.CanLookUpLocation());
    }

    private static AppointmentEntity CreateEntity(
        string id = "id",
        string calendar = "calendar.family",
        string summary = "Dentist",
        string? description = null)
        => new(id, calendar, summary, description, null, Start, Start.AddHours(1), false);

    private static Appointment CreateAppointment(string? description = null, DateTime? end = null)
    {
        var appointment = new Appointment("Dentist", description, null, Start, end ?? Start.AddHours(1));
        appointment.SetCalendar("calendar.family");
        return appointment;
    }
}
