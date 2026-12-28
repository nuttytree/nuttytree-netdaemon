#nullable enable

using System;
using NuttyTree.NetDaemon.Application.AppointmentReminders.Extensions;
using NuttyTree.NetDaemon.Application.AppointmentReminders.Options;
using NuttyTree.NetDaemon.Infrastructure.Database.Entities;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;
using Xunit;
using static NuttyTree.NetDaemon.Application.AppointmentReminders.AppointmentConstants;

namespace NuttyTree.NetDaemon.Application.UnitTests.AppointmentReminders;

public class GetKnownLocationCoordinates_Tests
{
    private const string Family = "calendar.family";

    private const string Scouts = "calendar.troop_479";

    private static readonly LocationCoordinates Home = new() { Latitude = 44.0, Longitude = -93.0 };

    private readonly AppointmentRemindersOptions options = new() { HomeAddress = "123 Main St", HomeLocation = Home };

    [Theory]
    [InlineData("123 Main St, Town, MN")]
    [InlineData("123Main St")]
    [InlineData("Home")]
    [InlineData("home")]
    public void FamilyCalendar_HomeAddressOrHome_ReturnsHomeLocation(string location)
    {
        Assert.Same(Home, Create(Family, location).GetKnownLocationCoordinates(options));
    }

    [Theory]
    [InlineData("Ridgewood Church")]
    [InlineData("ridgewoodchurch, 1 Church Rd")]
    public void FamilyCalendar_RidgewoodChurch_ReturnsChurchLocation(string location)
    {
        Assert.Same(RidgewoodChurchLocation, Create(Family, location).GetKnownLocationCoordinates(options));
    }

    [Theory]
    [InlineData(ChrisChurchCalendarEntityId, "")]
    [InlineData(ChrisChurchCalendarEntityId, "Somewhere else")]
    [InlineData(MaysonChurchCalendarEntityId, "")]
    [InlineData(MaysonChurchCalendarEntityId, "Somewhere else")]
    public void ChurchCalendar_AnyLocation_ReturnsChurchLocation(string calendar, string location)
    {
        Assert.Same(RidgewoodChurchLocation, Create(calendar, location).GetKnownLocationCoordinates(options));
    }

    [Fact]
    public void FamilyCalendar_OtherLocation_ReturnsNull()
    {
        Assert.Null(Create(Family, "Some Restaurant, 9 Elm St").GetKnownLocationCoordinates(options));
    }

    [Theory]
    [InlineData("Various Sites in EP")]
    [InlineData("Other or TBD")]
    [InlineData("Pax Christi")]
    public void ScoutsCalendar_ChurchAreaLocations_ReturnsDefaultScoutsLocation(string location)
    {
        Assert.Same(DefaultScoutsLocation, Create(Scouts, location).GetKnownLocationCoordinates(options));
    }

    [Theory]
    [InlineData("Zoom")]
    [InlineData("online meeting")]
    public void ScoutsCalendar_Online_ReturnsHomeLocation(string location)
    {
        Assert.Same(Home, Create(Scouts, location).GetKnownLocationCoordinates(options));
    }

    [Fact]
    public void ScoutsCalendar_OtherLocation_ReturnsNull()
    {
        Assert.Null(Create(Scouts, "A State Park").GetKnownLocationCoordinates(options));
    }

    private static AppointmentEntity Create(string calendar, string location)
        => new("id", calendar, "event", null, location, DateTime.UtcNow);
}
