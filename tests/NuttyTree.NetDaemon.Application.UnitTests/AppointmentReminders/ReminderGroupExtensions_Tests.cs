#nullable enable

using System;
using Moq;
using NetDaemon.HassModel;
using NetDaemon.HassModel.Entities;
using NuttyTree.NetDaemon.Application.AppointmentReminders;
using NuttyTree.NetDaemon.Application.AppointmentReminders.Options;
using NuttyTree.NetDaemon.Infrastructure.Database.Entities;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;
using Xunit;

namespace NuttyTree.NetDaemon.Application.UnitTests.AppointmentReminders;

public class ReminderGroupExtensions_Tests
{
    private static readonly DateTime Start = new(2030, 1, 6, 15, 0, 0, DateTimeKind.Utc);

    private static readonly LocationCoordinates Home = new() { Latitude = 44.0, Longitude = -93.0 };

    private static readonly LocationCoordinates Away = new() { Latitude = 45.0, Longitude = -94.0 };

    private readonly Mock<IHaContext> haContext = new();

    private readonly AppointmentRemindersOptions options = new() { HomeLocation = Home };

    [Fact]
    public void GetAnnouncement_EveryoneThatIsHomeIsGoing_SaysYouEvenWhenNotAllOfUsAreGoing()
    {
        // Mayson is not home and not going
        SetState("chris", "home");
        SetState("melissa", "home");
        SetState("mayson", "work");

        var (message, people) = CreateGroup("Chris,Melissa").GetAnnouncement(options, haContext.Object);

        Assert.Equal("you need to leave for Dinner in approximately 30 minutes", message);
        Assert.Equal("Chris,Melissa", people);
    }

    [Fact]
    public void GetAnnouncement_SomebodyThatIsHomeIsNotGoing_NamesThePeopleGoing()
    {
        // Mayson is home but is not going
        SetState("chris", "home");
        SetState("melissa", "home");
        SetState("mayson", "home");

        var (message, people) = CreateGroup("Chris,Melissa").GetAnnouncement(options, haContext.Object);

        Assert.Equal("Melissa and Chris need to leave for Dinner in approximately 30 minutes", message);
        Assert.Equal("Chris,Melissa", people);
    }

    [Fact]
    public void GetAnnouncement_EveryoneIsGoingAndEveryoneIsHome_SaysYouInsteadOfNamingEveryone()
    {
        SetState("melissa", "home");
        SetState("chris", "home");
        SetState("mayson", "home");

        var (message, people) = CreateGroup("Melissa,Chris,Mayson").GetAnnouncement(options, haContext.Object);

        Assert.Equal("you need to leave for Dinner in approximately 30 minutes", message);

        // It is still for the people that are going, so it is only made when one of them is home
        Assert.Equal("Melissa,Chris,Mayson", people);
    }

    [Theory]
    [InlineData("work", "home", "home")]
    [InlineData("home", "not_home", "home")]
    [InlineData("home", "home", "work")]
    [InlineData("not_home", "not_home", "home")]
    [InlineData("home", "work", "work")]
    public void GetAnnouncement_EveryoneIsGoing_SaysYouWhoeverIsHome(string melissa, string chris, string mayson)
    {
        SetState("melissa", melissa);
        SetState("chris", chris);
        SetState("mayson", mayson);

        var (message, _) = CreateGroup("Melissa,Chris,Mayson").GetAnnouncement(options, haContext.Object);

        Assert.Equal("you need to leave for Dinner in approximately 30 minutes", message);
    }

    [Fact]
    public void GetAnnouncement_EveryoneIsGoingAndNobodyIsHome_NamesEveryoneInOrder()
    {
        SetState("melissa", "work");
        SetState("chris", "work");
        SetState("mayson", "work");

        var (message, _) = CreateGroup("Mayson,Chris,Melissa").GetAnnouncement(options, haContext.Object);

        Assert.Equal("Melissa, Chris and Mayson need to leave for Dinner in approximately 30 minutes", message);
    }

    [Theory]
    [InlineData("home", "home", "home")]
    [InlineData("home", "work", "home")]
    [InlineData("work", "work", "work")]
    public void GetAnnouncement_GenericAnnouncement_SaysYouWhoeverIsHome(string melissa, string chris, string mayson)
    {
        SetState("melissa", melissa);
        SetState("chris", chris);
        SetState("mayson", mayson);
        var appointment = CreateAppointment(null);
        var group = new ReminderGroup(appointment, [appointment], ["Melissa", "Chris", "Mayson"], true, false);

        var (message, people) = group.GetAnnouncement(options, haContext.Object);

        Assert.Equal("you need to leave for Dinner in approximately 30 minutes", message);
        Assert.Null(people);
    }

