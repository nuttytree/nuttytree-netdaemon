using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetDaemon.HassModel;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;
using NuttyTree.NetDaemon.Infrastructure.RateLimiting;

namespace NuttyTree.NetDaemon.Infrastructure.HomeAssistant;

internal sealed class GoogleTravelTimes : IGoogleTravelTimes
{
    private const double DefaultTravelMinutes = 15;

    private const double MetersPerMile = 1609.344;

    // Home Assistant moves a departure time that is already past to tomorrow, so don't send one that could be past by the time it is handled
    private const int MinimumDepartureDelayMinutes = 2;

    // The local time of Home Assistant as text, it is updated every minute
    private const string LocalTimeEntityId = "sensor.date_time_iso";

    private readonly IServices homeAssistantServices;

    private readonly IHaContext haContext;

    private readonly IRateLimiter<GoogleTravelTimes> rateLimiter;

    private readonly GoogleTravelTimeOptions options;

    private readonly ILogger<GoogleTravelTimes> logger;

    public GoogleTravelTimes(
        IServices homeAssistantServices,
        IHaContext haContext,
        IRateLimiter<GoogleTravelTimes> rateLimiter,
        IOptions<GoogleTravelTimeOptions> options,
        ILogger<GoogleTravelTimes> logger)
    {
        this.homeAssistantServices = homeAssistantServices;
        this.haContext = haContext;
        this.rateLimiter = rateLimiter;
        this.options = options.Value;
        this.logger = logger;
        rateLimiter.DefaultDelayBetweenTasks = TimeSpan.FromSeconds(1);
    }

    public Task<TravelTime?> GetTravelTimeAsync(LocationCoordinates? fromLocation, LocationCoordinates? toLocation, DateTime arriveTime, double? expectedTravelMinutes = null)
        => fromLocation == null || toLocation == null
            ? Task.FromResult<TravelTime?>(null)
            : RequestTravelTimeAsync(FormatCoordinates(fromLocation), FormatCoordinates(toLocation), arriveTime, expectedTravelMinutes);

    public Task<TravelTime?> GetTravelTimeAsync(LocationCoordinates? fromLocation, string? toAddress, DateTime arriveTime, double? expectedTravelMinutes = null)
        => fromLocation == null || string.IsNullOrWhiteSpace(toAddress)
            ? Task.FromResult<TravelTime?>(null)
            : RequestTravelTimeAsync(FormatCoordinates(fromLocation), toAddress.Trim(), arriveTime, expectedTravelMinutes);

    internal static TravelTime? GetFastestRoute(JsonElement? response)
    {
        if (response?.ValueKind != JsonValueKind.Object
            || !response.Value.TryGetProperty("routes", out var routes)
            || routes.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        TravelTime? fastest = null;
        foreach (var route in routes.EnumerateArray())
        {
            // Duration is in seconds and distance is in meters
            if (route.ValueKind == JsonValueKind.Object
                && route.TryGetProperty("duration", out var duration)
                && duration.ValueKind == JsonValueKind.Number
                && route.TryGetProperty("distance_meters", out var distance)
                && distance.ValueKind == JsonValueKind.Number
                && duration.GetDouble() > 0
                && distance.GetDouble() > 0
                && (fastest == null || duration.GetDouble() / 60 < fastest.Minutes))
            {
                fastest = new TravelTime(distance.GetDouble() / MetersPerMile, duration.GetDouble() / 60);
            }
        }

        return fastest;
    }

    // The departure time is only a time of day, so it can't describe a departure that is a day or more away. Home Assistant reads it
    // in its own time zone, the offset is how far ahead of UTC that is.
    internal static TimeOnly? GetDepartureTime(DateTime utcNow, TimeSpan utcOffset, DateTime arriveTimeUtc, double? expectedTravelMinutes)
    {
        var leaveInMinutes = (arriveTimeUtc - utcNow).TotalMinutes - (expectedTravelMinutes ?? DefaultTravelMinutes);
        if (leaveInMinutes < MinimumDepartureDelayMinutes || leaveInMinutes >= 24 * 60)
        {
            return null;
        }

        // Home Assistant only accepts whole seconds
        var departure = utcNow.AddMinutes(Math.Round(leaveInMinutes)) + utcOffset;
        return new TimeOnly(departure.Hour, departure.Minute, departure.Second);
    }

    // The app runs in UTC and does not know the time zone of Home Assistant, but it can tell what time it is there. The clock of Home
    // Assistant can be up to a minute behind and time zones are a multiple of 15 minutes ahead of UTC.
    internal static TimeSpan? GetUtcOffset(string? homeAssistantLocalTime, DateTime utcNow)
    {
        if (!DateTime.TryParse(homeAssistantLocalTime, CultureInfo.InvariantCulture, DateTimeStyles.None, out var localTime))
        {
            return null;
        }

        return TimeSpan.FromMinutes(Math.Round((localTime - utcNow).TotalMinutes / 15) * 15);
    }

    private static string FormatCoordinates(LocationCoordinates location)
        => string.Create(CultureInfo.InvariantCulture, $"{location.Latitude:0.000000},{location.Longitude:0.000000}");

    private async Task<TravelTime?> RequestTravelTimeAsync(string origin, string destination, DateTime arriveTime, double? expectedTravelMinutes)
    {
        if (string.IsNullOrWhiteSpace(options.ConfigEntryId))
        {
            logger.LogError("The GoogleTravelTime:ConfigEntryId setting is missing so travel times can't be retrieved");
            return null;
        }

        await rateLimiter.WaitAsync();

        // Leave early enough to arrive at the requested time using the expected travel time, or use current traffic when it is time to
        // leave or when the time of day in Home Assistant is not known
        var utcNow = DateTime.UtcNow;
        var utcOffset = GetUtcOffset(haContext.GetState(LocalTimeEntityId)?.State, utcNow);
        var departureTime = utcOffset == null ? null : GetDepartureTime(utcNow, utcOffset.Value, arriveTime, expectedTravelMinutes);

        JsonElement? response;
        try
        {
            response = await homeAssistantServices.GoogleTravelTime.GetTravelTimesAsync(new GoogleTravelTimeGetTravelTimesParameters
            {
                ConfigEntryId = options.ConfigEntryId,
                Origin = origin,
                Destination = destination,
                Units = "imperial",
                DepartureTime = departureTime,
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Home Assistant could not get the Google travel time from {Origin} to {Destination}", origin, destination);
            return null;
        }

        var route = GetFastestRoute(response);
        if (route == null)
        {
            logger.LogWarning("Home Assistant returned no usable Google route from {Origin} to {Destination}: {Response}", origin, destination, response?.ToString());
            return null;
        }

        logger.LogInformation(
            "Google route from {Origin} to {Destination} departing {DepartureTime} is {Miles:0.0} miles and {Minutes:0.0} minutes",
            origin,
            destination,
            departureTime?.ToString("HH:mm:ss", CultureInfo.InvariantCulture) ?? "now",
            route.Miles,
            route.Minutes);
        return route;
    }
}
