using System.Diagnostics;

namespace Umbrapen.Platform.Tests;

/// <summary>
/// The limits are loose, because a CI machine can be slow. <c>PenTest timer</c> measures how steady the timer is.
/// </summary>
public class TimingTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    [Fact]
    public void The_clock_counts_microseconds()
    {
        var clock = new SystemClock();

        var around = Stopwatch.StartNew();
        var before = clock.NowMicros;
        Thread.Sleep(50);
        var passed = clock.NowMicros - before;

        Assert.InRange(passed, 40_000, (long)around.Elapsed.TotalMicroseconds + 1);
    }

    [Fact]
    public void The_action_is_called_again_and_again()
    {
        using var calls = new CountdownEvent(20);
        using var timer = new RepeatingTimer("test", 5, () => Count(calls), _ => { });

        Assert.True(calls.Wait(Patience, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void The_action_is_not_called_faster_than_asked()
    {
        var clock = new SystemClock();
        using var calls = new CountdownEvent(10);
        var before = clock.NowMicros;
        using var timer = new RepeatingTimer("test", 20, () => Count(calls), _ => { });

        Assert.True(calls.Wait(Patience, TestContext.Current.CancellationToken));

        Assert.InRange(clock.NowMicros - before, 150_000, long.MaxValue);
    }

    [Fact]
    public void An_action_that_throws_is_reported_and_called_again()
    {
        using var calls = new CountdownEvent(3);
        var errors = 0;
        using (new RepeatingTimer(
            "test",
            5,
            () =>
            {
                Count(calls);
                throw new InvalidOperationException("broken");
            },
            _ => Interlocked.Increment(ref errors)))
        {
            Assert.True(calls.Wait(Patience, TestContext.Current.CancellationToken));
        }

        Assert.InRange(errors, 3, int.MaxValue);
    }

    [Fact]
    public void Dispose_waits_for_the_call_under_way_and_none_follows()
    {
        using var started = new ManualResetEventSlim();
        var calls = 0;
        var isInside = false;
        var timer = new RepeatingTimer(
            "test",
            5,
            () =>
            {
                Volatile.Write(ref isInside, true);
                calls++;
                started.Set();
                Thread.Sleep(100);
                Volatile.Write(ref isInside, false);
            },
            _ => { });
        Assert.True(started.Wait(Patience, TestContext.Current.CancellationToken));

        timer.Dispose();

        Assert.False(Volatile.Read(ref isInside));
        var after = Volatile.Read(ref calls);
        Thread.Sleep(50);
        Assert.Equal(after, Volatile.Read(ref calls));
    }

    [Fact]
    public void A_call_can_be_asked_for_between_two_turns()
    {
        var clock = new SystemClock();
        using var calls = new SemaphoreSlim(0);
        // Its own turns come far too late for this test.
        using var timer = new RepeatingTimer("test", 60_000, () => calls.Release(), _ => { });
        for (var i = 0; i < 3; i++)
        {
            var before = clock.NowMicros;
            timer.WakeAfter(16_000);

            Assert.True(calls.Wait(Patience, TestContext.Current.CancellationToken));
            Assert.InRange(clock.NowMicros - before, 15_000, long.MaxValue);
        }

        // Each wish is one call.
        Assert.False(calls.Wait(50, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void A_wish_after_the_end_does_nothing()
    {
        var timer = new RepeatingTimer("test", 60_000, () => { }, _ => { });
        timer.Dispose();

        timer.WakeAfter(0);
    }

    private static void Count(CountdownEvent calls)
    {
        if (!calls.IsSet)
            calls.Signal();
    }
}
