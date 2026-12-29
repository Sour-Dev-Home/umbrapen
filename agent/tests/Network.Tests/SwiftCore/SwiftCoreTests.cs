using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Network.Tests.SwiftCore;

/// <summary>
/// The iPad app's Swift core against this agent (docs/native-app-plan.md, step 4). Only what neither side can show with
/// a stand-in for the other; the rules themselves have their own tests on each side.
/// Explicit, because it needs the Swift program: <c>bash scripts/check.sh swift</c> builds and starts it.
/// </summary>
public sealed partial class SwiftCoreTests(CoreProcess core) : IClassFixture<CoreProcess>
{
    // The iPad's surface has the monitor's shape, so a quarter of one is a quarter of the other.
    private static readonly (int X, int Y, uint Pressure)[] WholeStroke =
        [(480, 270, 1024), (960, 540, 1024), (1440, 810, 1024)];

    [Fact(Explicit = true)]
    public async Task It_pairs_with_a_releases_code_and_draws()
    {
        using var both = await CoreAndAgent.StartAsync(core);
        await both.PairAsync(ofRelease: true);
        Assert.Single(both.KeyIdsOnPC);

        await DrawStrokeAsync(both);
        Assert.Equal(WholeStroke, Assert.Single(both.Pen.Strokes));
    }

