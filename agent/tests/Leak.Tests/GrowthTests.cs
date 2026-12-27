using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Xunit.Sdk;

namespace Umbrapen.Leak.Tests;

/// <summary>
/// The measure itself: what must fail it, and what may not. It warms up for 2 times <see cref="Few"/> repetitions, and
/// then a round is once and 4 times as many.
/// </summary>
public sealed class GrowthTests
{
    private const int Few = 40;

    // Far above what .NET itself takes and gives back in the meantime.
    private const int Limit = 10_000;

    // What an array takes beside its bytes.
    private const int Header = 24;

    private readonly List<byte[]> _kept = new(capacity: 27 * Few);

    [Fact]
    public void What_is_let_go_passes() => Assert.Null(Failure(_ => GC.KeepAlive(new byte[10 * Limit])));

    [Fact]
    public void A_slow_leak_just_over_the_limit_fails() =>
        AssertFails(Failure(_ => Keep(Limit * 11 / 10)));

    /// <summary>One that begins in the last part of the first round shows too, when it is large enough.</summary>
    [Theory]
    [InlineData(3 * Few, 12)]
    [InlineData(4 * Few, 16)]
    public void A_leak_that_begins_later_fails(int first, int tenthsOfTheLimit) =>
        AssertFails(Failure(number =>
        {
            if (number >= first)
                Keep(Limit * tenthsOfTheLimit / 10);
        }));

    /// <summary>
    /// A list that is full takes twice its room, and between two such moments the memory is level. Whatever its first
    /// room was, so wherever the rounds find it.
    /// </summary>
    [Theory]
    [InlineData(20)]
    [InlineData(23)]
    [InlineData(26)]
    [InlineData(29)]
    [InlineData(32)]
    [InlineData(35)]
    [InlineData(38)]
    public void A_list_that_doubles_now_and_then_fails(int room)
    {
        // 1.6 limits each, with nothing else that could show it.
        var list = new List<Large>(room);

        AssertFails(Failure(_ => list.Add(default)));

        Assert.Equal(27 * Few, list.Count);
    }

    /// <summary>Its room grows a little more than twice each time.</summary>
    [Fact]
    public void A_dictionary_that_grows_now_and_then_fails()
    {
        var all = new Dictionary<int, Large>(37);

        AssertFails(Failure(number => all.Add(number, default)));

        Assert.Equal(27 * Few, all.Count);
    }

    /// <summary>
    /// Twice what all repetitions together may leave, which comes once and stays, in either part of the first round.
    /// </summary>
    [Theory]
    [InlineData((2 * Few) + 5)]
    [InlineData((4 * Few) + 5)]
    public void One_jump_passes(int when)
    {
        Assert.Null(Failure(number =>
        {
            if (number == when)
                Keep(2 * 27 * Few * Limit);
        }));

        Assert.Single(_kept);
    }

    /// <summary>
    /// One jump in the first round and another in the third, with something level in between: the second one is never
    /// reached, because the test ends with the first round that shows nothing.
    /// </summary>
    [Fact]
    public void A_jump_in_the_third_round_is_never_reached()
    {
        Assert.Null(Failure(number =>
        {
            if (number is (2 * Few) + 5 or (13 * Few))
                Keep(2 * 27 * Few * Limit);
        }));

        Assert.Single(_kept);
    }

    [Fact]
    public void A_jump_does_not_hide_a_leak()
    {
        AssertFails(Failure(number =>
        {
            Keep(Limit * 11 / 10);
            if (number == (2 * Few) + 5)
                Keep(2 * 27 * Few * Limit);
        }));
    }

    /// <summary>Two jumps in a row aren't one that came late. They may be a list, so it must not pass.</summary>
    [Fact]
    public void A_jump_in_each_round_fails() =>
        AssertFails(Failure(number =>
        {
            if (number % (5 * Few) == (2 * Few) + 5)
                Keep(2 * 27 * Few * Limit);
        }));

