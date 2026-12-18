#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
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

    private readonly IDistributedCache cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));

    private readonly NominatimGeocoder geocoder;

    public NominatimGeocoder_Tests()
    {
        geocoder = CreateGeocoder(cache);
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

    [Fact]
    public async Task GetAddressLocationFromAddressAsync_SecondLookup_IsAnsweredFromTheCache()
    {
        api.Setup(a => a.SearchAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new NominatimPlace { Latitude = "44.93", Longitude = "-93.47", Name = "Massage Envy" }]);

        var first = await geocoder.GetAddressLocationFromAddressAsync(Address, Home);
        var second = await geocoder.GetAddressLocationFromAddressAsync(Address, Home);

        api.Verify(a => a.SearchAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal("Massage Envy", second?.Name);
        Assert.Equal(first?.Location, second?.Location);
    }

    [Fact]
    public async Task GetAddressLocationFromAddressAsync_AddressDiffersInCaseOrWhitespace_UsesTheSameCacheEntry()
    {
        api.Setup(a => a.SearchAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new NominatimPlace { Latitude = "44.93", Longitude = "-93.47", Name = "Massage Envy" }]);

        await geocoder.GetAddressLocationFromAddressAsync(Address, Home);
        var second = await geocoder.GetAddressLocationFromAddressAsync("  massage envy,   4754 COUNTY RD 101 ste e4,\nMinnetonka, MN 55345, USA ", Home);

        api.Verify(a => a.SearchAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal("Massage Envy", second?.Name);
    }

    [Fact]
    public async Task GetAddressLocationFromAddressAsync_LocationFound_IsCachedForAMonthThatStartsOverWhenItIsRead()
    {
        var cacheMock = new Mock<IDistributedCache>();
        DistributedCacheEntryOptions? options = null;
        string? key = null;
        byte[]? value = null;
        cacheMock.Setup(c => c.SetAsync(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<DistributedCacheEntryOptions>(), It.IsAny<CancellationToken>()))
            .Callback<string, byte[], DistributedCacheEntryOptions, CancellationToken>((k, v, o, _) => (key, value, options) = (k, v, o))
            .Returns(Task.CompletedTask);
        api.Setup(a => a.SearchAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new NominatimPlace { Latitude = "44.93", Longitude = "-93.47", Name = "Massage Envy" }]);

        await CreateGeocoder(cacheMock.Object).GetAddressLocationFromAddressAsync(Address, Home);

        // A sliding expiration is pushed out again each time the entry is read, an absolute one is not
        Assert.Equal(TimeSpan.FromDays(30), options?.SlidingExpiration);
        Assert.Null(options?.AbsoluteExpiration);
        Assert.Null(options?.AbsoluteExpirationRelativeToNow);
        Assert.Equal(NominatimGeocoder.GetCacheKey(Address), key);
        var cached = JsonSerializer.Deserialize<AddressLocation>(value!);
        Assert.Equal(44.93, cached?.Location.Latitude);
        Assert.Equal("Massage Envy", cached?.Name);
    }

    [Fact]
    public async Task GetAddressLocationFromAddressAsync_NothingFound_IsNotCached()
    {
        var cacheMock = new Mock<IDistributedCache>();
        api.Setup(a => a.SearchAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<NominatimPlace>());

        await CreateGeocoder(cacheMock.Object).GetAddressLocationFromAddressAsync(Address, Home);

        cacheMock.Verify(c => c.SetAsync(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<DistributedCacheEntryOptions>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetAddressLocationFromAddressAsync_CacheFails_StillLooksTheAddressUp()
    {
        var cacheMock = new Mock<IDistributedCache>();
        cacheMock.Setup(c => c.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("cache down"));
        cacheMock.Setup(c => c.SetAsync(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<DistributedCacheEntryOptions>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("cache down"));
        api.Setup(a => a.SearchAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new NominatimPlace { Latitude = "44.93", Longitude = "-93.47", Name = "Massage Envy" }]);

        var location = await CreateGeocoder(cacheMock.Object).GetAddressLocationFromAddressAsync(Address, Home);

        Assert.Equal("Massage Envy", location?.Name);
    }

    [Fact]
    public async Task GetAddressLocationFromAddressAsync_CachedValueIsNotAnAddressLocation_StillLooksTheAddressUp()
    {
        await cache.SetAsync(NominatimGeocoder.GetCacheKey(Address), [1, 2, 3], TestContext.Current.CancellationToken);
        api.Setup(a => a.SearchAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new NominatimPlace { Latitude = "44.93", Longitude = "-93.47", Name = "Massage Envy" }]);

        var location = await geocoder.GetAddressLocationFromAddressAsync(Address, Home);

        Assert.Equal("Massage Envy", location?.Name);
    }

    private NominatimGeocoder CreateGeocoder(IDistributedCache distributedCache)
        => new(api.Object, new Mock<IRateLimiter<NominatimGeocoder>>().Object, distributedCache, NullLogger<NominatimGeocoder>.Instance);
}
