using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;
using NuttyTree.NetDaemon.Infrastructure.RateLimiting;

namespace NuttyTree.NetDaemon.ExternalServices.Nominatim;

internal sealed partial class NominatimGeocoder : IAddressGeocoder
{
    // Nominatim's usage policy allows at most one request per second
    private const string NominatimRateLimiterName = "Nominatim";

    // Half the size, in degrees, of the area around the search location that Nominatim ranks higher (roughly 70 miles)
    private const double SearchAreaDegrees = 1.0;

    private static readonly TimeSpan NominatimDelayBetweenRequests = TimeSpan.FromSeconds(1.1);

    // A location is kept for a month after it was last looked up, the month starts over each time it is read from the cache
    private static readonly DistributedCacheEntryOptions CacheEntryOptions = new() { SlidingExpiration = TimeSpan.FromDays(30) };

    private readonly INominatimApi nominatimApi;

    private readonly IRateLimiter<NominatimGeocoder> rateLimiter;

    private readonly IDistributedCache cache;

    private readonly ILogger<NominatimGeocoder> logger;

    public NominatimGeocoder(
        INominatimApi nominatimApi,
        IRateLimiter<NominatimGeocoder> rateLimiter,
        IDistributedCache cache,
        ILogger<NominatimGeocoder> logger)
    {
        this.nominatimApi = nominatimApi;
        this.rateLimiter = rateLimiter;
        this.cache = cache;
        this.logger = logger;
    }

    public async Task<AddressLocation?> GetAddressLocationFromAddressAsync(string? address, LocationCoordinates? nearLocation = null)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return null;
        }

        var cacheKey = GetCacheKey(address);
        var cachedLocation = await GetCachedLocationAsync(cacheKey, address);
        if (cachedLocation != null)
        {
            return cachedLocation;
        }

        var viewbox = nearLocation == null ? null : FormatViewbox(nearLocation);
        foreach (var query in NominatimSearch.GetQueries(address))
        {
            List<NominatimPlace> places;
            try
            {
                await rateLimiter.WaitAsync(NominatimRateLimiterName, NominatimDelayBetweenRequests);
                places = await nominatimApi.SearchAsync(query.Text, viewbox);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Callers treat a missing location as "look it up again later", so don't let one failure stop them
                logger.LogWarning(ex, "Nominatim could not look up the location of {Address}", query.Text);
                return null;
            }

            var location = ParseFirstLocation(query, places, nearLocation);
            if (location != null)
            {
                logger.LogInformation("Nominatim found {LocationName} for address {Address} using {Query}", location.Name, address, query.Text);
                await SetCachedLocationAsync(cacheKey, location, address);
                return location;
            }
        }

        logger.LogWarning("Nominatim returned no locations for address {Address}", address);
        return null;
    }

    // Addresses that only differ in case or white space are the same location
    internal static string GetCacheKey(string address)
        => $"nominatim:{Whitespace().Replace(address.Trim(), " ").ToUpperInvariant()}";

    // Nominatim's viewbox is <x1>,<y1>,<x2>,<y2>: two opposite corners as longitude,latitude
    private static string FormatViewbox(LocationCoordinates location)
        => string.Create(
            CultureInfo.InvariantCulture,
            $"{location.Longitude - SearchAreaDegrees:0.000000},{location.Latitude + SearchAreaDegrees:0.000000},{location.Longitude + SearchAreaDegrees:0.000000},{location.Latitude - SearchAreaDegrees:0.000000}");

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    private async Task<AddressLocation?> GetCachedLocationAsync(string cacheKey, string address)
    {
        // Reading the entry also starts its month over. The cache is only a shortcut so a problem with it must not stop the lookup.
        try
        {
            var bytes = await cache.GetAsync(cacheKey);
            var location = bytes == null ? null : JsonSerializer.Deserialize<AddressLocation>(bytes);
            if (location != null)
            {
                logger.LogInformation("Using the cached location {LocationName} for address {Address}", location.Name, address);
            }

            return location;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not read the cached location of {Address}", address);
            return null;
        }
    }

    private async Task SetCachedLocationAsync(string cacheKey, AddressLocation location, string address)
    {
        try
        {
            await cache.SetAsync(cacheKey, JsonSerializer.SerializeToUtf8Bytes(location), CacheEntryOptions);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not cache the location of {Address}", address);
        }
    }

    private AddressLocation? ParseFirstLocation(NominatimQuery query, List<NominatimPlace>? places, LocationCoordinates? nearLocation)
    {
        foreach (var place in places ?? [])
        {
            if (double.TryParse(place.Latitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var latitude)
                && double.TryParse(place.Longitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var longitude))
            {
                var coordinates = new LocationCoordinates { Latitude = latitude, Longitude = longitude };
                if (!NominatimSearch.IsAcceptable(query, place, nearLocation, coordinates))
                {
                    logger.LogInformation("Ignoring Nominatim result {DisplayName} for {Query} because it is not in the expected area", place.DisplayName, query.Text);
                    continue;
                }

                return new AddressLocation
                {
                    Name = string.IsNullOrEmpty(place.Name) ? place.DisplayName : place.Name,
                    Location = coordinates,
                };
            }
        }

        return null;
    }
}