    /// <summary>Memory outside .NET's heap, such as a picture's, also when some of it came at once before.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Memory_of_Windows_that_is_kept_fails(bool hasJump)
    {
        var kept = new List<nint>();
        try
        {
            AssertFails(
                Failure(
                    number =>
                    {
                        kept.Add(Marshal.AllocHGlobal(100_000));
                        if (hasJump && number == (2 * Few) + 5)
                            kept.Add(Marshal.AllocHGlobal(50_000_000));
                    },
                    nativeLimit: 50_000),
                "native bytes");
        }
        finally
        {
            kept.ForEach(Marshal.FreeHGlobal);
        }
    }

    /// <summary>One for every second repetition, also when many came at once before.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Handles_that_are_kept_fail(bool hasJump)
    {
        var kept = new List<ManualResetEvent>();

        var failure = Failure(number =>
        {
            for (var i = hasJump && number == (2 * Few) + 5 ? 1_000 : number % 2; i > 0; i--)
                kept.Add(new ManualResetEvent(false));
        });

        kept.ForEach(handle => handle.Dispose());
        AssertFails(failure, "handles");
    }

    /// <summary>
    /// Stricter than memory: one jump of handles isn't let through, because the program would keep them for good.
    /// </summary>
    [Fact]
    public void Many_handles_that_come_once_fail()
    {
        var kept = new List<ManualResetEvent>();

        var failure = Failure(number =>
        {
            for (var i = number == (2 * Few) + 5 ? 1_000 : 0; i > 0; i--)
                kept.Add(new ManualResetEvent(false));
        });

        kept.ForEach(handle => handle.Dispose());
        AssertFails(failure, "handles");
    }

    /// <summary>
    /// <see cref="GC.GetTotalMemory"/> can be up to a megabyte too low here. A first measurement like that looks as if as much came
    /// once and stayed.
    /// </summary>
    [Fact]
    public void Objects_count_in_full_while_some_are_pinned()
    {
        const int each = 1_000;
        const int count = 5_000;
        var before = Usage.Now().ManagedBytes;

        var kept = Enumerable.Range(0, count).Select(_ => new byte[each]).ToList();
        var pins = kept.Where((_, i) => i % 50 == 0).Select(one => GCHandle.Alloc(one, GCHandleType.Pinned)).ToList();
        var after = Usage.Now().ManagedBytes;
        pins.ForEach(pin => pin.Free());
        GC.KeepAlive(kept);

        Assert.InRange(after - before, count * each * 0.95, count * each * 1.1);
    }

    /// <summary><see cref="GC.GetTotalMemory"/> counts hundreds of kilobytes of it.</summary>
    [Fact]
    public void Rubbish_that_other_threads_make_meanwhile_does_not_count()
    {
        using var stop = new ManualResetEventSlim();
        var threads = Enumerable.Range(0, 32).Select(_ => new Thread(() =>
        {
            while (!stop.IsSet)
                GC.KeepAlive(new byte[200]);
        })
        { IsBackground = true }).ToList();
        var before = Usage.Now().ManagedBytes;
        threads.ForEach(thread => thread.Start());
        try
        {
            var most = Enumerable.Range(0, 5).Max(_ => Usage.Now().ManagedBytes) - before;
            Assert.InRange(most, -100_000, 100_000);
        }
        finally
        {
            stop.Set();
            threads.ForEach(thread => thread.Join());
        }
    }

    private static void AssertFails(string? failure, string what = "managed bytes") =>
        Assert.Contains($"Grows or falls with each repetition: {what}.", failure, StringComparison.Ordinal);

    private static string? Failure(Action<int> once, double nativeLimit = 1e9)
    {
        using var growth = new Growth(bytesEach: Limit, nativeBytesEach: nativeLimit);
        // Never more often: what comes when is counted from the start.
        return (Record.Exception(() => growth.AssertNone(Few, once, mostTimes: 1)) as XunitException)?.Message;
    }

    private void Keep(int bytes) => _kept.Add(new byte[bytes - Header]);

    [InlineArray(Limit * 16 / 10)]
    private struct Large
    {
        private byte _first;
    }
}
