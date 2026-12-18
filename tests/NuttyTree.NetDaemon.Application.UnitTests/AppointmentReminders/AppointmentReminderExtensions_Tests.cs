#nullable enable

using System;
using System.Collections.Generic;
using Moq;
using NetDaemon.HassModel;
using NetDaemon.HassModel.Entities;
using NuttyTree.NetDaemon.Application.AppointmentReminders;
using NuttyTree.NetDaemon.Application.AppointmentReminders.Extensions;
using NuttyTree.NetDaemon.Application.AppointmentReminders.Options;
using NuttyTree.NetDaemon.Infrastructure.Database.Entities;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;
using Xunit;

namespace NuttyTree.NetDaemon.Application.UnitTests.AppointmentReminders;

public class AppointmentReminderExtensions_Tests
{
    private static readonly DateTime Start = new(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private static readonly LocationCoordinates Home = new() { Latitude = 44.0, Longitude = -93.0 };

    private static readonly LocationCoordinates Away = new() { Latitude = 45.0, Longitude = -94.0 };

    private readonly AppointmentRemindersOptions options = new() { HomeLocation = Home };

    private readonly Mock<IHaContext> haContext = new();

    [Fact]
    public void CancelReminder_ClearsAnnouncementAndTravelTimeUpdate()
    {
        var reminder = CreateReminder();
        reminder.NextAnnouncementType = 30;
        reminder.NextAnnouncement = Start;
        reminder.NextTravelTimeUpdate = Start;

        reminder.CancelReminder();

        Assert.Equal(-1, reminder.NextAnnouncementType);
        Assert.Null(reminder.NextAnnouncement);
        Assert.Null(reminder.NextTravelTimeUpdate);
    }

    [Fact]
    public void GetArriveDateTime_StartReminder_IsStartMinusLeadMinutes()
    {
        var reminder = CreateReminder(leadMinutes: 5);

        Assert.Equal(Start.AddMinutes(-5), reminder.GetArriveDateTime());
    }

    [Fact]
    public void GetArriveDateTime_NoLeadMinutes_IsTheAppointmentTime()
    {
        Assert.Equal(Start, CreateReminder().GetArriveDateTime());
    }

    [Fact]
    public void GetLeaveDateTime_SubtractsTravelMinutes()
    {
        var reminder = CreateReminder(leadMinutes: 5);
        reminder.TravelMinutes = 20;

        Assert.Equal(Start.AddMinutes(-25), reminder.GetLeaveDateTime());
    }

    [Fact]
    public void GetLeaveDateTime_UnknownTravelTime_UsesDefaultTravelMinutes()
    {
        Assert.Equal(Start.AddMinutes(-15), CreateReminder().GetLeaveDateTime());
    }

    [Fact]
    public void GetAnnouncementTypes_NoneConfigured_IsOnlyTheEndMarker()
    {
        Assert.Equal([-1], CreateReminder().GetAnnouncementTypes());
    }

    [Fact]
    public void GetAnnouncementTypes_SortsDescendingDedupesIgnoresInvalidAndAppendsEndMarker()
    {
        var reminder = CreateReminder();
        reminder.AnnouncementTypes = "15, 60,abc,15,121,-5,0,,30";

        Assert.Equal([60, 30, 15, 0, -1], reminder.GetAnnouncementTypes());
    }

    [Fact]
    public void SetDefaultAnnouncementTypes_OnlySetsWhenNotAlreadyConfigured()
    {
        var reminder = CreateReminder();

        reminder.SetDefaultAnnouncementTypes(60, 30);
        reminder.SetDefaultAnnouncementTypes(5);

        Assert.Equal("60,30", reminder.AnnouncementTypes);
    }

    [Fact]
    public void SetNextAnnouncementType_FirstTime_PicksTheLargestType()
    {
        var reminder = CreateReminder();
        reminder.AnnouncementTypes = "60,30,0";

        reminder.SetNextAnnouncementType();

        Assert.Equal(60, reminder.NextAnnouncementType);
    }

    [Fact]
    public void SetNextAnnouncementType_PicksTheLargestTypeNotAfterTheCurrentOne()
    {
        var reminder = CreateReminder();
        reminder.AnnouncementTypes = "60,30,0";
        reminder.NextAnnouncementType = 45;

        reminder.SetNextAnnouncementType();

        Assert.Equal(30, reminder.NextAnnouncementType);
    }

    [Fact]
    public void UpdateNextAnnouncementTypeAndTime_MovesToTheNextType()
    {
        var reminder = CreateReminder(leadMinutes: 0);
        reminder.AnnouncementTypes = "60,30";
        reminder.NextAnnouncementType = 60;
        reminder.TravelMinutes = 10;

        reminder.UpdateNextAnnouncementTypeAndTime();

        Assert.Equal(30, reminder.NextAnnouncementType);
        Assert.Equal(Start.AddMinutes(-10 - 30), reminder.NextAnnouncement);
        Assert.NotNull(reminder.LastAnnouncement);
    }

    [Fact]
    public void UpdateNextAnnouncementTypeAndTime_LastType_EndsTheAnnouncements()
    {
        var reminder = CreateReminder();
        reminder.AnnouncementTypes = "30";
        reminder.NextAnnouncementType = 30;

        reminder.UpdateNextAnnouncementTypeAndTime();

        Assert.Equal(-1, reminder.NextAnnouncementType);
        Assert.Null(reminder.NextAnnouncement);
    }

    [Fact]
    public void SetTravelTime_NoTravelTime_RetriesSoonAndAnnouncesWithTheDefault()
    {
        var reminder = CreateReminder(leadMinutes: 0);
        reminder.NextAnnouncementType = 30;

        reminder.SetTravelTime(null, options);

        Assert.InRange(reminder.NextTravelTimeUpdate!.Value, DateTime.UtcNow.AddMinutes(4), DateTime.UtcNow.AddMinutes(6));
        Assert.Equal(Start.AddMinutes(-15 - 30), reminder.NextAnnouncement);
    }

    [Fact]
    public void SetLocationNotFound_AttemptsRemaining_RetriesAnHourAfterTheLastLookupAndAnnouncesWithTheDefault()
    {
        var reminder = CreateReminder(leadMinutes: 0);
        reminder.NextAnnouncementType = 30;
        var lastLookup = DateTime.UtcNow.AddMinutes(-10);
        reminder.LocationLookupAttempts = 2;
        reminder.LastLocationLookup = lastLookup;

        reminder.SetLocationNotFound();

        Assert.Equal(lastLookup.AddMinutes(60), reminder.NextTravelTimeUpdate);
        Assert.Equal(Start.AddMinutes(-15 - 30), reminder.NextAnnouncement);
    }

    [Fact]
    public void SetLocationNotFound_AttemptsExhausted_StopsRetryingButStillAnnounces()
    {
        var reminder = CreateReminder(leadMinutes: 0);
        reminder.NextAnnouncementType = 30;
        reminder.LocationLookupAttempts = 5;
        reminder.LastLocationLookup = DateTime.UtcNow;

        reminder.SetLocationNotFound();

        Assert.Null(reminder.NextTravelTimeUpdate);
        Assert.Equal(Start.AddMinutes(-15 - 30), reminder.NextAnnouncement);
    }

    [Fact]
    public void UpdateNextAnnouncementTypeAndTime_NotAnnounced_MovesOnWithoutBecomingTheLastAnnouncement()
    {
        var reminder = CreateReminder(leadMinutes: 0);
        reminder.AnnouncementTypes = "60,30";
        reminder.NextAnnouncementType = 60;

        reminder.UpdateNextAnnouncementTypeAndTime(announced: false);

        Assert.Equal(30, reminder.NextAnnouncementType);
        Assert.Null(reminder.LastAnnouncement);
        Assert.NotNull(reminder.NextAnnouncement);
    }

    [Fact]
    public void SetTravelTime_TooFarAway_CancelsTheReminder()
    {
        var reminder = CreateReminder();
        reminder.NextAnnouncementType = 30;

        reminder.SetTravelTime(new TravelTime(options.MaxReminderMiles + 1, 120), options);

        Assert.Equal(-1, reminder.NextAnnouncementType);
        Assert.Null(reminder.NextAnnouncement);
    }

    [Fact]
    public void SetTravelTime_AtHome_StoresTravelTimeAndNeverUpdatesAgain()
    {
        var reminder = CreateReminder(leadMinutes: 0, location: Home);
        reminder.NextAnnouncementType = 30;

        reminder.SetTravelTime(new TravelTime(0, 0), options);

        Assert.Equal(0, reminder.TravelMinutes);
        Assert.Null(reminder.NextTravelTimeUpdate);
        Assert.Equal(Start.AddMinutes(-30), reminder.NextAnnouncement);
    }

    [Fact]
    public void SetTravelTime_AppointmentFarInTheFuture_UpdatesAgainFourHoursBeforeArriving()
    {
        var reminder = CreateReminder(location: Away, start: DateTime.UtcNow.AddDays(2));
        reminder.NextAnnouncementType = 30;

        reminder.SetTravelTime(new TravelTime(10, 20), options);

        Assert.Equal(reminder.GetArriveDateTime().AddHours(-4), reminder.NextTravelTimeUpdate);
        Assert.Equal(10, reminder.TravelMiles);
        Assert.Equal(20, reminder.TravelMinutes);
    }

    [Fact]
    public void SetTravelTime_AppointmentSoon_UpdatesAgainInFiveMinutes()
    {
        var reminder = CreateReminder(location: Away, start: DateTime.UtcNow.AddHours(1));
        reminder.NextAnnouncementType = 30;

        reminder.SetTravelTime(new TravelTime(10, 20), options);

        Assert.InRange(reminder.NextTravelTimeUpdate!.Value, DateTime.UtcNow.AddMinutes(4), DateTime.UtcNow.AddMinutes(6));
    }

    [Fact]
    public void GetReminderMessage_AwayFromHomeWithTravelTime_SaysToLeave()
    {
        var reminder = CreateReminder(location: Away, summary: "dentist", people: "Chris");
        reminder.TravelMinutes = 10;
        reminder.NextAnnouncementType = 30;

        Assert.Equal("Chris needs to leave for dentist in approximately 30 minutes", reminder.GetReminderMessage(options));
    }

    [Fact]
    public void GetReminderMessage_SeveralPeopleAwayFromHome_SaysTheyNeedToLeave()
    {
        var reminder = CreateReminder(location: Away, summary: "dinner", people: "Chris,Melissa");
        reminder.TravelMinutes = 10;
        reminder.NextAnnouncementType = 30;

        Assert.Equal("Melissa and Chris need to leave for dinner in approximately 30 minutes", reminder.GetReminderMessage(options));
    }

    [Fact]
    public void GetReminderMessage_ThreePeople_ListsThemWithCommas()
    {
        var reminder = CreateReminder(location: Away, summary: "trip", people: "Chris,Melissa,Mayson");
        reminder.TravelMinutes = 10;
        reminder.NextAnnouncementType = 60;

        Assert.Equal("Melissa, Chris and Mayson need to leave for trip in approximately 1 hour", reminder.GetReminderMessage(options));
    }

    [Fact]
    public void GetReminderMessage_SeveralPeopleAtHome_SaysTheyHave()
    {
        var reminder = CreateReminder(location: Home, summary: "game night", people: "Chris,Mayson");
        reminder.NextAnnouncementType = 15;

        Assert.Contains("Chris and Mayson have game night in", reminder.GetReminderMessage(options));
        Assert.Contains("15 minutes", reminder.GetReminderMessage(options));
    }

    [Fact]
    public void GetReminderMessage_OnlySomePeopleGiven_NamesOnlyThem()
    {
        var reminder = CreateReminder(location: Away, summary: "dinner", people: "Chris,Melissa");
        reminder.TravelMinutes = 10;
        reminder.NextAnnouncementType = 30;

        Assert.Equal("Melissa needs to leave for dinner in approximately 30 minutes", reminder.GetReminderMessage(options, ["Melissa"]));
    }

    [Fact]
    public void GetReminderMessage_UnknownTravelTimeForSeveralPeople_NamesThemAll()
    {
        var reminder = CreateReminder(location: Away, summary: "dinner", people: "Chris,Melissa");
        reminder.NextAnnouncementType = 30;

        Assert.Equal(
            "I could not determine the travel time for dinner, but Melissa and Chris need to be there in approximately 45 minutes",
            reminder.GetReminderMessage(options));
    }

    [Fact]
    public void GetReminderMessage_SeveralAppointments_NamesThemAll()
    {
        var reminder = CreateReminder(location: Away, summary: "Coffee Bar", people: "Mayson,Chris");
        reminder.TravelMinutes = 10;
        reminder.NextAnnouncementType = 30;

        Assert.Equal(
            "Chris and Mayson need to leave for Coffee Bar and Donuts and Dialog in approximately 30 minutes",
            reminder.GetReminderMessage(options, ["Chris", "Mayson"], ["Coffee Bar", "Donuts and Dialog"]));
    }

    [Fact]
    public void GetReminderMessage_GenericAnnouncementForSeveralAppointments_AddressesYou()
    {
        var reminder = CreateReminder(location: Away, summary: "Coffee Bar");
        reminder.TravelMinutes = 10;
        reminder.NextAnnouncementType = 60;

        Assert.Equal(
            "you need to leave for Coffee Bar, Church and Class in approximately 1 hour",
            reminder.GetReminderMessage(options, [], ["Coffee Bar", "Church", "Class"]));
    }

    [Fact]
    public void GetReminderMessage_NoPerson_AddressesYou()
    {
        var reminder = CreateReminder(location: Away, summary: "dentist");
        reminder.TravelMinutes = 10;
        reminder.NextAnnouncementType = 60;

        Assert.Equal("you need to leave for dentist in approximately 1 hour", reminder.GetReminderMessage(options));
    }

    [Fact]
    public void GetReminderMessage_AtHome_SaysHas()
    {
        var reminder = CreateReminder(location: Home, summary: "game night", people: "Mayson");
        reminder.NextAnnouncementType = 15;

        Assert.Contains("Mayson has game night in", reminder.GetReminderMessage(options));
        Assert.Contains("15 minutes", reminder.GetReminderMessage(options));
    }

    [Fact]
    public void GetReminderMessage_NowAndHalfHourTypes()
    {
        var reminder = CreateReminder(location: Away, summary: "dentist");
        reminder.TravelMinutes = 10;

        reminder.NextAnnouncementType = 0;
        Assert.EndsWith("dentist right now", reminder.GetReminderMessage(options));

        reminder.NextAnnouncementType = 90;
        Assert.EndsWith("in approximately 1 and a half hours", reminder.GetReminderMessage(options));
    }

    [Theory]
    [InlineData(0, "15 minutes")]
    [InlineData(30, "45 minutes")]
    [InlineData(45, "1 hour")]
    [InlineData(60, "1 hour and 15 minutes")]
    [InlineData(105, "2 hours")]
    public void GetReminderMessage_UnknownTravelTime_ExplainsAndUsesTheDefaultTravelTime(int announcementType, string expectedTime)
    {
        var reminder = CreateReminder(location: Away, summary: "dentist", people: "Chris");
        reminder.NextAnnouncementType = announcementType;

        Assert.Equal(
            $"I could not determine the travel time for dentist, but Chris needs to be there in approximately {expectedTime}",
            reminder.GetReminderMessage(options));
    }

    [Theory]
    [InlineData("Chris", "home", "home", "home", 5)]
    [InlineData("Mayson", "home", "home", "home", 5)]
    [InlineData("Melissa", "home", "home", "home", 10)]
    [InlineData("Chris,Melissa", "home", "home", "home", 10)]
    [InlineData("Chris,Mayson", "home", "home", "home", 5)]
    [InlineData("Chris,Melissa,Mayson", "home", "home", "home", 10)]

    // Only the people that are home count, Melissa is not home so it is the longest of Chris and Mayson
    [InlineData("Chris,Melissa", "work", "home", "home", 10)]
    [InlineData("Chris,Melissa", "home", "work", "home", 5)]
    [InlineData("Chris,Melissa,Mayson", "home", "work", "home", 5)]
    [InlineData("Chris,Melissa,Mayson", "work", "home", "work", 10)]

    // Nobody going is home so it is the longest of everybody going
    [InlineData("Chris,Melissa", "work", "work", "home", 10)]
    [InlineData("Chris", "work", "home", "home", 5)]
    [InlineData("Melissa", "home", "work", "home", 10)]

    // Nobody listed is somebody that has no lead time of their own
    [InlineData("Grandma", "home", "home", "home", 5)]
    [InlineData("Grandma,Melissa", "home", "home", "home", 10)]
    public void GetLeadMinutes_IsTheLongestOfThePeopleGoingThatAreHome(string people, string chris, string melissa, string mayson, int expected)
    {
        SetPersonStates(chris, melissa, mayson);
        var reminder = CreateReminder(location: Away, people: people);

        Assert.Equal(expected, reminder.GetLeadMinutes(options, haContext.Object));
    }

    [Theory]
    [InlineData("home", "home", "home", 10)]
    [InlineData("home", "work", "home", 5)]
    [InlineData("work", "home", "work", 10)]
    [InlineData("work", "work", "work", 10)]
    public void GetLeadMinutes_AppointmentWithoutPeopleIsForEveryone(string chris, string melissa, string mayson, int expected)
    {
        SetPersonStates(chris, melissa, mayson);

        Assert.Equal(expected, CreateReminder(location: Away).GetLeadMinutes(options, haContext.Object));
    }

    [Fact]
    public void GetLeadMinutes_AtHome_IsZero()
    {
        SetPersonStates("home", "home", "home");

        Assert.Equal(0, CreateReminder(location: Home, people: "Melissa").GetLeadMinutes(options, haContext.Object));
    }

    [Fact]
    public void GetLeadMinutes_LeadTimeOfTheAppointment_Wins()
    {
        SetPersonStates("home", "home", "home");
        var away = CreateReminder(location: Away, people: "Melissa");
        away.Description = "Person: Melissa\nLeadTime: 20";
        var home = CreateReminder(location: Home, people: "Melissa");
        home.Description = "LeadTime: 3";

        Assert.Equal(20, away.GetLeadMinutes(options, haContext.Object));
        Assert.Equal(3, home.GetLeadMinutes(options, haContext.Object));
    }

    [Fact]
    public void GetLeadMinutes_LeadMinutesOfPeopleAreSettings()
    {
        SetPersonStates("home", "home", "home");
        var customOptions = new AppointmentRemindersOptions
        {
            HomeLocation = Home,
            DefaultStartLeadMinutes = 7,
            PersonLeadMinutes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["chris"] = 15 },
        };

        Assert.Equal(15, CreateReminder(location: Away, people: "Chris").GetLeadMinutes(customOptions, haContext.Object));
        Assert.Equal(7, CreateReminder(location: Away, people: "Melissa").GetLeadMinutes(customOptions, haContext.Object));
    }

