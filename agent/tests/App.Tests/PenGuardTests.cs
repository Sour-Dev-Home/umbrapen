using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>When a click may be the iPad's pen (ADR 0015).</summary>
public sealed class PenGuardTests
{
    private const long Second = 1_000 * World.Ms;

    [Fact]
    public void A_click_that_waited_while_the_window_was_busy_counts_as_made_back_then()
    {
        var world = new World();
        var fromUs = world.NowMicros;
        var guard = new PenGuard(world, () => fromUs + Second);
        world.NowMicros += 5 * Second;
        guard.WasBusy(fromUs);

        Assert.True(guard.IsPenInUse());
        // A short time afterwards doesn't make it forget the long one.
        guard.WasBusy(world.NowMicros);
        Assert.True(guard.IsPenInUse());
        world.NowMicros += 5 * Second;
        Assert.False(guard.IsPenInUse());
    }
}
