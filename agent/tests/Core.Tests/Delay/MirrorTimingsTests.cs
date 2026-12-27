#if DEBUG
using System.Diagnostics;
using Umbrapen.Core.Delay;
using Umbrapen.Core.Pictures;

namespace Umbrapen.Core.Tests.Delay;

public sealed class MirrorTimingsTests(ITestOutputHelper output)
{
    private const long Ms = 1_000;

    private readonly MirrorTimings _timings = new();
    private long _nowUs = 5_000 * Ms;

    [Fact]
    public void A_pause_moves_neither_the_typical_gap_nor_the_rate()
    {
        PictureAfter(0);
        for (var i = 0; i < 30; i++)
            PictureAfter(16);
        PictureAfter(900);

        Assert.Equal("Between pictures: p50 16.0, p95 16.0 ms, 31 (pauses over 1 s left out)", Line("Between pictures"));
        Assert.Equal("Pictures a second while moving: 62.5 (gaps over 100 ms left out)", Line("Pictures a second"));
    }

    [Theory]
    [InlineData(100, 1, true)]
    [InlineData(101, 1, false)]
    [InlineData(1_000, 1, false)]
    [InlineData(1_001, 0, false)]
    public void The_limits_of_a_gap_and_of_movement_are_as_the_text_says(int gapMs, int gaps, bool isMoving)
    {
        PictureAfter(0);
        PictureAfter(gapMs);

        var text = _timings.Text();

        Assert.Equal(gaps == 1, text.Contains($" ms, {gaps} (pauses", StringComparison.Ordinal));
        Assert.Equal(isMoving, text.Contains("Pictures a second", StringComparison.Ordinal));
    }

    [Fact]
    public void A_gap_between_100_ms_and_a_second_is_not_shown_as_the_longest_one()
    {
        PictureAfter(0);
        for (var i = 0; i < 9; i++)
            PictureAfter(200);
        PictureAfter(900);

        Assert.StartsWith("Between pictures: p50 200.0, p95 900.0 ms", Line("Between pictures"), StringComparison.Ordinal);
    }

    [Fact]
    public void Waited_is_from_the_screens_last_change_to_the_start_of_making()
    {
        _timings.Describe(new PictureFacts(PresentedUs: 40 * Ms), fromUs: 47 * Ms, bytes: 1);
        // One that nobody knows the time of, such as a moved view's.
        _timings.Describe(default, fromUs: 90 * Ms, bytes: 1);

        Assert.Equal("Waited since the last change: p50 7.0, p95 7.0 ms, 1", Line("Waited"));
    }