    [Fact]
    public void UpdateLeadMinutes_LeadTimeChanges_IsSavedAndTheAnnouncementMoves()
    {
        // Melissa and Chris are going. Melissa has left, so it is Chris' 5 minutes and not Melissa's 10
        SetPersonStates("home", "work", "home");
        var reminder = CreateReminder(location: Away, people: "Chris,Melissa", leadMinutes: 10);
        reminder.TravelMinutes = 20;
        reminder.NextAnnouncementType = 30;
        reminder.NextAnnouncement = Start.AddMinutes(-10 - 20 - 30);

        var changed = reminder.UpdateLeadMinutes(options, haContext.Object);

        Assert.True(changed);
        Assert.Equal(5, reminder.ArriveLeadMinutes);
        Assert.Equal(Start.AddMinutes(-5 - 20 - 30), reminder.NextAnnouncement);
    }

    [Fact]
    public void UpdateLeadMinutes_LeadTimeIsTheSame_ChangesNothing()
    {
        SetPersonStates("home", "home", "home");
        var reminder = CreateReminder(location: Away, people: "Melissa", leadMinutes: 10);
        reminder.TravelMinutes = 20;
        reminder.NextAnnouncementType = 30;
        var announcement = Start.AddHours(-3);
        reminder.NextAnnouncement = announcement;

        var changed = reminder.UpdateLeadMinutes(options, haContext.Object);

        Assert.False(changed);
        Assert.Equal(announcement, reminder.NextAnnouncement);
    }

