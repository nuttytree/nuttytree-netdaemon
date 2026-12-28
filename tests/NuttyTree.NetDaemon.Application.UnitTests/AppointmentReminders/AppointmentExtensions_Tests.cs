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
    public void SetAppointmentPeople_ScoutsCalendar_IsMayson()
    {
        var appointment = CreateEntity(calendar: "calendar.troop_479", summary: "Campout");

        appointment.SetAppointmentPeople();

        Assert.Equal("Mayson", appointment.People);
    }

    [Fact]
    public void SetAppointmentPeople_PersonOverride_Wins()
    {
        var appointment = CreateEntity(summary: "Chris' meeting", description: "Person: Melissa");

        appointment.SetAppointmentPeople();

        Assert.Equal("Melissa", appointment.People);
        Assert.Equal("Chris' meeting", appointment.Summary);
    }

    [Theory]
    [InlineData("Chris' dentist", "Chris", "his dentist")]
    [InlineData("Melissa's dentist", "Melissa", "her dentist")]
    [InlineData("Mayson's dentist", "Mayson", "his dentist")]
    public void SetAppointmentPeople_PossessiveSummary_SetsPersonAndRewritesSummary(string summary, string person, string expectedSummary)
    {
        var appointment = CreateEntity(summary: summary);

        appointment.SetAppointmentPeople();

        Assert.Equal(person, appointment.People);
        Assert.Equal(expectedSummary, appointment.Summary);
    }

    [Theory]
    [InlineData("Person: Chris, Melissa", "Melissa,Chris")]
    [InlineData("People: Chris and Melissa", "Melissa,Chris")]
    [InlineData("Person: chris & MELISSA; mayson", "Melissa,Chris,Mayson")]
    [InlineData("Person: Chris, chris", "Chris")]
    [InlineData("People: Chris\nPerson: Melissa", "Chris")]
    [InlineData("Person: Grandma", "Grandma")]
    public void SetAppointmentPeople_PeopleOverride_ListsThePeople(string description, string expectedPeople)
    {
        var appointment = CreateEntity(summary: "Dinner", description: description);

        appointment.SetAppointmentPeople();

        Assert.Equal(expectedPeople, appointment.People);
        Assert.Equal("Dinner", appointment.Summary);
    }

    [Theory]
    [InlineData("Chris' and Melissa's dinner", "Melissa,Chris", "their dinner")]
    [InlineData("Chris & Melissa's dinner", "Melissa,Chris", "their dinner")]
    [InlineData("chris, Melissa and Mayson's trip", "Melissa,Chris,Mayson", "their trip")]
    [InlineData("Chris’ and Mayson’s game", "Chris,Mayson", "their game")]
    [InlineData("Melissa and Melissa's dinner", "Melissa", "her dinner")]
    [InlineData("Chris's haircut", "Chris", "his haircut")]
    public void SetAppointmentPeople_SeveralPeopleInSummary_SetsThePeopleAndRewritesSummary(string summary, string expectedPeople, string expectedSummary)
    {
        var appointment = CreateEntity(summary: summary);

        appointment.SetAppointmentPeople();

        Assert.Equal(expectedPeople, appointment.People);
        Assert.Equal(expectedSummary, appointment.Summary);
    }

    [Theory]
    [InlineData("Chrissy's party")]
    [InlineData("Chris and Melissa dinner")]
    [InlineData("Dinner with Chris' family")]
    [InlineData("Christmas Eve")]
    public void SetAppointmentPeople_NamesThatAreNotAPossessivePrefix_AreIgnored(string summary)
    {
        var appointment = CreateEntity(summary: summary);

        appointment.SetAppointmentPeople();

        Assert.Null(appointment.People);
        Assert.Equal(summary, appointment.Summary);
    }

    [Fact]
    public void SetAppointmentPeople_ScoutsCalendarWithAPeopleOverride_IsStillMayson()
    {
        var appointment = CreateEntity(calendar: "calendar.troop_479", summary: "Campout", description: "Person: Chris");

        appointment.SetAppointmentPeople();

        Assert.Equal("Mayson", appointment.People);
    }

    [Fact]
    public void GetPeople_ReturnsEachPerson()
    {
        var appointment = CreateEntity();
        Assert.Empty(appointment.GetPeople());

        appointment.People = "Chris,Melissa";

        Assert.Equal(["Chris", "Melissa"], appointment.GetPeople());
    }

    [Fact]
    public void SetAppointmentPeople_NoPersonInSummary_LeavesPersonUnset()
    {
        var appointment = CreateEntity(summary: "Dentist");

        appointment.SetAppointmentPeople();

        Assert.Null(appointment.People);
    }

    [Fact]
    public void HasChanged_DescriptionChanged_IsTrue()
    {
        var existing = CreateEntity(id: CreateAppointment().Id, description: "old");

        Assert.False(existing.HasChanged(CreateAppointment(description: "old")));
        Assert.True(existing.HasChanged(CreateAppointment(description: "new")));
        Assert.False(existing.HasChanged(CreateAppointment(description: "old", end: Start.AddHours(2))));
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
    public void Update_CopiesDescription()
    {
        var updated = CreateAppointment(description: "new", end: Start.AddHours(2));
        var existing = CreateEntity(id: updated.Id, description: "old");

        var result = existing.Update(updated);

        Assert.Same(existing, result);
        Assert.Equal("new", existing.Description);
        Assert.Equal(Start.AddHours(2), existing.EndDateTime);
    }

    [Fact]
    public void ToAppointmentEntity_CopiesFields()
    {
        var appointment = CreateAppointment(description: "Hello");

        var entity = appointment.ToAppointmentEntity();

        Assert.Equal(appointment.Id, entity.Id);
        Assert.Equal("calendar.family", entity.Calendar);
        Assert.Equal("Dentist", entity.Summary);
        Assert.Equal(appointment.Start, entity.StartDateTime);
        Assert.Null(entity.NextAnnouncement);
        Assert.Equal(appointment.End, entity.EndDateTime);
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

    [Theory]
    [InlineData("Little Yellow: Nursery (10:20am Service)  - Lead Teacher ", "Little Yellow Nursery")]
    [InlineData("Coffee Bar - Volunteer - All Drinks ", "Coffee Bar")]
    [InlineData("Big Blue: Pre-K - Teacher\nSecond line", "Big Blue Pre-K")]
    [InlineData("Welcome Team", "Welcome Team")]
    public void SetChurchAssignmentSummary_ChurchCalendar_UsesTheAssignmentFromTheDescription(string description, string expected)
    {
        foreach (var calendar in new[] { "calendar.chris_church", "calendar.mayson_church" })
        {
            var appointment = CreateEntity(calendar: calendar, summary: "Kids Sunday Morning Programing", description: description);

            appointment.SetChurchAssignmentSummary();

            Assert.Equal(expected, appointment.Summary);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("(10:20am Service)")]
    public void SetChurchAssignmentSummary_NoAssignmentInTheDescription_KeepsTheSummary(string? description)
    {
        var appointment = CreateEntity(calendar: "calendar.chris_church", summary: "Kids Sunday Morning Programing", description: description);

        appointment.SetChurchAssignmentSummary();

        Assert.Equal("Kids Sunday Morning Programing", appointment.Summary);
    }

    [Fact]
    public void SetChurchAssignmentSummary_OtherCalendar_KeepsTheSummary()
    {
        var appointment = CreateEntity(summary: "Dentist", description: "Coffee Bar - Volunteer");

        appointment.SetChurchAssignmentSummary();

        Assert.Equal("Dentist", appointment.Summary);
    }

    private static AppointmentEntity CreateEntity(
        string id = "id",
        string calendar = "calendar.family",
        string summary = "Dentist",
        string? description = null)
        => new(id, calendar, summary, description, null, Start);

    private static Appointment CreateAppointment(string? description = null, DateTime? end = null)
    {
        var appointment = new Appointment("Dentist", description, null, Start, end ?? Start.AddHours(1));
        appointment.SetCalendar("calendar.family");
        return appointment;
    }
}
