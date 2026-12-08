using System;
using System.Threading;
using System.Threading.Tasks;
using NuttyTree.NetDaemon.Infrastructure.RateLimiting;
using Xunit;

namespace NuttyTree.NetDaemon.Infrastructure.UnitTests.RateLimiting;

public class RateLimiter_Tests
{
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(300);

    [Fact]
    public async Task WaitAsync_FirstCall_CompletesImmediately()
    {
        using var limiter = new RateLimiter<RateLimiter_Tests>();

        await limiter.WaitAsync(Delay, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task WaitAsync_SecondCall_WaitsForTheDelay()
    {
        using var limiter = new RateLimiter<RateLimiter_Tests>();
        await limiter.WaitAsync(Delay, TestContext.Current.CancellationToken);
        var started = DateTime.UtcNow;

        await limiter.WaitAsync(Delay, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.True(DateTime.UtcNow - started >= Delay - TimeSpan.FromMilliseconds(50));
    }

    [Fact]
    public async Task WaitAsync_DifferentNames_DoNotBlockEachOther()
    {
        using var limiter = new RateLimiter<RateLimiter_Tests>();
        await limiter.WaitAsync("one", Delay, TestContext.Current.CancellationToken);

        await limiter.WaitAsync("two", Delay, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task WaitAsync_NoDelayGiven_UsesDefaultDelay()
    {
        using var limiter = new RateLimiter<RateLimiter_Tests> { DefaultDelayBetweenTasks = Delay };
        await limiter.WaitAsync(TestContext.Current.CancellationToken);

        var second = limiter.WaitAsync(TestContext.Current.CancellationToken);

        Assert.False(second.IsCompleted);
        await second.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task WaitAsync_Cancelled_Throws()
    {
        using var limiter = new RateLimiter<RateLimiter_Tests>();
        await limiter.WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => limiter.WaitAsync(TimeSpan.FromMinutes(1), cts.Token));
    }
}
