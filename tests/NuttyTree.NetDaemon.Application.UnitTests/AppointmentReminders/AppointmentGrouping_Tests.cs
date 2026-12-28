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

    [Theory]
    [InlineData("Chris,Melissa,Mayson", false)]
    [InlineData(null, true)]
    public void ABusySunday_ChrisAndMaysonLeaveForTheFirstAppointmentMelissaLeavesForChurchAndNothingElseIsAnnounced(string? churchPeople, bool churchIsGeneric)
    {
        // 7:45-10 Mayson in the coffee bar, 8-8:45 Mayson and Chris at donuts and dialog, 9-10 Chris in the nursery,
        // 10:20-11:20 church for all three and 11:30-12 a meeting for Chris
        var coffeeBar = Create("coffee", "Coffee Bar", Sunday(7, 45), Sunday(10, 0), "Mayson");
        var donuts = Create("donuts", "Donuts and Dialog", Sunday(8, 0), Sunday(8, 45), "Mayson,Chris");
        var nursery = Create("nursery", "Nursery", Sunday(9, 0), Sunday(10, 0), "Chris");
        var church = Create("church", "Church", Sunday(10, 20), Sunday(11, 20), churchPeople);
        var meeting = Create("meeting", "Meeting", Sunday(11, 30), Sunday(12, 0), "Chris");

        var groups = AppointmentGrouping.GetReminderGroups([meeting, church, nursery, donuts, coffeeBar], Home);

        Assert.Equal(["coffee", "church"], groups.Keys.OrderBy(k => groups[k].Anchor.StartDateTime));

        var first = groups["coffee"];
        Assert.Equal(["Chris", "Mayson"], first.People);
        Assert.Equal(["Coffee Bar", "Donuts and Dialog"], first.Appointments.Select(a => a.Summary));
        Assert.False(first.IsGeneric);

        // Only Melissa is not already at the church
        var second = groups["church"];
        Assert.Equal(["Melissa"], second.People);
        Assert.Equal(["Church"], second.Appointments.Select(a => a.Summary));
        Assert.Equal(churchIsGeneric, second.IsGeneric);
    }

    [Fact]
    public void ABusySundayWithoutTheMeeting_IsTheSameAnnouncements()
    {
        var coffeeBar = Create("coffee", "Coffee Bar", Sunday(7, 45), Sunday(10, 0), "Mayson");
        var donuts = Create("donuts", "Donuts and Dialog", Sunday(8, 0), Sunday(8, 45), "Mayson,Chris");
        var nursery = Create("nursery", "Nursery", Sunday(9, 0), Sunday(10, 0), "Chris");
        var church = Create("church", "Church", Sunday(10, 20), Sunday(11, 20), "Chris,Melissa,Mayson");

        var groups = AppointmentGrouping.GetReminderGroups([coffeeBar, donuts, nursery, church], Home);

        Assert.Equal(["coffee", "church"], groups.Keys.OrderBy(k => groups[k].Anchor.StartDateTime));
    }

    [Theory]
    [InlineData(null, "Chris", false)]
    [InlineData("Chris,Melissa,Mayson", "Chris", false)]
    [InlineData("Mayson", "Chris", true)]
    public void AMeetingStartingSoonAfterChurchEnds_IsOnlyAnnouncedForPeopleThatWereNotAtChurch(string? churchPeople, string meetingPeople, bool meetingIsAnnounced)
    {
        // Church is 10-11 and the meeting is at 11:15 in the same building
        var church = Create("church", "Church", Sunday(10, 0), Sunday(11, 0), churchPeople);
        var meeting = Create("meeting", "Meeting", Sunday(11, 15), Sunday(12, 0), meetingPeople);

        var groups = AppointmentGrouping.GetReminderGroups([church, meeting], Home);

        Assert.Equal(meetingIsAnnounced, groups.ContainsKey("meeting"));
        Assert.True(groups.ContainsKey("church"));
        if (meetingIsAnnounced)
        {
            Assert.Equal([meetingPeople], groups["meeting"].People);
        }
    }

    [Theory]
    [InlineData("Chris,Melissa,Mayson")]
    [InlineData(null)]
    public void LaterAppointmentsEveryoneIsAlreadyAt_AreNotInTheAnnouncementOfTheEarlierOnes(string? churchPeople)
    {
        // Mayson has the coffee bar at 7:45, Chris and Mayson have donuts and dialog from 8 to 9 and all three have church at 9. Chris
        // and Mayson are told about the coffee bar and donuts and dialog and not church, which they are already at, Melissa is told about church.
        var coffeeBar = Create("coffee", "Coffee Bar", Sunday(7, 45), Sunday(10, 0), "Mayson");
        var donuts = Create("donuts", "Donuts and Dialog", Sunday(8, 0), Sunday(9, 0), "Mayson,Chris");
        var church = Create("church", "Church", Sunday(9, 0), Sunday(10, 0), churchPeople);

        var groups = AppointmentGrouping.GetReminderGroups([church, donuts, coffeeBar], Home);

        Assert.Equal(["Coffee Bar", "Donuts and Dialog"], groups["coffee"].Appointments.Select(a => a.Summary));
        Assert.Equal(["Chris", "Mayson"], groups["coffee"].People);
        Assert.Equal(["Church"], groups["church"].Appointments.Select(a => a.Summary));
        Assert.Equal(["Melissa"], groups["church"].People);
    }

    [Fact]
    public void AnAppointmentThatIsOnlyTheFirstOneForOnePerson_IsTheOnlyOneOfThatPersonInTheAnnouncement()
    {
        // Mayson has the coffee bar at 8:45 until 11 and donuts and dialog at 9. Church is also at 9:15 for all three, Melissa leaves
        // with them for it, and it is the first appointment of Melissa but not of Chris and Mayson.
        var coffeeBar = Create("coffee", "Coffee Bar", Sunday(8, 45), Sunday(11, 0), "Mayson");
        var donuts = Create("donuts", "Donuts and Dialog", Sunday(9, 0), Sunday(9, 45), "Mayson,Chris");
        var church = Create("church", "Church", Sunday(9, 15), Sunday(10, 15), "Melissa,Chris,Mayson");

        var group = Assert.Single(AppointmentGrouping.GetReminderGroups([coffeeBar, donuts, church], Home).Values);

        Assert.Equal(["Coffee Bar", "Donuts and Dialog", "Church"], group.Appointments.Select(a => a.Summary));
        Assert.Equal(["Melissa", "Chris", "Mayson"], group.People);
    }

    [Theory]
    [InlineData(9, 0, 9, 30, 9, 30, 10, 30)]
    [InlineData(9, 0, 9, 10, 9, 30, 10, 0)]
    [InlineData(9, 0, 9, 15, 9, 45, 10, 45)]
    [InlineData(9, 0, 10, 0, 9, 30, 10, 30)]
    public void TheSamePeopleWithTwoAppointmentsAnnouncedTogether_OnlyTheFirstOneIsListed(int firstStartHour, int firstStartMinute, int firstEndHour, int firstEndMinute, int secondStartHour, int secondStartMinute, int secondEndHour, int secondEndMinute)
    {
        // The second appointment starts within 30 minutes of the first or of the end of the first, so the people are still there
        var first = Create("first", "Lesson", Sunday(firstStartHour, firstStartMinute), Sunday(firstEndHour, firstEndMinute), "Chris,Mayson");
        var second = Create("second", "Meeting", Sunday(secondStartHour, secondStartMinute), Sunday(secondEndHour, secondEndMinute), "Chris,Mayson");

        var group = Assert.Single(AppointmentGrouping.GetReminderGroups([second, first], Home).Values);

        Assert.Same(first, group.Anchor);
        Assert.Equal(["Lesson"], group.Appointments.Select(a => a.Summary));
        Assert.Equal(["Chris", "Mayson"], group.People);
    }

    [Fact]
    public void TheSamePeopleWithoutPeopleListed_TwoAppointments30MinutesApartAreOneAnnouncementForTheFirst()
    {
        var first = Create("first", "Church", Sunday(9, 0), Sunday(10, 0), null);
        var second = Create("second", "Meeting", Sunday(9, 30), Sunday(10, 30), null);

        var group = Assert.Single(AppointmentGrouping.GetReminderGroups([first, second], Home).Values);

        Assert.Equal(["Church"], group.Appointments.Select(a => a.Summary));
        Assert.True(group.IsGeneric);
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
    public void AppointmentAtHome_PeopleAreInTheSameOrderEveryTime()
    {
        var game = Create("game", "Game night", Nine, Nine.AddHours(2), "Mayson,Chris", Home, "Home");

        var group = Assert.Single(AppointmentGrouping.GetReminderGroups([game], Home).Values);

        Assert.Equal(["Chris", "Mayson"], group.People);
    }

    [Fact]
    public void AppointmentWithoutPeople_IsForEveryoneButTheAnnouncementIsGeneric()
    {
        var generic = Create("generic", "Church", Nine, Nine.AddHours(1), null);

        var group = Assert.Single(AppointmentGrouping.GetReminderGroups([generic], Home).Values);

        Assert.True(group.IsGeneric);
        Assert.Equal(["Melissa", "Chris", "Mayson"], group.People);
    }

    [Fact]
    public void AppointmentWithoutPeopleAfterOneForMayson_MakesTheAnnouncementGenericAndAddsTheOthers()
    {
        var mayson = Create("mayson", "Coffee Bar", Nine, Nine.AddHours(1), "Mayson");
        var generic = Create("generic", "Church", Nine.AddMinutes(15), Nine.AddHours(1), null);

        var group = Assert.Single(AppointmentGrouping.GetReminderGroups([mayson, generic], Home).Values);

        Assert.Same(mayson, group.Anchor);
        Assert.True(group.IsGeneric);
        Assert.Equal(["Melissa", "Chris", "Mayson"], group.People);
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

        Assert.Equal(["Melissa", "Chris", "Mayson", "Grandma"], group.People);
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

    [Fact]
    public void ChrisNurseryArrivalAndProgram_OnlyTheArrivalIsAnnounced()
    {
        // Arrive in the classroom 10:05-10:35 and the program 10:20-11:20, the program starts while Chris is already at church
        var arrive = Create("arrive", "Little Yellow Nursery", Sunday(10, 5), Sunday(10, 35), "Chris");
        var program = Create("program", "Little Yellow Nursery", Sunday(10, 20), Sunday(11, 20), "Chris");

        var groups = AppointmentGrouping.GetReminderGroups([program, arrive], Home);

        var group = Assert.Single(groups.Values);
        Assert.Same(arrive, group.Anchor);
        Assert.Equal(["Little Yellow Nursery"], group.Appointments.Select(a => a.Summary));
    }

    [Fact]
    public void MaysonCoffeeBarRehearsalAndService_OnlyTheRehearsalIsAnnounced()
    {
        var rehearsal = Create("rehearsal", "Coffee Bar", Sunday(7, 30), Sunday(9, 45), "Mayson");
        var service = Create("service", "Coffee Bar", Sunday(9, 0), Sunday(10, 0), "Mayson");

        var groups = AppointmentGrouping.GetReminderGroups([service, rehearsal], Home);

        var group = Assert.Single(groups.Values);
        Assert.Same(rehearsal, group.Anchor);
        Assert.Equal(["Coffee Bar"], group.Appointments.Select(a => a.Summary));
    }

    // A time on the Sunday, the local time is 6 hours behind UTC
    private static DateTime Sunday(int hour, int minute) => new(2030, 1, 6, hour + 6, minute, 0, DateTimeKind.Utc);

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
