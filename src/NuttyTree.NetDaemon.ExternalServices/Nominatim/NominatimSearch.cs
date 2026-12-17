using System.Text.RegularExpressions;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;

namespace NuttyTree.NetDaemon.ExternalServices.Nominatim;

// Builds the Nominatim queries to try for a calendar location, most precise first, and checks the places they return.
//
// Nominatim only returns places where every term matches the place's OpenStreetMap address, and the city on a mailing
// address often isn't part of that (rural addresses are filed under a township, for example). So the first queries use
// only the street, state and ZIP. Dropping the city makes it easier to match the wrong place so those results must be
// in the expected ZIP, and results far from where the search was biased to are always rejected.
internal static partial class NominatimSearch
{
    private const double MaxDistanceMiles = 300;

    private const double EarthRadiusMiles = 3958.8;

    public static IReadOnlyList<NominatimQuery> GetQueries(string address)
    {
        var normalized = LineBreaks().Replace(address, ", ");
        var parts = normalized.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return [];
        }

        var queries = new List<NominatimQuery>();

        // Calendar locations often start with a place name Nominatim doesn't know ("Some Restaurant, 123 Main St, City, ST")
        // so the street address starts at the first part that begins with a number
        var streetIndex = Array.FindIndex(parts, p => char.IsDigit(p[0]));
        var zipIndex = Array.FindIndex(parts, streetIndex + 1, p => Zip().IsMatch(p));
        if (streetIndex >= 0 && zipIndex > streetIndex)
        {
            var zip = Zip().Match(parts[zipIndex]).Value[..5];
            var street = parts[streetIndex];
            queries.Add(new NominatimQuery($"{street}, {parts[zipIndex]}", zip));

            // Nominatim doesn't match "Rd" in some names (County Rd 101) but "Road" doesn't match others (Old Shakopee Rd)
            var expandedStreet = Road().Replace(street, "Road");
            queries.Add(new NominatimQuery($"{expandedStreet}, {parts[zipIndex]}", zip));
        }

        queries.Add(new NominatimQuery(string.Join(", ", parts), null));
        for (var i = 1; i < parts.Length; i++)
        {
            if (char.IsDigit(parts[i][0]))
            {
                queries.Add(new NominatimQuery(string.Join(", ", parts.Skip(i)), null));
            }
        }

        return queries.DistinctBy(q => q.Text, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static bool IsAcceptable(NominatimQuery query, NominatimPlace place, LocationCoordinates? nearLocation, LocationCoordinates location)
    {
        if (query.ExpectedZip != null
            && place.Address?.Postcode is { Length: > 0 } postcode
            && !postcode.StartsWith(query.ExpectedZip, StringComparison.Ordinal))
        {
            return false;
        }

        return nearLocation == null || GetDistanceMiles(nearLocation, location) <= MaxDistanceMiles;
    }

    private static double GetDistanceMiles(LocationCoordinates from, LocationCoordinates to)
    {
        var fromLatitude = double.DegreesToRadians(from.Latitude);
        var toLatitude = double.DegreesToRadians(to.Latitude);
        var deltaLatitude = toLatitude - fromLatitude;
        var deltaLongitude = double.DegreesToRadians(to.Longitude - from.Longitude);
        var a = Math.Pow(Math.Sin(deltaLatitude / 2), 2) + (Math.Cos(fromLatitude) * Math.Cos(toLatitude) * Math.Pow(Math.Sin(deltaLongitude / 2), 2));
        return EarthRadiusMiles * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    [GeneratedRegex(@"\s*[\r\n]+\s*")]
    private static partial Regex LineBreaks();

    [GeneratedRegex(@"\b\d{5}(?:-\d{4})?\b")]
    private static partial Regex Zip();

    [GeneratedRegex(@"\bRd\b\.?", RegexOptions.IgnoreCase)]
    private static partial Regex Road();
}
