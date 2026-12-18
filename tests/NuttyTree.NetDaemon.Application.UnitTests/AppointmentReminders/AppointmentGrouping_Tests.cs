#nullable enable

using System;
using System.Linq;
using NuttyTree.NetDaemon.Application.AppointmentReminders;
using NuttyTree.NetDaemon.Infrastructure.Database.Entities;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;
using Xunit;
using static NuttyTree.NetDaemon.Application.AppointmentReminders.AppointmentConstants;

namespace NuttyTree.NetDaemon.Application.UnitTests.AppointmentReminders;

public class AppointmentGrouping_Tests
{
    private static readonly DateTime Nine = new(2030, 1, 6, 15, 0, 0, DateTimeKind.Utc);

    private static readonly LocationCoordinates Home = new() { Latitude = 44.0, Longitude = -93.0 };

    private static readonly LocationCoordinates Church = RidgewoodChurchLocation;

    private static readonly LocationCoordinates Elsewhere = new() { Latitude = 45.5, Longitude = -94.5 };

    [Fact]
    public void CoffeeBarAndDonutsAndDialog_AreOneAnnouncementForEveryoneGoing()
    {
        // Mayson has Coffee Bar at 8:45 until 11:15 and both of us have Donuts and Dialog at 9:00
        var coffeeBar = Create("coffee", "Coffee Bar", Nine.AddMinutes(-15), Nine.AddHours(2).AddMinutes(15), "Mayson");
        var donuts = Create("donuts", "Donuts and Dialog", Nine, Nine.AddMinutes(45), "Mayson,Chris");

        var groups = AppointmentGrouping.GetReminderGroups([donuts, coffeeBar], Home);

        var group = Assert.Single(groups.Values);
        Assert.Same(coffeeBar, group.Anchor);
        Assert.Equal(["Coffee Bar", "Donuts and Dialog"], group.Appointments.Select(a => a.Summary));
        Assert.Equal(["Chris", "Mayson"], group.People);
        Assert.False(group.IsGeneric);
        Assert.True(groups.ContainsKey("coffee"));
        Assert.False(groups.ContainsKey("donuts"));
    }

    [Fact]
    public void BackToBackAppointmentsForTheSamePeople_OnlyTheFirstIsAnnounced()
    {
        var first = Create("first", "Meeting", Nine, Nine.AddHours(1), "Chris,Mayson");
        var second = Create("second", "Class", Nine.AddHours(1), Nine.AddHours(2), "Chris,Mayson");

        var groups = AppointmentGrouping.GetReminderGroups([first, second], Home);

        var group = Assert.Single(groups.Values);
        Assert.Same(first, group.Anchor);
        Assert.Equal(["Meeting"], group.Appointments.Select(a => a.Summary));
    }

    [Fact]
    public void SecondAppointmentWithAnExtraPerson_ThatPersonIsAnnouncedForTheSecondOnly()
    {
        // Mayson is at 9-10, Chris and Mayson are at 10-11: Mayson is told about 9 and Chris is told about 10
        var first = Create("first", "Lesson", Nine, Nine.AddHours(1), "Mayson");
        var second = Create("second", "Meeting", Nine.AddHours(1), Nine.AddHours(2), "Chris,Mayson");

        var groups = AppointmentGrouping.GetReminderGroups([first, second], Home);

        Assert.Equal(2, groups.Count);
        Assert.Equal(["Mayson"], groups["first"].People);
        Assert.Equal(["Chris"], groups["second"].People);
        Assert.Equal(["Meeting"], groups["second"].Appointments.Select(a => a.Summary));
    }

    [Fact]
    public void AnotherAppointmentForChrisAt930_ChrisRidesWithMaysonAndNeitherAppointmentAfterwardsIsAnnounced()
    {
        var first = Create("first", "Lesson", Nine, Nine.AddHours(1), "Mayson");
        var half = Create("half", "Chat", Nine.AddMinutes(30), Nine.AddHours(1).AddMinutes(30), "Chris");
        var second = Create("second", "Meeting", Nine.AddHours(1), Nine.AddHours(2), "Chris,Mayson");

        var groups = AppointmentGrouping.GetReminderGroups([second, half, first], Home);

        var group = Assert.Single(groups.Values);
        Assert.Same(first, group.Anchor);
        Assert.Equal(["Lesson", "Chat"], group.Appointments.Select(a => a.Summary));
        Assert.Equal(["Chris", "Mayson"], group.People);
    }

