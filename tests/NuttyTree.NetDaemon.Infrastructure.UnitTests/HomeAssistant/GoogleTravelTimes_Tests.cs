#nullable enable

using System;
using System.Globalization;
using System.Text.Json;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant;
using Xunit;

namespace NuttyTree.NetDaemon.Infrastructure.UnitTests.HomeAssistant;

public class GoogleTravelTimes_Tests
{
    private static readonly DateTime Now = new(2030, 1, 1, 10, 0, 0, DateTimeKind.Utc);

    private static readonly TimeSpan Utc = TimeSpan.Zero;

    [Fact]
    public void GetFastestRoute_ConvertsSecondsToMinutesAndMetersToMiles()
    {
        var response = Parse("""{"routes":[{"duration":740,"duration_text":"12 mins","static_duration":648,"distance_meters":6912,"distance_text":"4.3 mi"}]}""");

        var route = GoogleTravelTimes.GetFastestRoute(response);

        Assert.NotNull(route);
        Assert.Equal(740 / 60.0, route.Minutes, 6);
        Assert.Equal(6912 / 1609.344, route.Miles, 6);
    }

    [Fact]
    public void GetFastestRoute_MultipleRoutes_ReturnsTheFastest()
    {
        var response = Parse("""{"routes":[{"duration":1200,"distance_meters":10000},{"duration":600,"distance_meters":20000},{"duration":900,"distance_meters":5000}]}""");

        var route = GoogleTravelTimes.GetFastestRoute(response);

        Assert.NotNull(route);
        Assert.Equal(10, route.Minutes);
        Assert.Equal(20000 / 1609.344, route.Miles, 6);
    }

    [Theory]
    [InlineData("""{"routes":[]}""")]
    [InlineData("""{}""")]
    [InlineData("""{"routes":"none"}""")]
    [InlineData("""[]""")]
    [InlineData("""{"routes":[{"duration":0,"distance_meters":100}]}""")]
    [InlineData("""{"routes":[{"duration":100,"distance_meters":0}]}""")]
    [InlineData("""{"routes":[{"duration":"100","distance_meters":100}]}""")]
    [InlineData("""{"routes":[{"duration":100}]}""")]
    [InlineData("""{"routes":[5]}""")]
    public void GetFastestRoute_NoUsableRoute_ReturnsNull(string json)
    {
        Assert.Null(GoogleTravelTimes.GetFastestRoute(Parse(json)));
    }

    [Fact]
    public void GetFastestRoute_NoResponse_ReturnsNull()
    {
        Assert.Null(GoogleTravelTimes.GetFastestRoute(null));
    }

    [Fact]
    public void GetDepartureTime_LeaveLater_IsNowPlusTheTimeUntilWeNeedToLeave()
    {
        // Arrive in 90 minutes with a 30 minute drive, so leave in 60 minutes
        var departureTime = GoogleTravelTimes.GetDepartureTime(Now, Utc, Now.AddMinutes(90), 30);

        Assert.Equal(new TimeOnly(11, 0, 0), departureTime);
    }

    [Fact]
    public void GetDepartureTime_HomeAssistantIsBehindUtc_IsATimeOfDayInHomeAssistantsTimeZone()
    {
        // It is 10:00 in UTC and 04:00 in Home Assistant when we need to leave in 60 minutes, which is 05:00 for Home Assistant
        var departureTime = GoogleTravelTimes.GetDepartureTime(Now, TimeSpan.FromHours(-6), Now.AddMinutes(90), 30);

        Assert.Equal(new TimeOnly(5, 0, 0), departureTime);
    }

    [Fact]
    public void GetDepartureTime_NoExpectedTravelTime_UsesTheDefaultOfFifteenMinutes()
    {
        var departureTime = GoogleTravelTimes.GetDepartureTime(Now, Utc, Now.AddMinutes(75), null);

        Assert.Equal(new TimeOnly(11, 0, 0), departureTime);
    }