    [Theory]
    [InlineData("work")]
    [InlineData("not_home")]
    [InlineData("Some Other Zone")]
    [InlineData("unavailable")]
    [InlineData("unknown")]
    public void GetAnnouncement_OnePersonIsComingFromSomewhereElse_NamesOnlyThePersonAtHome(string chrisState)
    {
        // Chris comes straight from work and Melissa comes from home, Mayson is home but is not going
        SetState("chris", chrisState);
        SetState("melissa", "home");
        SetState("mayson", "home");

        var (message, people) = CreateGroup("Chris,Melissa").GetAnnouncement(options, haContext.Object);

        Assert.Equal("Melissa needs to leave for Dinner in approximately 30 minutes", message);

        // The announcement is made because Melissa is home
        Assert.Equal("Chris,Melissa", people);
    }

    [Fact]
    public void GetAnnouncement_PersonEntityDoesNotExist_IsNotHome()
    {
        SetState("melissa", "home");
        SetState("mayson", "home");

        var (message, _) = CreateGroup("Chris,Melissa").GetAnnouncement(options, haContext.Object);

        Assert.Equal("Melissa needs to leave for Dinner in approximately 30 minutes", message);
    }

    [Fact]
    public void GetAnnouncement_PersonGoingIsComingFromSomewhereElseAndNobodyElseIsHome_SaysYou()
    {
        // The only person that is home is the one that is going
        SetState("chris", "work");
        SetState("melissa", "home");
        SetState("mayson", "work");

        var (message, _) = CreateGroup("Chris,Melissa").GetAnnouncement(options, haContext.Object);

        Assert.Equal("you need to leave for Dinner in approximately 30 minutes", message);
    }

    [Fact]
    public void GetAnnouncement_NobodyIsHome_NamesEveryoneForTheAnnouncementThatIsNotMade()
    {
        SetState("chris", "work");
        SetState("melissa", "not_home");

        var (message, people) = CreateGroup("Chris,Melissa").GetAnnouncement(options, haContext.Object);

        Assert.Equal("Melissa and Chris need to leave for Dinner in approximately 30 minutes", message);
        Assert.Equal("Chris,Melissa", people);
    }

    [Fact]
    public void GetAnnouncement_GenericAnnouncement_IsNotForAnyone()
    {
        SetState("chris", "home");
        SetState("melissa", "home");
        var group = new ReminderGroup(CreateAppointment(null), [CreateAppointment(null)], ["Melissa", "Chris", "Mayson"], true, false);

        var (message, people) = group.GetAnnouncement(options, haContext.Object);

        Assert.Equal("you need to leave for Dinner in approximately 30 minutes", message);
        Assert.Null(people);
    }

    [Fact]
    public void GetAnnouncement_GroupedAppointments_ListsThemAndOnlyNamesThePeopleAtHome()
    {
        SetState("mayson", "home");
        SetState("chris", "work");
        SetState("melissa", "home");
        var coffeeBar = CreateAppointment("Mayson", "Coffee Bar");
        var donuts = CreateAppointment("Mayson,Chris", "Donuts and Dialog");
        var group = new ReminderGroup(coffeeBar, [coffeeBar, donuts], ["Chris", "Mayson"], false, false);

        var (message, people) = group.GetAnnouncement(options, haContext.Object);

        Assert.Equal("Mayson needs to leave for Coffee Bar and Donuts and Dialog in approximately 30 minutes", message);
        Assert.Equal("Chris,Mayson", people);
    }

    private static ReminderGroup CreateGroup(string people)
    {
        var appointment = CreateAppointment(people);
        return new ReminderGroup(appointment, [appointment], people.Split(','), false, false);
    }

    private static AppointmentEntity CreateAppointment(string? people, string summary = "Dinner")
        => new("id", "calendar.family", summary, null, "Somewhere", Start)
        {
            People = people,
            Latitude = Away.Latitude,
            Longitude = Away.Longitude,
            TravelMinutes = 10,
            NextAnnouncementType = 30,
        };

    private void SetState(string person, string state)
        => haContext.Setup(x => x.GetState($"person.{person}")).Returns(new EntityState { State = state });
}