    [Theory]
    [InlineData(30, 1)]
    [InlineData(31, 2)]
    public void DifferentPeopleAtTheSamePlace_RideTogetherWhenTheyStartWithin30Minutes(int minutesBetweenStarts, int expectedAnnouncements)
    {
        var first = Create("first", "Lesson", Nine, Nine.AddMinutes(20), "Mayson");
        var second = Create("second", "Meeting", Nine.AddMinutes(minutesBetweenStarts), Nine.AddMinutes(minutesBetweenStarts + 20), "Chris");

        var groups = AppointmentGrouping.GetReminderGroups([first, second], Home);

        Assert.Equal(expectedAnnouncements, groups.Count);
        Assert.Equal(expectedAnnouncements == 1 ? ["Chris", "Mayson"] : ["Mayson"], groups["first"].People);
    }

    [Theory]
    [InlineData(30, 1)]
    [InlineData(31, 2)]
    public void SamePeopleAtTheSamePlace_AreStillThereWhenTheLastAppointmentEndedWithin30MinutesOfTheNext(int minutesBetween, int expectedAnnouncements)
    {
        var first = Create("first", "Lesson", Nine, Nine.AddHours(1), "Chris");
        var second = Create("second", "Meeting", Nine.AddHours(1).AddMinutes(minutesBetween), Nine.AddHours(2).AddMinutes(minutesBetween), "Chris");

        var groups = AppointmentGrouping.GetReminderGroups([first, second], Home);

        Assert.Equal(expectedAnnouncements, groups.Count);
    }

    [Fact]
    public void AppointmentsAtDifferentPlaces_AreAnnouncedSeparately()
    {
        var first = Create("first", "Lesson", Nine, Nine.AddHours(1), "Chris", Church);
        var second = Create("second", "Meeting", Nine.AddMinutes(10), Nine.AddHours(1), "Chris", Elsewhere);

        var groups = AppointmentGrouping.GetReminderGroups([first, second], Home);

        Assert.Equal(2, groups.Count);
    }

    [Theory]
    [InlineData(0.002, 1)]
    [InlineData(0.01, 2)]
    public void Places_AreTheSameWhenWithinAQuarterMile(double degreesApart, int expectedAnnouncements)
    {
        // A degree of latitude is about 69 miles so 0.002 is about 0.14 miles and 0.01 is about 0.7 miles
        var nearby = new LocationCoordinates { Latitude = Church.Latitude + degreesApart, Longitude = Church.Longitude };
        var first = Create("first", "Lesson", Nine, Nine.AddMinutes(30), "Chris", Church);
        var second = Create("second", "Meeting", Nine.AddMinutes(10), Nine.AddMinutes(40), "Mayson", nearby);

        var groups = AppointmentGrouping.GetReminderGroups([first, second], Home);

        Assert.Equal(expectedAnnouncements, groups.Count);
    }

    [Theory]
    [InlineData("Church\n4420 County Rd 101", "  church 4420   county rd 101 ", 1)]
    [InlineData("4420 County Rd 101", "5 Main St", 2)]
    public void AppointmentsWithoutCoordinates_AreAtTheSamePlaceWhenTheAddressIsTheSame(string firstLocation, string secondLocation, int expectedAnnouncements)
    {
        var first = Create("first", "Lesson", Nine, Nine.AddMinutes(30), "Chris", null, firstLocation);
        var second = Create("second", "Meeting", Nine.AddMinutes(10), Nine.AddMinutes(40), "Mayson", null, secondLocation);

        var groups = AppointmentGrouping.GetReminderGroups([first, second], Home);

        Assert.Equal(expectedAnnouncements, groups.Count);
    }

    [Fact]
    public void AppointmentsAtHome_AreNeverGrouped()
    {
        var first = Create("first", "Game night", Nine, Nine.AddHours(2), "Chris", Home, "Home");
        var second = Create("second", "Movie", Nine.AddMinutes(10), Nine.AddHours(1), "Chris", Home, "Home");

        var groups = AppointmentGrouping.GetReminderGroups([first, second], Home);

        Assert.Equal(2, groups.Count);
        Assert.Equal(["Chris"], groups["first"].People);
        Assert.Equal(["Movie"], groups["second"].Appointments.Select(a => a.Summary));
    }