    [Fact]
    public void A_wait_below_zero_is_told()
    {
        _timings.Describe(new PictureFacts(PresentedUs: 40 * Ms), fromUs: 47 * Ms, bytes: 1);
        _timings.Describe(new PictureFacts(PresentedUs: 40 * Ms), fromUs: (40 * Ms) - 1, bytes: 1);

        Assert.EndsWith(" ms, 2, 1 of them below zero", Line("Waited"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_longest_one_is_not_kept_more_exactly_than_a_step()
    {
        // Past the last bucket the figure is the longest one itself.
        _timings.Add(MirrorStage.Send, 123_401);

        Assert.Equal("Send: p50 123.5, p95 123.5 ms, 1", Line("Send"));
    }

    [Theory]
    [InlineData(MirrorStage.Answered, "Answered")]
    [InlineData(MirrorStage.TilesAnswered, "Tiles answered")]
    public void Answers_to_pictures_are_not_told_for_fewer_than_20(MirrorStage stage, string name)
    {
        for (var i = 0; i < 19; i++)
            _timings.Add(stage, 10 * Ms);
        Assert.Equal("", _timings.Text());
        Assert.Equal(19, _timings.CountOf(stage));

        _timings.Add(stage, 10 * Ms);

        Assert.Equal($"{name}: p50 10.0, p95 10.0 ms, 20", Line(name));
    }

    [Fact]
    public void Pictures_are_told_apart_by_how_many_frames_they_stand_for()
    {
        foreach (var frames in new[] { 1, 1, 1, 1, 1, 2, 2, 2, 3, 50 })
            _timings.Describe(new PictureFacts(Frames: frames), 0, 1);
        _timings.Describe(default, 0, 1);

        Assert.Equal("Screen frames in one picture: one 50 %, two 30 %, more 20 %, 10", Line("Screen frames"));
    }

    [Fact]
    public void Each_reason_for_no_picture_counts()
    {
        foreach (var why in new[]
        {
            MirrorSkip.NotDue, MirrorSkip.NoRoom, MirrorSkip.NothingNew, MirrorSkip.NothingNew, MirrorSkip.NoRoom,
            MirrorSkip.NothingNew,
        })
        {
            _timings.Skip(why);
        }

        // The same reason after a picture is a new one.
        _timings.Describe(default, 0, 1);
        _timings.Skip(MirrorSkip.NothingNew);

        Assert.Equal(
            "No picture because: not due yet 1, no room 2, nothing new 3 (a run of the same reason counts once)",
            Line("No picture"));
    }

    [Fact]
    public void Sizes_and_shares_are_typical_and_slow_ones()
    {
        // 18 of 20 small, two large: the 19th is the 95th percentile.
        for (var i = 0; i < 20; i++)
        {
            var isLarge = i >= 18;
            _timings.Describe(
                new PictureFacts(Reported01: isLarge ? 0.75 : 0.07), 0, isLarge ? 300_000 : 99_001);
        }

        Assert.Equal("Size of a picture: p50 100, p95 300 KB, 20", Line("Size"));
        Assert.Equal("Reported by Windows as changed: p50 7.0, p95 75.0 % of the monitor, 20", Line("Reported"));
    }

    [Fact]
    public void Tiles_tell_shares_pieces_and_how_often_a_whole_picture_would_go()
    {
        // 60 % exactly isn't over it.
        for (var i = 0; i < 20; i++)
        {
            var tiles = i switch
            {
                < 17 => new PictureTiles(0.02, 0.05, 3, 0.019),
                17 => new PictureTiles(0.6, 0.7, 12, 0.59),
                _ => new PictureTiles(0.601, 0.8, 40, 0.6),
            };
            _timings.Describe(new PictureFacts(Tiles: tiles), 0, 1);
        }

        Assert.Equal("Tiles of 64 pixels that changed: p50 2.0, p95 60.1 %, 20", Line("Tiles of 64"));
        Assert.Equal("Tiles of 128 pixels that changed: p50 5.0, p95 80.0 %, 20", Line("Tiles of 128"));
        Assert.Equal(
            "Pieces of joined 64-pixel tiles: p50 3, p95 40, covering p50 1.9, p95 60.0 % of the picture, 20",
            Line("Pieces"));
        Assert.Equal("Pictures with over 60 % of the 64-pixel tiles changed: 10 %, 20", Line("Pictures with"));
    }

    [Fact]
    public void One_nearly_whole_picture_among_many_is_rounded_away()
    {
        for (var i = 0; i < 300; i++)
            _timings.Describe(new PictureFacts(Tiles: new PictureTiles(i == 0 ? 0.9 : 0.02, 0.05, 3, 0.019)), 0, 1);

        Assert.Equal("Pictures with over 60 % of the 64-pixel tiles changed: 0 %, 300", Line("Pictures with"));
    }

    [Fact]
    public void A_few_pixels_are_not_shown_as_nothing()
    {
        for (var i = 0; i < 20; i++)
            _timings.Describe(new PictureFacts(Reported01: 0.000001), 0, 1);

        Assert.Contains(": p50 0.1,", Line("Reported"), StringComparison.Ordinal);
    }

    [Fact]
    public void Sizes_and_shares_of_fewer_than_20_pictures_are_not_told()
    {
        for (var i = 0; i < 19; i++)
            _timings.Describe(new PictureFacts(0, 1, 0.3, new PictureTiles(0.7, 0.8, 3, 0.7)), 0, 200_000);

        var text = _timings.Text();

        Assert.DoesNotContain("KB", text, StringComparison.Ordinal);
        Assert.DoesNotContain("% of the", text, StringComparison.Ordinal);
        Assert.DoesNotContain("iles", text, StringComparison.Ordinal);
        Assert.Contains("Waited", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(19, 19, null, 0)] // Too few to tell.
    [InlineData(20, 0, "0 %", 20)]
    [InlineData(20, 5, "25 %", 20)]
    [InlineData(300, 1, "1 %", 300)] // One is never rounded away.
    [InlineData(304, 0, "0 %", 300)] // Their number tells how often something happened, so not exactly.
    [InlineData(25, 0, "0 %", 30)]
    public void Full_reads_tell_how_often_Windows_had_not_named_a_change(int reads, int finds, string? share, int about)
    {
        for (var i = 0; i < reads; i++)
            _timings.AddFullRead(hasFound: i < finds);

        Assert.Equal(
            share is null
                ? ""
                : $"Mirroring:\nFull reads that found what Windows had not named: {share} (rounded up), about {about}",
            _timings.Text());
    }

    [Fact]
    public void Reset_forgets_everything_the_last_picture_too()
    {
        foreach (var why in Enum.GetValues<MirrorSkip>())
            _timings.Skip(why);
        for (var i = 0; i < 20; i++)
        {
            foreach (var stage in Enum.GetValues<MirrorStage>())
                _timings.Add(stage, Ms);
            _timings.Describe(new PictureFacts(0, 1, 0.3, new PictureTiles(0.7, 0.8, 3, 0.7)), 0, 200_000);
            PictureAfter(16);
            _timings.AddFullRead(hasFound: true);
            _timings.AddSent(new SentPicture(300_000, 320_000, 0, 1));
            _timings.AddSent(new SentPicture(5_000, 8_000, 2, 0.1));
        }

        // All 23 kinds of line and the heading, so that none is forgotten here.
        Assert.Equal(24, _timings.Text().Split('\n').Length);

        _timings.Reset();

        Assert.Equal("", _timings.Text());
        PictureAfter(16);
        Assert.Equal("", _timings.Text());
        for (var i = 0; i < 20; i++)
            _timings.Describe(new PictureFacts(Tiles: new PictureTiles(0.1, 0.1, 1, 0.1)), 0, 1);
        Assert.EndsWith(": 0 %, 20", Line("Pictures with"), StringComparison.Ordinal);
    }

    [Fact]
    public void What_was_sent_tells_how_often_a_whole_picture_went_and_the_sizes()
    {
        for (var i = 0; i < 20; i++)
            _timings.AddSent(new SentPicture(300_001, 320_000, 0, 1));
        for (var i = 0; i < 60; i++)
            _timings.AddSent(new SentPicture(i < 50 ? 5_000 : 60_000, i < 50 ? 8_000 : 64_000, i < 50 ? 2 : 32, 0.125));

        Assert.Equal("Sent whole: 25 %, only what changed: 75 %, about 80", Line("Sent"));
        // One more doesn't show.
        _timings.AddSent(new SentPicture(5_000, 8_000, 2, 0.125));
        Assert.Equal("Sent whole: 25 %, only what changed: 75 %, about 80", Line("Sent"));
        Assert.Equal(
            "Size of a whole picture: p50 301, p95 301 KB, filled up to p50 320, p95 320 KB", Line("Size of a whole"));
        Assert.Equal(
            "Size of only what changed: p50 5, p95 60 KB, filled up to p50 8, p95 64 KB", Line("Size of only"));
        Assert.Equal(
            "Pieces in one packet: p50 2, p95 32, covering p50 12.5, p95 12.5 % of the picture", Line("Pieces in"));
    }

    [Theory]
    [InlineData(19, 0)]
    [InlineData(10, 9)]
    public void What_was_sent_is_not_told_for_fewer_than_20_pictures(int wholes, int inPieces)
    {
        for (var i = 0; i < wholes; i++)
            _timings.AddSent(new SentPicture(300_000, 320_000, 0, 1));
        for (var i = 0; i < inPieces; i++)
            _timings.AddSent(new SentPicture(5_000, 8_000, 2, 0.1));

        Assert.Equal("", _timings.Text());
    }

    /// <summary>
    /// What it costs to write down one picture and the turns before it. Not part of a normal run:
    /// <c>Umbrapen.Core.Tests -explicit only -showLiveOutput</c>.
    /// </summary>
    [Fact(Explicit = true)]
    public void Writing_a_picture_down_costs_less_than_a_twentieth_of_a_millisecond()
    {
        const int Rounds = 10_000;
        var took = new double[Rounds];
        for (var i = 0; i < Rounds; i++)
        {
            var from = Stopwatch.GetTimestamp();
            // About one turn a millisecond, at 60 pictures a second.
            for (var turn = 0; turn < 16; turn++)
                _timings.Skip(turn < 15 ? MirrorSkip.NotDue : MirrorSkip.NothingNew);
            foreach (var stage in (ReadOnlySpan<MirrorStage>)
                [MirrorStage.Make, MirrorStage.Compress, MirrorStage.Seal, MirrorStage.Send, MirrorStage.Answered])
            {
                _timings.Add(stage, i % 20_000);
            }

            _timings.Describe(new PictureFacts(0, 1, 0.3, new PictureTiles(0.7, 0.8, 3, 0.7)), i % 20_000, 200_000);
            PictureAfter(16);
            took[i] = Stopwatch.GetElapsedTime(from).TotalMicroseconds;
        }

        Array.Sort(took);
        output.WriteLine($"One picture written down: median {took[Rounds / 2]:F1} µs, p95 {took[Rounds * 95 / 100]:F1} µs");
        Assert.InRange(took[Rounds / 2], 0, 50);
    }

    private void PictureAfter(long ms) => _timings.AddPicture(_nowUs += ms * Ms);

    private string Line(string start) =>
        Assert.Single(_timings.Text().Split('\n'), line => line.StartsWith(start, StringComparison.Ordinal));
}
#endif
