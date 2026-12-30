using Umbrapen.Core.Pen;
using Umbrapen.Platform;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>What the server's tick learns of the monitor, without waiting for Windows. The monitors are made up.</summary>
public sealed class MonitorReadingsTests
{
    private const long Ms = World.Ms;

    private static readonly MonitorPlace Place = new("one", new PenRegion(0, 0, 1920, 1080), 0);

    private readonly World _world = new();

    [Fact]
    public void The_newest_reading_counts_for_a_second()
    {
        var readings = new MonitorReadings(() => Place, _world);
        Assert.Null(readings.Newest);

        readings.Read();

        Assert.Equal(Place, readings.Newest);
        _world.NowMicros += 1_000 * Ms;
        Assert.Equal(Place, readings.Newest);
        _world.NowMicros += 1;
        Assert.Null(readings.Newest);
    }

    [Fact]
    public void A_reading_that_takes_long_is_as_old_as_its_beginning_and_holds_nobody_up()
    {
        MonitorReadings readings = null!;
        var isSlow = false;
        readings = new MonitorReadings(
            () =>
            {
                if (isSlow)
                {
                    // Whoever asks meanwhile gets the reading before, until that is too old.
                    Assert.Equal(Place, readings.Newest);
                    _world.NowMicros += 1_001 * Ms;
                    Assert.Null(readings.Newest);
                }

                return Place;
            },
            _world);
        readings.Read();
        isSlow = true;

        readings.Read();

        Assert.Null(readings.Newest);
    }

    [Fact]
    public void A_reading_during_which_the_corner_of_all_monitors_moved_says_nothing()
    {
        var corners = new Queue<(int, int)>([(0, 0), (-1920, 0)]);

        // The size of this PC's own monitor, never what it shows.
        Assert.Null(MainMonitor.Read(corners.Dequeue));

        Assert.Empty(corners);
        Assert.NotNull(MainMonitor.Read(() => (-1920, 0)));
    }
}
