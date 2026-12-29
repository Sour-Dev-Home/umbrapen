#if DEBUG
using Umbrapen.Core.Delay;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>What the figures say about a mirroring, which only a development build has.</summary>
public sealed partial class MirroringTests
{
    private readonly MirrorTimings _timings = new();

    partial void Measure() => _mirroring.Timings = _timings;

    [Fact]
    public void Only_pictures_are_timed_as_answered()
    {
        Bind();
        Assert.True(Send());
        Assert.True(_mirroring.TryReceive(Shown(1), _connection));
        Assert.Equal(0, _timings.CountOf(MirrorStage.Answered));

        // A keep-alive behind a picture, and a picture behind a keep-alive.
        Assert.True(SendPicture(_world.NowMicros));
        Assert.True(Send());
        Assert.True(_mirroring.TryReceive(Shown(2), _connection));
        Assert.True(SendPicture(_world.NowMicros));
        Assert.True(_mirroring.TryReceive(Shown(3), _connection));
        Assert.True(_mirroring.TryReceive(Shown(4), _connection));

        Assert.Equal(2, _timings.CountOf(MirrorStage.Answered));
    }

    [Fact]
    public void Only_a_keep_alive_that_went_alone_is_timed_and_apart_from_the_pictures()
    {
        Bind();
        // Alone.
        Assert.True(Send());
        Later(8);
        Assert.True(_mirroring.TryReceive(Shown(1), _connection));
        // Behind a picture, whose way it shares.
        Assert.True(SendPicture(_world.NowMicros));
        Assert.True(Send());
        Later(30);
        Assert.True(_mirroring.TryReceive(Shown(2), _connection));
        Assert.True(_mirroring.TryReceive(Shown(3), _connection));
        // A backdrop is as large as a picture.
        Assert.True(_mirroring.TrySeal(World.Picture(), new byte[64], pictureFromUs: null, out _));
        Later(30);
        Assert.True(_mirroring.TryReceive(Shown(4), _connection));

        var text = _timings.Text();

        Assert.Contains("\nKeep-alive answered: p50 8.0, p95 8.0 ms, 1", text, StringComparison.Ordinal);
        Assert.Equal(1, _timings.CountOf(MirrorStage.Answered));
    }

    [Fact]
    public void It_says_whether_a_picture_is_not_due_or_has_no_room()
    {
        Assert.False(_mirroring.MayMakePicture(_world.NowMicros, out var why));
        Assert.Null(why);
        Bind();
        Assert.True(_mirroring.MayMakePicture(_world.NowMicros, out why));
        Assert.Null(why);

        _mirroring.Drawing(_world.NowMicros);
        Assert.True(SendPicture(_world.NowMicros));
        Assert.True(SendPicture(_world.NowMicros));

        // There is no room either, but that holds nothing up yet.
        Assert.False(_mirroring.MayMakePicture(_world.NowMicros + 16_665, out why));
        Assert.Equal(MirrorSkip.NotDue, why);
        Assert.False(_mirroring.MayMakePicture(_world.NowMicros + 16_666, out why));
        Assert.Equal(MirrorSkip.NoRoom, why);
        _mirroring.End();
        Assert.False(_mirroring.MayMakePicture(_world.NowMicros + 16_666, out why));
        Assert.Null(why);
    }

    [Fact]
    public void Pictures_a_second_are_shown_without_the_still_times()
    {
        Bind();
        ulong shown = 0;
        // 50 a second, five seconds of stillness, and 50 a second again.
        foreach (var gapMs in new[] { 20, 20, 20, 5_000, 20, 20 })
        {
            Later(gapMs);
            Assert.True(SendPicture(_world.NowMicros));
            Assert.True(_mirroring.TryReceive(Shown(++shown), _connection));
        }

        Assert.Contains("\nPictures a second while moving: 50.0", _timings.Text(), StringComparison.Ordinal);
    }

    [Fact]
    public void Tiles_are_timed_apart_from_whole_pictures()
    {
        Bind();
        for (var i = 0ul; i < 20; i++)
        {
            Assert.True(SendPicture(_world.NowMicros));
            Later(30);
            Assert.True(_mirroring.TryReceive(Shown((2 * i) + 1), _connection));
            Assert.True(SendTiles());
            Later(10);
            Assert.True(_mirroring.TryReceive(Shown((2 * i) + 2), _connection));
        }

        var text = _timings.Text();
        Assert.Contains("\nAnswered: p50 30.0, p95 30.0 ms, 20", text, StringComparison.Ordinal);
        Assert.Contains("\nTiles answered: p50 10.0, p95 10.0 ms, 20", text, StringComparison.Ordinal);
    }
}
#endif