    [Fact]
    public void UpdateLeadMinutes_CancelledReminder_StaysCancelled()
    {
        SetPersonStates("home", "home", "home");
        var reminder = CreateReminder(location: Away, people: "Melissa", leadMinutes: 5);
        reminder.CancelReminder();

        reminder.UpdateLeadMinutes(options, haContext.Object);

        Assert.Equal(10, reminder.ArriveLeadMinutes);
        Assert.Null(reminder.NextAnnouncement);
        Assert.Equal(-1, reminder.NextAnnouncementType);
    }

    [Fact]
    public void SetAppointmentReminderOptions_SetsTheLeadMinutesOfThePeople()
    {
        SetPersonStates("home", "home", "home");
        var reminder = CreateReminder(location: Away, people: "Chris,Melissa");

        reminder.SetAppointmentReminderOptions(options, haContext.Object);

        Assert.Equal(10, reminder.ArriveLeadMinutes);
        Assert.Equal("120,60,30,15,0", reminder.AnnouncementTypes);
    }

    [Theory]
    [InlineData("home", "home", 10)]
    [InlineData("home", "work", 5)]
    [InlineData("work", "work", 10)]
    public void GetLeadMinutes_FirstAppointmentOfAnAnnouncementWithSomebodyElse_IsTheLongestOfThePeopleLeaving(string chris, string melissa, int expected)
    {
        // The first appointment is for Chris and Melissa has one 15 minutes later at the same place, so they leave together
        SetPersonStates(chris, melissa, "home");
        var first = CreateReminder(location: Away, people: "Chris", id: "first");
        var second = CreateReminder(location: Away, people: "Melissa", start: Start.AddMinutes(15), id: "second");

        var groups = AppointmentGrouping.GetReminderGroups([first, second], Home);

        Assert.Equal(["Melissa", "Chris"], groups["first"].People);
        Assert.Equal(expected, first.GetLeadMinutes(options, haContext.Object, groups["first"]));
    }

