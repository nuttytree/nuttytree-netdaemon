using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using NuttyTree.NetDaemon.Infrastructure.Scheduler;
using Xunit;
using TaskScheduler = NuttyTree.NetDaemon.Infrastructure.Scheduler.TaskScheduler;

namespace NuttyTree.NetDaemon.Infrastructure.UnitTests.Scheduler;

public class TaskScheduler_Tests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly TaskScheduler scheduler = new(NullLogger<TaskScheduler>.Instance);

    [Fact]
    public async Task CreatePeriodicTask_RunsRepeatedly()
    {
        var runs = 0;
        var thirdRun = new TaskCompletionSource();

        using var task = scheduler.CreatePeriodicTask(
            TimeSpan.FromMilliseconds(100),
            _ =>
            {
                if (Interlocked.Increment(ref runs) == 3)
                {
                    thirdRun.TrySetResult();
                }

                return Task.CompletedTask;
            });

        await thirdRun.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CreateSelfSchedulingTask_ActionThrows_RetriesAfterTheRetryInterval()
    {
        var runs = 0;
        var secondRun = new TaskCompletionSource();

        using var task = scheduler.CreateSelfSchedulingTask(
            (Func<CancellationToken, Task<TimeSpan>>)(_ =>
            {
                if (Interlocked.Increment(ref runs) == 2)
                {
                    secondRun.TrySetResult();
                }

                throw new InvalidOperationException("boom");
            }),
            TimeSpan.FromMilliseconds(100));

        await secondRun.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CreateSelfSchedulingTask_DateTimeAction_RunsAgain()
    {
        var runs = 0;
        var secondRun = new TaskCompletionSource();

        using var task = scheduler.CreateSelfSchedulingTask(
            (Func<CancellationToken, Task<DateTime>>)(_ =>
            {
                if (Interlocked.Increment(ref runs) == 2)
                {
                    secondRun.TrySetResult();
                }

                return Task.FromResult(DateTime.UtcNow.AddMilliseconds(100));
            }),
            TimeSpan.FromMinutes(1));

        await secondRun.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Trigger_RunsTheTaskBeforeTheScheduledTime()
    {
        var runs = 0;
        var firstRun = new TaskCompletionSource();
        var secondRun = new TaskCompletionSource();

        using var task = scheduler.CreateTriggerableSelfSchedulingTask(
            (Func<CancellationToken, Task<TimeSpan>>)(_ =>
            {
                (Interlocked.Increment(ref runs) == 1 ? firstRun : secondRun).TrySetResult();
                return Task.FromResult(TimeSpan.FromHours(1));
            }),
            TimeSpan.FromHours(1));
        await firstRun.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        // The task may not be waiting yet when the first run completes, so keep triggering until it runs again
        using var timeout = new CancellationTokenSource(Timeout);
        while (!secondRun.Task.IsCompleted)
        {
            task.Trigger();
            await Task.Delay(50, timeout.Token);
        }

        Assert.True(runs >= 2);
    }

    [Fact]
    public async Task Dispose_StopsTheTask_AndCancelsTheRunningAction()
    {
        var started = new TaskCompletionSource<CancellationToken>();
        var runs = 0;
        var task = scheduler.CreatePeriodicTask(
            TimeSpan.FromMilliseconds(100),
            async c =>
            {
                Interlocked.Increment(ref runs);
                started.TrySetResult(c);
                await Task.Delay(Timeout, c);
            });
        var token = await started.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        task.Dispose();

        Assert.True(token.IsCancellationRequested);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Equal(1, runs);
    }
}
