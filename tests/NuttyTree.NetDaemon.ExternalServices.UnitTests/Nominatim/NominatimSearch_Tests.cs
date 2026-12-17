using System.Linq;
using NuttyTree.NetDaemon.ExternalServices.Nominatim;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;
using Xunit;

namespace NuttyTree.NetDaemon.ExternalServices.UnitTests.Nominatim;

public class NominatimSearch_Tests
{
    private static readonly LocationCoordinates Home = new() { Latitude = 44.867, Longitude = -93.509 };

    [Fact]
    public void GetQueries_MultiLineAddress_SearchesStateAndZipBeforeFullAddress()
    {
        var queries = NominatimSearch.GetQueries("2343 166th St E\nFaribault, MN 55021\nUSA");

        Assert.Equal(
            ["2343 166th St E, MN 55021", "2343 166th St E, Faribault, MN 55021, USA"],
            queries.Select(q => q.Text));
        Assert.Equal("55021", queries[0].ExpectedZip);
        Assert.Null(queries[1].ExpectedZip);
    }

    [Fact]
    public void GetQueries_RoadAbbreviation_AddsExpandedVariantAfterTheOriginal()
    {
        var queries = NominatimSearch.GetQueries("4754 County Rd 101, Minnetonka, MN 55345, USA");

        Assert.Equal(
            ["4754 County Rd 101, MN 55345", "4754 County Road 101, MN 55345", "4754 County Rd 101, Minnetonka, MN 55345, USA"],
            queries.Select(q => q.Text));
        Assert.Equal("55345", queries[1].ExpectedZip);
    }

    [Fact]
    public void GetQueries_PlaceNameBeforeStreet_DropsPlaceNameAndCityFromFirstQuery()
    {
        var queries = NominatimSearch.GetQueries("Caribou Coffee, 970 Prairie Center Dr, Eden Prairie, MN 55344, USA");

        Assert.Equal(
            [
                "970 Prairie Center Dr, MN 55344",
                "Caribou Coffee, 970 Prairie Center Dr, Eden Prairie, MN 55344, USA",
                "970 Prairie Center Dr, Eden Prairie, MN 55344, USA",
            ],
            queries.Select(q => q.Text));
    }

    [Fact]
    public void GetQueries_NoZip_UsesOnlyTheFullAddress()
    {
        var queries = NominatimSearch.GetQueries("123 Main St, Minneapolis, MN");

        Assert.Equal(["123 Main St, Minneapolis, MN"], queries.Select(q => q.Text));
        Assert.All(queries, q => Assert.Null(q.ExpectedZip));
    }

    [Fact]
    public void GetQueries_StreetNumberIsFiveDigits_DoesNotTreatItAsZip()
    {
        var queries = NominatimSearch.GetQueries("16634 Hiawatha Pioneer Trail, Faribault, MN 55021");

        Assert.Equal("55021", queries[0].ExpectedZip);
        Assert.Equal("16634 Hiawatha Pioneer Trail, MN 55021", queries[0].Text);
    }

    [Fact]
    public void GetQueries_PlaceNameOnly_UsesTheFullText()
    {
        var queries = NominatimSearch.GetQueries("Mall of America");

        Assert.Equal(["Mall of America"], queries.Select(q => q.Text));
    }

    [Fact]
    public void IsAcceptable_PostcodeDoesNotMatchExpectedZip_IsRejected()
    {
        var query = new NominatimQuery("4754 County Rd 101, MN 55345", "55345");

        Assert.False(NominatimSearch.IsAcceptable(query, PlaceWithPostcode("34652"), Home, new LocationCoordinates { Latitude = 44.9, Longitude = -93.5 }));
    }

    [Fact]
    public void IsAcceptable_PostcodeMatchesExpectedZip_IsAccepted()
    {
        var query = new NominatimQuery("2343 166th St E, MN 55021", "55021");

        Assert.True(NominatimSearch.IsAcceptable(query, PlaceWithPostcode("55021"), Home, new LocationCoordinates { Latitude = 44.35, Longitude = -93.25 }));
    }

    [Fact]
    public void IsAcceptable_PlaceIsFarFromSearchLocation_IsRejected()
    {
        var query = new NominatimQuery("4754 County Rd 101, Minnetonka, MN 55345, USA", null);

        Assert.False(NominatimSearch.IsAcceptable(query, PlaceWithPostcode(null), Home, new LocationCoordinates { Latitude = 28.2, Longitude = -82.7 }));
    }

    [Fact]
    public void IsAcceptable_NoPostcodeAndNoSearchLocation_IsAccepted()
    {
        var query = new NominatimQuery("2343 166th St E, MN 55021", "55021");

        Assert.True(NominatimSearch.IsAcceptable(query, PlaceWithPostcode(null), null, new LocationCoordinates { Latitude = 44.35, Longitude = -93.25 }));
    }

    private static NominatimPlace PlaceWithPostcode(string postcode)
        => new() { Address = postcode == null ? null : new NominatimAddress { Postcode = postcode } };
}