    [Fact]
    public void GetLeadMinutes_AppointmentThatIsPartOfAnotherAnnouncement_IsTheLeadTimeOfItsOwnPeople()
    {
        SetPersonStates("home", "home", "home");
        var first = CreateReminder(location: Away, people: "Melissa", id: "first");
        var second = CreateReminder(location: Away, people: "Chris", start: Start.AddMinutes(15), id: "second");

        var groups = AppointmentGrouping.GetReminderGroups([first, second], Home);

        Assert.False(groups.ContainsKey("second"));
        Assert.Equal(5, second.GetLeadMinutes(options, haContext.Object, null));
        Assert.Equal(10, first.GetLeadMinutes(options, haContext.Object, groups["first"]));
    }

    [Fact]
    public void GetLeadMinutes_PeopleThatAreNotRidingTogether_DoNotChangeTheLeadTime()
    {
        // The second appointment is more than 30 minutes later
        SetPersonStates("home", "home", "home");
        var first = CreateReminder(location: Away, people: "Chris", id: "first");
        var second = CreateReminder(location: Away, people: "Melissa", start: Start.AddMinutes(31), id: "second");

        var groups = AppointmentGrouping.GetReminderGroups([first, second], Home);

        Assert.Equal(5, first.GetLeadMinutes(options, haContext.Object, groups["first"]));
        Assert.Equal(10, second.GetLeadMinutes(options, haContext.Object, groups["second"]));
    }

