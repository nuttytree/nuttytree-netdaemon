#nullable enable

using System;
using NuttyTree.NetDaemon.Application.AppointmentReminders.Extensions;
using NuttyTree.NetDaemon.Application.AppointmentReminders.Options;
using NuttyTree.NetDaemon.Infrastructure.Database.Entities;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;
using Xunit;

namespace NuttyTree.NetDaemon.Application.UnitTests.AppointmentReminders;

public class AppointmentReminderEntityExtensions_Tests
{
    private static readonly DateTime Start = new(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private static readonly LocationCoordinates Home = new() { Latitude = 44.0, Longitude = -93.0 };

    private static readonly LocationCoordinates Away = new() { Latitude = 45.0, Longitude = -94.0 };

    private readonly AppointmentRemindersOptions options = new() { HomeLocation = Home };

    [Fact]
    public void Cancel_ClearsAnnouncementAndTravelTimeUpdate()
    {
        var reminder = CreateReminder();
        reminder.NextAnnouncementType = 30;
        reminder.NextAnnouncement = Start;
        reminder.NextTravelTimeUpdate = Start;

        reminder.Cancel();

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
    public void GetArriveDateTime_EndReminder_IsEndMinusLeadMinutes()
    {
        var reminder = CreateReminder(ReminderType.End, leadMinutes: 10);

        Assert.Equal(Start.AddHours(1).AddMinutes(-10), reminder.GetArriveDateTime());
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
        reminder.Appointment.LocationLookupAttempts = 2;
        reminder.Appointment.LastLocationLookup = lastLookup;

        reminder.SetLocationNotFound();

        Assert.Equal(lastLookup.AddMinutes(60), reminder.NextTravelTimeUpdate);
        Assert.Equal(Start.AddMinutes(-15 - 30), reminder.NextAnnouncement);
    }

    [Fact]
    public void SetLocationNotFound_AttemptsExhausted_StopsRetryingButStillAnnounces()
    {
        var reminder = CreateReminder(leadMinutes: 0);
        reminder.NextAnnouncementType = 30;
        reminder.Appointment.LocationLookupAttempts = 5;
        reminder.Appointment.LastLocationLookup = DateTime.UtcNow;

        reminder.SetLocationNotFound();

        Assert.Null(reminder.NextTravelTimeUpdate);
        Assert.Equal(Start.AddMinutes(-15 - 30), reminder.NextAnnouncement);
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
        var reminder = CreateReminder(location: Away, summary: "dentist", person: "Chris");
        reminder.TravelMinutes = 10;
        reminder.NextAnnouncementType = 30;

        Assert.Equal("Chris needs to leave for dentist in approximately 30 minutes", reminder.GetReminderMessage(options));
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
        var reminder = CreateReminder(location: Home, summary: "game night", person: "Mayson");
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
        var reminder = CreateReminder(location: Away, summary: "dentist", person: "Chris");
        reminder.NextAnnouncementType = announcementType;

        Assert.Equal(
            $"I could not determine the travel time for dentist, but Chris needs to be there in approximately {expectedTime}",
            reminder.GetReminderMessage(options));
    }

    private static AppointmentReminderEntity CreateReminder(
        ReminderType type = ReminderType.Start,
        int? leadMinutes = null,
        LocationCoordinates? location = null,
        string summary = "event",
        string? person = null,
        DateTime? start = null)
    {
        var startTime = start ?? Start;
        var appointment = new AppointmentEntity("id", "calendar.family", summary, null, null, startTime, startTime.AddHours(1), false)
        {
            Person = person,
            Latitude = location?.Latitude,
            Longitude = location?.Longitude,
        };
        var reminder = new AppointmentReminderEntity($"id-{type}", type)
        {
            ArriveLeadMinutes = leadMinutes,
            Appointment = appointment,
        };
        appointment.Reminders.Add(reminder);
        return reminder;
    }
}
