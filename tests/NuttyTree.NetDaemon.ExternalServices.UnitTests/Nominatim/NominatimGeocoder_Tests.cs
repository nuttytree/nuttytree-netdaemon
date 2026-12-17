#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NuttyTree.NetDaemon.ExternalServices.Nominatim;
using NuttyTree.NetDaemon.Infrastructure.HomeAssistant.Models;
using NuttyTree.NetDaemon.Infrastructure.RateLimiting;
using Xunit;

namespace NuttyTree.NetDaemon.ExternalServices.UnitTests.Nominatim;

public class NominatimGeocoder_Tests
{
    private const string Address = "Massage Envy, 4754 County Rd 101 Ste E4, Minnetonka, MN 55345, USA";

    private static readonly LocationCoordinates Home = new() { Latitude = 44.867, Longitude = -93.509 };

    private readonly Mock<INominatimApi> api = new();

    private readonly NominatimGeocoder geocoder;

    public NominatimGeocoder_Tests()
    {
        geocoder = new NominatimGeocoder(api.Object, new Mock<IRateLimiter<NominatimGeocoder>>().Object, NullLogger<NominatimGeocoder>.Instance);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GetAddressLocationFromAddressAsync_NoAddress_ReturnsNullWithoutSearching(string? address)
    {
        Assert.Null(await geocoder.GetAddressLocationFromAddressAsync(address, Home));

        api.Verify(a => a.SearchAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetAddressLocationFromAddressAsync_PlaceFound_ReturnsItsNameAndCoordinates()
    {
        api.Setup(a => a.SearchAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new NominatimPlace { Latitude = "44.93", Longitude = "-93.47", Name = "Massage Envy", DisplayName = "Massage Envy, Minnetonka" }]);

        var location = await geocoder.GetAddressLocationFromAddressAsync(Address, Home);

        Assert.NotNull(location);
        Assert.Equal("Massage Envy", location.Name);
        Assert.Equal(44.93, location.Location.Latitude);
        Assert.Equal(-93.47, location.Location.Longitude);
    }

    [Fact]
    public async Task GetAddressLocationFromAddressAsync_FirstQueryFindsNothing_TriesTheNextQuery()
    {
        var queries = NominatimSearch.GetQueries(Address);
        api.Setup(a => a.SearchAsync(queries[0].Text, It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        api.Setup(a => a.SearchAsync(queries[1].Text, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new NominatimPlace { Latitude = "44.93", Longitude = "-93.47", DisplayName = "Found it" }]);

        var location = await geocoder.GetAddressLocationFromAddressAsync(Address, Home);

        Assert.Equal("Found it", location?.Name);
    }

    [Fact]
    public async Task GetAddressLocationFromAddressAsync_NothingFound_ReturnsNull()
    {
        api.Setup(a => a.SearchAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<NominatimPlace>());

        Assert.Null(await geocoder.GetAddressLocationFromAddressAsync(Address, Home));
    }

    [Fact]
    public async Task GetAddressLocationFromAddressAsync_PlaceFarFromTheSearchLocation_IsIgnored()
    {
        api.Setup(a => a.SearchAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new NominatimPlace { Latitude = "34.0", Longitude = "-118.2", DisplayName = "Los Angeles" }]);

        Assert.Null(await geocoder.GetAddressLocationFromAddressAsync(Address, Home));
    }

    [Fact]
    public async Task GetAddressLocationFromAddressAsync_SearchFails_ReturnsNullInsteadOfThrowing()
    {
        api.Setup(a => a.SearchAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        Assert.Null(await geocoder.GetAddressLocationFromAddressAsync(Address, Home));
    }

    [Fact]
    public async Task GetAddressLocationFromAddressAsync_NearLocation_IsSentAsAViewbox()
    {
        string? viewbox = null;
        api.Setup(a => a.SearchAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Callback<string, string?, CancellationToken>((_, v, _) => viewbox ??= v)
            .ReturnsAsync([]);

        await geocoder.GetAddressLocationFromAddressAsync(Address, Home);

        Assert.Equal("-94.509000,45.867000,-92.509000,43.867000", viewbox);
    }
}
