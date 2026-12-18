using System.Text.Json.Serialization;

namespace NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;

public sealed class LocationCoordinates : IEquatable<LocationCoordinates>
{
    private const double EarthRadiusMiles = 3958.8;

    public static LocationCoordinates Empty { get; } = new LocationCoordinates { Latitude = 0, Longitude = 0 };

    [JsonPropertyName("lat")]
    public double Latitude { get; set; }

    [JsonPropertyName("lon")]
    public double Longitude { get; set; }

    // The distance over the surface of the earth
    public double GetDistanceMiles(LocationCoordinates other)
    {
        var fromLatitude = double.DegreesToRadians(Latitude);
        var toLatitude = double.DegreesToRadians(other.Latitude);
        var deltaLatitude = toLatitude - fromLatitude;
        var deltaLongitude = double.DegreesToRadians(other.Longitude - Longitude);
        var a = Math.Pow(Math.Sin(deltaLatitude / 2), 2) + (Math.Cos(fromLatitude) * Math.Cos(toLatitude) * Math.Pow(Math.Sin(deltaLongitude / 2), 2));
        return EarthRadiusMiles * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    public bool Equals(LocationCoordinates? other) => other?.Latitude == Latitude && other?.Longitude == Longitude;

    public override bool Equals(object? obj) => Equals(obj as LocationCoordinates);

    public override int GetHashCode() => HashCode.Combine(Latitude, Longitude);
}