    [Fact]
    public void AppointmentWithoutPeople_IsForEveryoneButTheAnnouncementIsGeneric()
    {
        var generic = Create("generic", "Church", Nine, Nine.AddHours(1), null);

        var group = Assert.Single(AppointmentGrouping.GetReminderGroups([generic], Home).Values);

        Assert.True(group.IsGeneric);
        Assert.Equal(["Chris", "Melissa", "Mayson"], group.People);
    }

    [Fact]
    public void AppointmentWithoutPeopleAfterOneForMayson_MakesTheAnnouncementGenericAndAddsTheOthers()
    {
        var mayson = Create("mayson", "Coffee Bar", Nine, Nine.AddHours(1), "Mayson");
        var generic = Create("generic", "Church", Nine.AddMinutes(15), Nine.AddHours(1), null);

        var group = Assert.Single(AppointmentGrouping.GetReminderGroups([mayson, generic], Home).Values);

        Assert.Same(mayson, group.Anchor);
        Assert.True(group.IsGeneric);
        Assert.Equal(["Chris", "Melissa", "Mayson"], group.People);
    }

    [Fact]
    public void AppointmentForOnePersonWhenEveryoneIsAlreadyThere_IsNotAnnounced()
    {
        var generic = Create("generic", "Church", Nine, Nine.AddHours(1), null);
        var mayson = Create("mayson", "Class", Nine.AddMinutes(20), Nine.AddHours(1), "Mayson");

        var groups = AppointmentGrouping.GetReminderGroups([generic, mayson], Home);

        Assert.Equal(["generic"], groups.Keys);
    }

    [Theory]
    [InlineData(90, 1)]
    [InlineData(91, 2)]
    public void AppointmentWithoutAnEnd_LastsAnHourAndPeopleAreStillThereFor30MinutesAfter(int minutesUntilNext, int expectedAnnouncements)
    {
        var first = Create("first", "Lesson", Nine, null, "Chris");
        var second = Create("second", "Meeting", Nine.AddMinutes(minutesUntilNext), Nine.AddMinutes(minutesUntilNext + 30), "Chris");

        var groups = AppointmentGrouping.GetReminderGroups([first, second], Home);

        Assert.Equal(expectedAnnouncements, groups.Count);
    }

    [Fact]
    public void Priority_IsPartOfTheAnnouncementWhenAnyAppointmentHasIt()
    {
        var first = Create("first", "Lesson", Nine, Nine.AddMinutes(20), "Mayson");
        var second = Create("second", "Meeting", Nine.AddMinutes(10), Nine.AddMinutes(30), "Chris");
        second.Priority = true;

        var group = Assert.Single(AppointmentGrouping.GetReminderGroups([first, second], Home).Values);

        Assert.True(group.Priority);
    }

    [Fact]
    public void People_AreListedInTheSameOrderEveryTime()
    {
        var first = Create("first", "Lesson", Nine, Nine.AddMinutes(20), "Grandma,Mayson");
        var second = Create("second", "Meeting", Nine.AddMinutes(10), Nine.AddMinutes(30), "Melissa,Chris");

        var group = Assert.Single(AppointmentGrouping.GetReminderGroups([first, second], Home).Values);

        Assert.Equal(["Chris", "Melissa", "Mayson", "Grandma"], group.People);
    }

    [Fact]
    public void AppointmentsThatStartTogether_AreOneAnnouncementAnchoredOnTheFirstId()
    {
        var b = Create("b", "Second", Nine, Nine.AddHours(1), "Mayson");
        var a = Create("a", "First", Nine, Nine.AddHours(1), "Chris");

        var group = Assert.Single(AppointmentGrouping.GetReminderGroups([b, a], Home).Values);

        Assert.Same(a, group.Anchor);
    }

    [Fact]
    public void NoAppointments_HaveNoAnnouncements()
    {
        Assert.Empty(AppointmentGrouping.GetReminderGroups([], Home));
    }

    private static AppointmentEntity Create(
        string id,
        string summary,
        DateTime start,
        DateTime? end,
        string? people,
        LocationCoordinates? location = null,
        string? address = "Somewhere")
    {
        var appointment = new AppointmentEntity(id, "calendar.family", summary, null, address, start)
        {
            EndDateTime = end,
            People = people,
        };
        if (location != null || address == "Somewhere")
        {
            var coordinates = location ?? Church;
            appointment.Latitude = coordinates.Latitude;
            appointment.Longitude = coordinates.Longitude;
        }

        return appointment;
    }
}