    [Fact]
    public void GetLeadMinutes_AnAppointmentWithoutPeopleRidingAlong_IsForEveryoneSoItIsMelissasLeadTime()
    {
        SetPersonStates("home", "home", "home");
        var first = CreateReminder(location: Away, people: "Chris", id: "first");
        var second = CreateReminder(location: Away, start: Start.AddMinutes(15), id: "second");

        var groups = AppointmentGrouping.GetReminderGroups([first, second], Home);

        Assert.Equal(10, first.GetLeadMinutes(options, haContext.Object, groups["first"]));
    }

    [Fact]
    public void GetLeadMinutes_LeadTimeOfTheFirstAppointment_IsTheLongestOfThatAndThePeopleLeaving()
    {
        SetPersonStates("home", "home", "home");
        var longer = CreateReminder(location: Away, people: "Chris", id: "longer");
        longer.Description = "LeadTime: 20";
        var shorter = CreateReminder(location: Away, people: "Chris", id: "shorter", start: Start.AddHours(5));
        shorter.Description = "LeadTime: 3";
        var melissa1 = CreateReminder(location: Away, people: "Melissa", start: Start.AddMinutes(15), id: "melissa1");
        var melissa2 = CreateReminder(location: Away, people: "Melissa", start: Start.AddHours(5).AddMinutes(15), id: "melissa2");

        var groups = AppointmentGrouping.GetReminderGroups([longer, shorter, melissa1, melissa2], Home);

        Assert.Equal(20, longer.GetLeadMinutes(options, haContext.Object, groups["longer"]));
        Assert.Equal(10, shorter.GetLeadMinutes(options, haContext.Object, groups["shorter"]));
    }

