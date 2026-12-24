#if DEBUG
using Umbrapen.Core.Pen;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Network.Tests.SwiftCore;

/// <summary>The pen session's part in mirroring (ADR 0016). Only development builds of the agent have it.</summary>
public sealed partial class SwiftCoreTests
{
    [Fact(Explicit = true)]
    public async Task A_touch_ends_the_pause_of_mirroring()
    {
        using var both = await CoreAndAgent.StartAsync(core);
        await both.PairAsync();
        await both.AgreeToMirrorAsync();
        both.ShowPicture();
        // Longer steps than elsewhere, for ten minutes. The server takes up to a second for a sleep.
        await both.PassAsync(600_000, stepMs: 500);
        Assert.Equal(MirrorState.Paused, both.Server.MirrorState);

        Assert.Equal("signalled true", (await both.TellAsync("touch")).Single());
        Assert.Equal(MirrorState.Running, both.Server.MirrorState);
        Assert.Single(both.MirrorNotices);
    }

    [Theory(Explicit = true)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Mirroring_comes_back_without_a_question_after_a_drop_and_after_the_app_was_hidden(bool isHidden)
    {
        using var both = await CoreAndAgent.StartAsync(core);
        await both.PairAsync();
        await both.AgreeToMirrorAsync();
        var first = both.ShowPicture();
        await DrawStrokeAsync(both);
        Assert.Single(both.Pen.Strokes);

        if (isHidden)
        {
            await both.TellAsync("suspend");
            await both.PassAsync(40_000);
            Assert.Equal(MirrorState.Away, both.Server.MirrorState);
            await both.TellAsync("connect");
        }
        else
        {
            await both.LoseConnectionAsync(silently: true);
        }

        await both.PassUntilAsync(() => both.MirrorNotices.Count == 3, 10_000);
        Assert.Equal("lost", both.MirrorNotices[1]);
        Assert.False(both.Server.IsAskingToMirror);
        // The pen waits for the picture.
        await DrawStrokeAsync(both);
        Assert.Single(both.Pen.Strokes);
        Assert.NotEqual(first, both.ShowPicture());
        await DrawStrokeAsync(both);
        Assert.Equal(WholeStroke, both.Pen.Strokes[1]);
    }

    [Fact(Explicit = true)]
    public async Task Leaving_with_a_goodbye_ends_mirroring_for_good()
    {
        using var both = await CoreAndAgent.StartAsync(core);
        await both.PairAsync();
        await both.AgreeToMirrorAsync();
        both.ShowPicture();

        await both.TellAsync("stop");
        await both.PassAsync(50);
        Assert.False(both.Server.IsMirroring);
        Assert.Equal("ended", both.MirrorNotices[^1]);
        await ExpectNoOfferAsync(both);
    }

    [Fact(Explicit = true)]
    public async Task A_stop_while_the_app_has_no_connection_ends_mirroring_with_the_next_one()
    {
        using var both = await CoreAndAgent.StartAsync(core);
        await both.PairAsync();
        await both.AgreeToMirrorAsync();
        both.ShowPicture();
        await both.TellAsync("suspend");
        await both.PassAsync(5_000);
        Assert.Equal("signalled false", (await both.TellAsync("stopMirroring")).Single());
        Assert.Equal(MirrorState.Away, both.Server.MirrorState);

        await ExpectNoOfferAsync(both);
        Assert.False(both.Server.IsMirroring);
    }

    /// <summary>The app comes back. The pen draws at once, because it waits for no picture.</summary>
    private static async Task ExpectNoOfferAsync(CoreAndAgent both)
    {
        var told = both.MirrorNotices.Count;
        both.Statuses.Clear();
        await both.TellAsync("connect");
        await both.PassUntilAsync(() => both.Status == "connected", 5_000);
        await both.PassAsync(3_000);
        Assert.Equal(told, both.MirrorNotices.Count);
        await DrawStrokeAsync(both);
        Assert.Equal(WholeStroke, both.Pen.Strokes[^1]);
    }
}
#endif