    [Theory(Explicit = true)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task It_pairs_draws_comes_back_without_a_code_and_is_removed(bool losesSilently)
    {
        using var both = await CoreAndAgent.StartAsync(core);
        await both.PairAsync();
        var keyId = Assert.Single(both.KeyIdsOnPC);
        Assert.Equal($"{keyId} none", await both.StoredAsync());

        await DrawStrokeAsync(both);
        Assert.Equal(WholeStroke, Assert.Single(both.Pen.Strokes));
        await both.PassAsync(300);
        Assert.True(both.Pen.IsLifted);

        // In the middle of a stroke.
        Assert.True(await both.DrawAsync(PenPhase.Down, 0.25, 0.25));
        Assert.True(await both.DrawAsync(PenPhase.Move, 0.5, 0.5));
        Assert.False(both.Pen.IsLifted);
        both.Statuses.Clear();
        await both.LoseConnectionAsync(losesSilently);
        await both.PassAsync(300);
        Assert.True(both.Pen.IsLifted);
        Assert.Equal(WholeStroke[..2], both.Pen.Strokes[1]);

        await both.PassUntilAsync(() => both.Status == "connected", 5_000);
        Assert.Contains("lost", both.Statuses);
        Assert.DoesNotContain("waitingForApproval", both.Statuses);
        Assert.Equal(keyId, both.Tried[^1]);
        await DrawStrokeAsync(both);
        Assert.Equal(3, both.Pen.Strokes.Count);
        Assert.Equal(WholeStroke, both.Pen.Strokes[2]);

        Assert.True(await both.DrawAsync(PenPhase.Down, 0.25, 0.25));
        Assert.Equal(0, both.ClosesFromPC);
        both.Statuses.Clear();
        both.World.Devices.RemoveAt(1);
        both.Server.Remove(Convert.FromHexString(keyId));
        Assert.True(both.Pen.IsLifted);
        await both.PassAsync(50);
        // The goodbye, and right behind it the close, which must not make it "lost".
        Assert.Equal(1, both.ClosesFromPC);
        Assert.Equal(["removed"], both.Statuses);
        Assert.Equal("none none", await both.StoredAsync());
        var tried = both.Tried.Count;
        await both.TellAsync("connect");
        await both.PassAsync(5_000);
        Assert.Equal("notPaired", both.Status);
        Assert.Equal(tried, both.Tried.Count);
        Assert.Equal(4, both.Pen.Strokes.Count);
    }

    [Fact(Explicit = true)]
    public async Task An_app_with_its_own_feel_is_told_no_curve_and_hovers_without_pressure()
    {
        using var both = await CoreAndAgent.StartAsync(core);
        await both.PairAsync();
        Assert.Empty(both.Curves);
        Assert.True(await both.DrawAsync(PenPhase.Down, 0.25, 0.25, 0.1));
        Assert.True(await both.DrawAsync(PenPhase.Up, 0.25, 0.25, 0));
        // Without its own feel the pressure arrives as it is: a light touch draws.
        Assert.Equal([(480, 270, 102u)], Assert.Single(both.Pen.Strokes));
        both.Pen.Strokes.Clear();

        await both.TellAsync("stop");
        both.Statuses.Clear();
        await both.TellAsync("relaunchWithOwnFeel");
        await both.TellAsync("connect");
        await both.PassUntilAsync(() => both.Status == "connected", 5_000);

        Assert.Empty(both.Curves);
        Assert.True(await both.DrawAsync(PenPhase.Down, 0.25, 0.25, 0));
        Assert.Empty(both.Pen.Strokes);
        Assert.False(both.Pen.IsLifted);
        Assert.True(await both.DrawAsync(PenPhase.Move, 0.5, 0.5, 1 / 8192.0));
        Assert.True(await both.DrawAsync(PenPhase.Move, 0.75, 0.75, 0.5));
        Assert.True(await both.DrawAsync(PenPhase.Up, 0.75, 0.75, 0));
        Assert.Equal([(960, 540, 1u), (1440, 810, 512u)], Assert.Single(both.Pen.Strokes));
    }

    [Fact(Explicit = true)]
    public async Task It_draws_on_the_view_that_the_PC_shows_and_not_on_an_old_one()
    {
        using var both = await CoreAndAgent.StartAsync(core);
        await both.PairAsync();
        Assert.Equal("1 0 0", both.View);
        Assert.Equal("wanted true", (await both.TellAsync("want 0.5 0.5 0.5")).Single());
        Assert.Equal("2 960 540", both.View);
        Assert.True(await both.DrawAsync(PenPhase.Down, 0.5, 0.5));
        Assert.True(await both.DrawAsync(PenPhase.Up, 0.5, 0.5, 0));
        Assert.Equal([(1440, 810, 1024u)], Assert.Single(both.Pen.Strokes));

        // The PC has moved the view, and the iPad doesn't know it yet.
        both.HoldsFromPC = true;
        await both.TellAsync("want 0 0 0.5");
        Assert.Equal("2 960 540", both.View);
        Assert.True(await both.DrawAsync(PenPhase.Down, 0.5, 0.5));
        Assert.True(await both.DrawAsync(PenPhase.Up, 0.5, 0.5, 0));
        Assert.Single(both.Pen.Strokes);
        await both.ReleaseAsync();
        Assert.Equal("3 0 0", both.View);
        Assert.True(await both.DrawAsync(PenPhase.Down, 0.5, 0.5));
        Assert.Equal([(480, 270, 1024u)], both.Pen.Strokes[1]);
        await both.PassAsync(300);
        Assert.True(both.Pen.IsLifted);
        Assert.Equal(2, both.Pen.Strokes.Count);
    }

    [Fact(Explicit = true)]
    public async Task A_paused_PC_lifts_the_pen_and_takes_the_iPad_back_after_it()
    {
        using var both = await CoreAndAgent.StartAsync(core);
        await both.PairAsync();
        Assert.True(await both.DrawAsync(PenPhase.Down, 0.25, 0.25));
        await both.PauseAsync();
        Assert.True(both.Pen.IsLifted);
        Assert.Equal("paused", both.Status);
        await both.PassAsync(12_000);
        Assert.Equal("paused", both.Status);
        Assert.False(await both.DrawAsync(PenPhase.Down, 0.25, 0.25));

        both.Statuses.Clear();
        both.Server.Resume();
        await both.PassUntilAsync(() => both.Status == "connected", 3_000);
        Assert.DoesNotContain("waitingForApproval", both.Statuses);
        Assert.Single(both.Pen.Strokes);
        await DrawStrokeAsync(both);
        Assert.Equal(WholeStroke, both.Pen.Strokes[1]);
    }

    /// <summary>The user says no, or the PC can't save the device after the iPad stored its key.</summary>
    [Theory(Explicit = true)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_refused_pairing_leaves_the_earlier_one(bool isAllowed)
    {
        using var both = await CoreAndAgent.StartAsync(core);
        await both.PairAsync();
        var earlier = both.KeyIdsOnPC.Single();
        await both.ScanAsync();
        both.World.StorageFails = true;
        both.Answer(isAllowed);
        await both.PassUntilAsync(() => both.Status == "refused", 1_000);
        Assert.Equal($"{earlier} none", await both.StoredAsync());

        await both.TellAsync("connect");
        await both.PassUntilAsync(() => both.Status == "connected", 1_000);
        Assert.Equal(earlier, both.Tried[^1]);
        Assert.Equal([earlier], both.KeyIdsOnPC);
        await DrawStrokeAsync(both);
        Assert.Equal(WholeStroke, Assert.Single(both.Pen.Strokes));
    }

    [Fact(Explicit = true)]
    public async Task Pairing_again_replaces_the_earlier_pairing_on_the_iPad()
    {
        using var both = await CoreAndAgent.StartAsync(core);
        await both.PairAsync();
        await both.PairAsync();
        // The PC keeps both until its user removes the old one (spec-v0 §5).
        Assert.Equal(2, both.KeyIdsOnPC.Count);
        Assert.Equal($"{both.KeyIdsOnPC[1]} none", await both.StoredAsync());
        Assert.Equal(both.KeyIdsOnPC[1], both.Tried[^1]);
        await DrawStrokeAsync(both);
        Assert.Equal(WholeStroke, Assert.Single(both.Pen.Strokes));
    }

    /// <summary>The PC never saved the new key, so the iPad finds the earlier one, and drops the new one the second time.</summary>
    [Fact(Explicit = true)]
    public async Task A_new_key_that_the_PC_never_saved_gives_way_to_the_earlier_one()
    {
        using var both = await CoreAndAgent.StartAsync(core);
        await both.PairAsync();
        var earlier = both.KeyIdsOnPC.Single();
        var unproven = await BreakOffPairingAsync(both, isSaved: false);
        Assert.Equal([earlier], both.KeyIdsOnPC);

        foreach (var left in new[] { unproven, "none" })
        {
            // The app was killed, and is opened again.
            both.Statuses.Clear();
            await both.TellAsync("relaunch");
            await both.TellAsync("connect");
            await both.PassUntilAsync(() => both.Status == "connected", 10_000);
            Assert.Equal([unproven, earlier], both.Tried[^2..]);
            Assert.Equal($"{earlier} {left}", await both.StoredAsync());
            await both.TellAsync("stop");
        }
    }

    /// <summary>The PC saved the new key, but the iPad never heard so. A paused PC answers neither key.</summary>
    [Fact(Explicit = true)]
    public async Task A_long_pause_never_costs_a_new_key_that_the_PC_saved()
    {
        using var both = await CoreAndAgent.StartAsync(core);
        await both.PairAsync();
        var earlier = both.KeyIdsOnPC.Single();
        var unproven = await BreakOffPairingAsync(both, isSaved: true);
        Assert.Equal([earlier, unproven], both.KeyIdsOnPC);

        both.Server.Pause();
        var before = both.Tried.Count;
        await both.PassUntilAsync(() => both.Tried.Count == before + 4, 60_000);
        Assert.Equal([unproven, earlier, unproven, earlier], both.Tried[before..]);
        both.Server.Resume();
        await both.PassUntilAsync(() => both.Status == "connected", 3_000);
        Assert.Equal(earlier, both.Tried[^1]);
        Assert.Equal($"{earlier} {unproven}", await both.StoredAsync());

        // Its next start settles it. The PC still has the session of the earlier key for 3 s, and takes the new key for
        // another device until then.
        await both.TellAsync("relaunch");
        await both.TellAsync("connect");
        await both.PassUntilAsync(() => both.Tried[^1] == unproven && both.Status == "connected", 5_000);
        Assert.Equal($"{unproven} none", await both.StoredAsync());
    }

    private static async Task DrawStrokeAsync(CoreAndAgent both)
    {
        Assert.True(await both.DrawAsync(PenPhase.Down, 0.25, 0.25));
        await both.PassAsync(50);
        Assert.True(await both.DrawAsync(PenPhase.Move, 0.5, 0.5));
        await both.PassAsync(50);
        Assert.True(await both.DrawAsync(PenPhase.Move, 0.75, 0.75));
        Assert.True(await both.DrawAsync(PenPhase.Up, 0.75, 0.75, 0));
    }

    /// <summary>
    /// Pairs again until the iPad has stored its key, and then loses the connection. The PC has saved the device only if
    /// it got the iPad's answer.
    /// </summary>
    /// <returns>The new key's id.</returns>
    private static async Task<string> BreakOffPairingAsync(CoreAndAgent both, bool isSaved)
    {
        await both.ScanAsync();
        both.HoldsFromPC = true;
        both.LosesFromIPad = !isSaved;
        both.Answer(allow: true);
        await both.PassAsync(50);
        string stored;
        while ((stored = await both.StoredAsync()).EndsWith("none", StringComparison.Ordinal))
            await both.ReleaseOneAsync();
        await both.LoseConnectionAsync(silently: false);
        // The PC notices after 3 s without a packet. Until then its question of the pairing keeps the pen away.
        both.HoldsFromPC = both.LosesFromIPad = false;
        return stored.Split(' ')[1];
    }
}