    [Fact]
    public void GetLeadMinutes_AtHome_IsStillZeroForAGroup()
    {
        SetPersonStates("home", "home", "home");
        var first = CreateReminder(location: Home, people: "Chris", id: "first");
        var second = CreateReminder(location: Home, people: "Melissa", start: Start.AddMinutes(15), id: "second");

        var groups = AppointmentGrouping.GetReminderGroups([first, second], Home);

        Assert.Equal(0, first.GetLeadMinutes(options, haContext.Object, groups["first"]));
    }

    [Fact]
    public void UpdateLeadMinutes_PeopleStartRidingTogether_LeadTimeChangesAndTheAnnouncementMoves()
    {
        SetPersonStates("home", "home", "home");
        var first = CreateReminder(location: Away, people: "Chris", leadMinutes: 5, id: "first");
        first.TravelMinutes = 20;
        first.NextAnnouncementType = 30;
        first.NextAnnouncement = Start.AddMinutes(-5 - 20 - 30);
        var second = CreateReminder(location: Away, people: "Melissa", start: Start.AddMinutes(15), id: "second");
        var groups = AppointmentGrouping.GetReminderGroups([first, second], Home);

        var changed = first.UpdateLeadMinutes(options, haContext.Object, groups["first"]);

        Assert.True(changed);
        Assert.Equal(10, first.ArriveLeadMinutes);
        Assert.Equal(Start.AddMinutes(-10 - 20 - 30), first.NextAnnouncement);
    }

    private static AppointmentEntity CreateReminder(
        int? leadMinutes = null,
        LocationCoordinates? location = null,
        string summary = "event",
        string? people = null,
        DateTime? start = null,
        string id = "id")
    {
        var startTime = start ?? Start;
        return new AppointmentEntity(id, "calendar.family", summary, null, null, startTime)
        {
            People = people,
            Latitude = location?.Latitude,
            Longitude = location?.Longitude,
            ArriveLeadMinutes = leadMinutes,
        };
    }

    private void SetPersonStates(string chris, string melissa, string mayson)
    {
        haContext.Setup(x => x.GetState("person.chris")).Returns(new EntityState { State = chris });
        haContext.Setup(x => x.GetState("person.melissa")).Returns(new EntityState { State = melissa });
        haContext.Setup(x => x.GetState("person.mayson")).Returns(new EntityState { State = mayson });
    }
}