    [Fact]
    public void GetDepartureTime_NowHasFractionalSeconds_IsTruncatedToWholeSeconds()
    {
        var now = new DateTime(2030, 1, 1, 10, 0, 7, DateTimeKind.Utc).AddTicks(1234567);

        var departureTime = GoogleTravelTimes.GetDepartureTime(now, Utc, now.AddMinutes(90), 30);

        Assert.Equal(new TimeOnly(11, 0, 7), departureTime);
    }

    [Theory]
    [InlineData(0, 19, 30)]
    [InlineData(-6, 13, 30)]
    [InlineData(5.5, 1, 0)]
    public void GetDepartureTime_LeavingAfterMidnightInHomeAssistant_IsATimeOfDayInItsTimeZone(double offsetHours, int expectedHour, int expectedMinute)
    {
        // At 18:30 in UTC leaving in 60 minutes is 19:30 in UTC, 13:30 in Chicago and 01:00 the next day in India
        var now = new DateTime(2030, 1, 1, 18, 30, 0, DateTimeKind.Utc);

        var departureTime = GoogleTravelTimes.GetDepartureTime(now, TimeSpan.FromHours(offsetHours), now.AddMinutes(90), 30);

        Assert.Equal(new TimeOnly(expectedHour, expectedMinute, 0), departureTime);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(-30)]
    public void GetDepartureTime_TimeToLeaveIsNearOrPast_IsNullSoCurrentTrafficIsUsed(double minutesUntilLeave)
    {
        var departureTime = GoogleTravelTimes.GetDepartureTime(Now, Utc, Now.AddMinutes(30 + minutesUntilLeave), 30);

        Assert.Null(departureTime);
    }

    [Fact]
    public void GetDepartureTime_LeaveAtLeastADayAway_IsNull()
    {
        var departureTime = GoogleTravelTimes.GetDepartureTime(Now, Utc, Now.AddHours(30), 30);

        Assert.Null(departureTime);
    }

    [Theory]
    [InlineData("2026-12-17T22:30:00", "2026-12-18T04:30:00", -6)]
    [InlineData("2026-12-17T22:30:00", "2026-12-18T04:30:45", -6)]
    [InlineData("2026-12-17T22:30:00", "2026-12-18T04:31:20", -6)]
    [InlineData("2026-07-17T23:30:00", "2026-07-18T04:30:10", -5)]
    [InlineData("2026-12-18T04:30:00", "2026-12-18T04:30:00", 0)]
    [InlineData("2026-12-18T10:00:00", "2026-12-18T04:30:20", 5.5)]
    [InlineData("2026-12-18T14:30:00", "2026-12-18T04:30:00", 10)]
    public void GetUtcOffset_IsHowFarTheTimeInHomeAssistantIsAheadOfUtc(string homeAssistantTime, string utcNow, double expectedHours)
    {
        var offset = GoogleTravelTimes.GetUtcOffset(homeAssistantTime, DateTime.Parse(utcNow, CultureInfo.InvariantCulture));

        Assert.Equal(TimeSpan.FromHours(expectedHours), offset);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("unavailable")]
    [InlineData("unknown")]
    [InlineData("tomorrow")]
    public void GetUtcOffset_TimeInHomeAssistantIsNotKnown_IsNull(string? homeAssistantTime)
    {
        Assert.Null(GoogleTravelTimes.GetUtcOffset(homeAssistantTime, new DateTime(2026, 12, 18, 4, 30, 0, DateTimeKind.Utc)));
    }

    [Fact]
    public void ServiceParameters_SerializeTheDepartureTimeAsATimeOfDayWithWholeSeconds()
    {
        var parameters = new GoogleTravelTimeGetTravelTimesParameters
        {
            ConfigEntryId = "entry",
            Origin = "44.1,-93.2",
            Destination = "1 Main St",
            Units = "imperial",
            DepartureTime = new TimeOnly(11, 0, 7),
        };

        var json = JsonSerializer.Serialize(parameters);

        Assert.Contains("\"config_entry_id\":\"entry\"", json, StringComparison.Ordinal);
        Assert.Contains("\"departure_time\":\"11:00:07\"", json, StringComparison.Ordinal);
    }

    private static JsonElement Parse(string json) => JsonElement.Parse(json);
}
