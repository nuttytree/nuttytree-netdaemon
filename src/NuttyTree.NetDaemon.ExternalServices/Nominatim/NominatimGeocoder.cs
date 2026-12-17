using System.Globalization;
using Microsoft.Extensions.Logging;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;
using NuttyTree.NetDaemon.Infrastructure.RateLimiting;

namespace NuttyTree.NetDaemon.ExternalServices.Nominatim;

internal sealed class NominatimGeocoder : IAddressGeocoder
{
    // Nominatim's usage policy allows at most one request per second
    private const string NominatimRateLimiterName = "Nominatim";

    // Half the size, in degrees, of the area around the search location that Nominatim ranks higher (roughly 70 miles)
    private const double SearchAreaDegrees = 1.0;

    private static readonly TimeSpan NominatimDelayBetweenRequests = TimeSpan.FromSeconds(1.1);

    private readonly INominatimApi nominatimApi;

    private readonly IRateLimiter<NominatimGeocoder> rateLimiter;

    private readonly ILogger<NominatimGeocoder> logger;

    public NominatimGeocoder(
        INominatimApi nominatimApi,
        IRateLimiter<NominatimGeocoder> rateLimiter,
        ILogger<NominatimGeocoder> logger)
    {
        this.nominatimApi = nominatimApi;
        this.rateLimiter = rateLimiter;
        this.logger = logger;
    }

    public async Task<AddressLocation?> GetAddressLocationFromAddressAsync(string? address, LocationCoordinates? nearLocation = null)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return null;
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
                return location;
            }
        }

        logger.LogWarning("Nominatim returned no locations for address {Address}", address);
        return null;
    }

    // Nominatim's viewbox is <x1>,<y1>,<x2>,<y2>: two opposite corners as longitude,latitude
    private static string FormatViewbox(LocationCoordinates location)
        => string.Create(
            CultureInfo.InvariantCulture,
            $"{location.Longitude - SearchAreaDegrees:0.000000},{location.Latitude + SearchAreaDegrees:0.000000},{location.Longitude + SearchAreaDegrees:0.000000},{location.Latitude - SearchAreaDegrees:0.000000}");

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
