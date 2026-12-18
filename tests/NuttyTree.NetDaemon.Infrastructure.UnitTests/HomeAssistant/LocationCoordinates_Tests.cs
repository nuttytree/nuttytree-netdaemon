#nullable enable

using System.Text.Json;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;
using Xunit;

namespace NuttyTree.NetDaemon.Infrastructure.UnitTests.HomeAssistant;

public class LocationCoordinates_Tests
{
    [Fact]
    public void Equals_SameCoordinates_AreEqualWithSameHashCode()
    {
        var first = new LocationCoordinates { Latitude = 44.5, Longitude = -93.5 };
        var second = new LocationCoordinates { Latitude = 44.5, Longitude = -93.5 };

        Assert.True(first.Equals(second));
        Assert.True(first.Equals((object)second));
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    [Fact]
    public void Equals_DifferentCoordinatesOrNull_AreNotEqual()
    {
        var location = new LocationCoordinates { Latitude = 44.5, Longitude = -93.5 };

        Assert.False(location.Equals(new LocationCoordinates { Latitude = 44.5, Longitude = -93.6 }));
        Assert.False(location.Equals((LocationCoordinates?)null));
        Assert.False(location.Equals("not coordinates"));
    }

    [Fact]
    public void Empty_IsZeroZero()
    {
        Assert.Equal(new LocationCoordinates(), LocationCoordinates.Empty);
    }

    [Fact]
    public void Json_UsesLatAndLonNames()
    {
        var location = JsonSerializer.Deserialize<LocationCoordinates>("""{"lat": 1.5, "lon": -2.5}""")!;

        Assert.Equal(1.5, location.Latitude);
        Assert.Equal(-2.5, location.Longitude);
    }

    [Fact]
    public void GetDistanceMiles_IsTheDistanceOverTheSurfaceOfTheEarth()
    {
        // A degree of latitude is a little over 69 miles
        var from = new LocationCoordinates { Latitude = 44.0, Longitude = -93.0 };

        Assert.Equal(0, from.GetDistanceMiles(from), 6);
        Assert.Equal(69.1, from.GetDistanceMiles(new LocationCoordinates { Latitude = 45.0, Longitude = -93.0 }), 1);
        Assert.Equal(from.GetDistanceMiles(new LocationCoordinates { Latitude = 45.2, Longitude = -94.1 }), new LocationCoordinates { Latitude = 45.2, Longitude = -94.1 }.GetDistanceMiles(from), 6);
    }
}
