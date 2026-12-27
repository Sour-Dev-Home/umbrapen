#if DEBUG
using System.Collections.Concurrent;
using System.Net.WebSockets;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;
using Umbrapen.Tests.Shared;

namespace Umbrapen.Network.Tests;

/// <summary>Only what changed goes to a client that takes tiles (ADR 0023, step 3).</summary>
public sealed partial class MirrorSocketTests
{
    private static readonly PenRegion Dot = new(70, 70, 3, 3);

    public static TheoryData<int> Seeds => LongRun.Seeds(3);

    [Theory]
    [MemberData(nameof(Seeds))]
    public async Task Whatever_changes_and_goes_wrong_the_iPad_ends_up_with_the_PCs_picture(int seed)
    {
        var random = new Random(seed);
        var isLucky = true;
        var pictures = new TiledPictures { Fails = () => !Volatile.Read(ref isLucky) };
        using var mirror = await Mirror.StartAsync(tiled: pictures);
        await mirror.OpenAsync();
        var iPad = new PaintingIPad();
        await NextAsync(mirror, iPad);
        var unanswered = 1;
        for (var round = 0; round < 150; round++)
        {
            // Or the pen's session ends, and the pictures with it.
            if (round % 20 == 19)
                await mirror.PongAsync();
            for (var i = random.Next(4); i >= 0; i--)
                pictures.Change(Anywhere(random), (byte)random.Next(1, 256));
            // Now and then a piece can't be made, or the fingers move the view after the pieces were made.
            Volatile.Write(ref isLucky, random.Next(10) > 0);
            pictures.WhenInPieces = random.Next(8) == 0 ? Move : null;
            // The iPad answers late as often as not. With two on their way nothing else may go.
            while (unanswered > 0 && (unanswered == 2 || random.Next(2) == 0))
            {
                await mirror.AnswerAsync();
                unanswered--;
            }

            await NextAsync(mirror, iPad);
            unanswered++;
        }

        Volatile.Write(ref isLucky, true);
        pictures.WhenInPieces = null;
        while (!iPad.Pixels.AsSpan().SequenceEqual(pictures.Screen()) || iPad.Whole.View != pictures.View)
        {
            for (; unanswered > 0; unanswered--)
                await mirror.AnswerAsync();
            await NextAsync(mirror, iPad);
            unanswered++;
        }

        // The controls: both kinds went, and rounds were refused.
        Assert.InRange(iPad.Tiles, 30, 150);
        Assert.InRange(iPad.Wholes, 5, 120);
        Assert.NotEqual(0, pictures.Refusals);

        void Move()
        {
            pictures.WhenInPieces = null;
            pictures.View = (byte)((pictures.View % 250) + 1);
        }
    }

    [Fact]
    public async Task A_client_without_the_bit_gets_todays_bytes()
    {
        var pictures = new TiledPictures();
        using var mirror = await Mirror.StartAsync(tiled: pictures, takesTiles: false);
        await mirror.OpenAsync();
        var expected = new byte[PictureCodec.MaxBytes];
        for (var i = 0; i < 4; i++)
        {
            var length = PictureCodec.Encode(pictures.Header(1), pictures.Screen(), expected);
            Assert.Equal(expected[..length], await mirror.ReceiveAsync());
            if (i == 1)
            {
                pictures.Need = BackdropNeed.Missing;
                await mirror.AnswerAsync();
                mirror.Later(20);
                length = PictureCodec.Encode(
                    pictures.Header(0) with { Width = 30, Height = 20 }, [5, 6, 7], expected);
                Assert.Equal(expected[..length], await mirror.ReceiveAsync());
            }

            pictures.Change(Dot, 1);
            await mirror.AnswerAsync();
            mirror.Later(20);
        }

        Assert.Equal(0, pictures.InPieces);
    }

    [Fact]
    public async Task A_dot_goes_as_one_tile_and_a_backdrop_leaves_the_canvas()
    {
        var pictures = new TiledPictures();
        using var mirror = await Mirror.StartAsync(tiled: pictures);
        await mirror.OpenAsync();
        var iPad = new PaintingIPad();
        await NextAsync(mirror, iPad);
        Assert.Equal((1, 4), (iPad.Whole.Canvas, iPad.Whole.Tile));

        pictures.Change(Dot, 1);
        await mirror.AnswerAsync();
        await NextAsync(mirror, iPad);
        Assert.Equal((1, 1), (iPad.Wholes, iPad.Tiles));
        Assert.Equal(pictures.Screen(), iPad.Pixels);

        pictures.Need = BackdropNeed.Missing;
        await mirror.AnswerAsync();
        await NextAsync(mirror, iPad);
        Assert.Equal(1, iPad.Backdrops);

        pictures.Change(Dot, 1);
        await mirror.AnswerAsync();
        await NextAsync(mirror, iPad);
        Assert.Equal((1, 2), (iPad.Wholes, iPad.Tiles));
        Assert.Equal(pictures.Screen(), iPad.Pixels);
    }

    [Fact]
    public async Task A_view_that_moves_while_the_pieces_are_made_gets_a_whole_picture()
    {
        var (mirror, pictures, iPad) = await WithCanvasAsync();
        using var _ = mirror;
        pictures.WhenInPieces = () => pictures.View = 2;
        pictures.Change(Dot, 1);

        await NextAsync(mirror, iPad);

        Assert.Equal((2, 0, 1), (iPad.Wholes, iPad.Tiles, pictures.InPieces));
        Assert.Equal(2, iPad.Whole.View);
        Assert.Equal(2, iPad.Whole.Canvas);
        Assert.Equal(pictures.Screen(), iPad.Pixels);
        Assert.Equal(1, pictures.Refusals);
    }

    [Theory]
    [InlineData("a lock")]
    [InlineData("another area")]
    [InlineData("a stop")]
    [InlineData("a lost connection")]
    public async Task Pieces_made_before_an_end_are_never_sent_and_nothing_of_them_stays(string end)
    {
        var (mirror, pictures, _) = await WithCanvasAsync();
        using var owned = mirror;
        var world = mirror.Listening.World;
        // In the middle of a round. No tick comes after it that would look at the screen.
        pictures.WhenInPieces = () =>
        {
            switch (end)
            {
                case "a lock":
                    world.IsOpen = false;
                    break;
                case "another area":
                    world.Reach = null;
                    break;
                case "a stop":
                    mirror.Listening.Server.StopPictures();
                    break;
                default:
                    mirror.Socket.Abort();
                    Assert.True(SpinWait.SpinUntil(() => mirror.Mirroring.IsEnded, TimeSpan.FromSeconds(20)));
                    break;
            }
        };
        pictures.Change(Dot, 1);
        mirror.Later(20);

        if (end != "a lost connection")
            await mirror.NoPictureUntilClosedAsync();
        await Listening.Eventually(() => pictures.IsDisposed);

        Assert.Equal(1, pictures.InPieces);
        Assert.True(mirror.Mirroring.IsEnded);
        AssertEmpty(mirror.Mirroring.Buffers);
    }

    [Fact]
    public async Task Tiles_that_are_never_answered_close_the_connection()
    {
        var (mirror, pictures, iPad) = await WithCanvasAsync();
        using var _ = mirror;
        pictures.Change(Dot, 1);
        await NextAsync(mirror, iPad);
        Assert.Equal(1, iPad.Tiles);

        mirror.Later(3_001);

        await mirror.ClosedAsync();
        Assert.True(mirror.Mirroring.IsEnded);
        Assert.False(mirror.Mirroring.Agreement.IsEnded);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task After_a_pause_a_whole_picture_goes_and_its_answer_gives_the_pen_back(bool beginsInPieces)
    {
        var (mirror, pictures, iPad) = await WithCanvasAsync();
        using var _ = mirror;
        var agreement = mirror.Mirroring.Agreement;
        for (var second = 1; second < 600; second++)
        {
            await mirror.BeatAsync(1_000, touches: false);
            Assert.Equal([2], await mirror.ReceiveAsync());
            await mirror.AnswerAsync();
        }

        var paused = 0;
        if (beginsInPieces)
        {
            // These are refused.
            pictures.WhenInPieces = () =>
            {
                pictures.WhenInPieces = null;
                while (!agreement.IsPaused(mirror.Listening.World.NowMicros))
                    mirror.Later(100);
            };
            pictures.Change(Dot, 1);
            mirror.Later(20);
            await Listening.Eventually(() => pictures.Refusals == 1);
            await mirror.PongAsync();
            // It goes at once, and then every second. Taken later, it would leave one in front of the picture.
            Assert.Equal([3], await mirror.ReceiveAsync());
            await mirror.AnswerAsync();
            paused = 1;
        }

        // The third "paused" goes only after the answer to the first one.
        while (paused < 3)
        {
            mirror.Later(1_000);
            await mirror.PongAsync();
            paused += await mirror.ReceiveAsync() is [3] ? 1 : 0;
            await mirror.AnswerAsync();
        }

        // Small enough for tiles.
        pictures.Change(Dot, 1);
        await mirror.TouchAsync();
        await NextAsync(mirror, iPad);

        Assert.Equal((2, 0), (iPad.Wholes, iPad.Tiles));
        Assert.True(agreement.HoldsInput(mirror.Listening.World.NowMicros));
        await mirror.AnswerAsync();
        await Listening.Eventually(() => !agreement.HoldsInput(mirror.Listening.World.NowMicros));
    }

    [Fact]
    public async Task While_the_pen_waits_for_the_picture_after_a_touch_no_tiles_go()
    {
        var (mirror, pictures, iPad) = await WithCanvasAsync();
        using var _ = mirror;
        var agreement = mirror.Mirroring.Agreement;
        await Listening.Eventually(() => agreement.HasShown);
        // After a lost connection, a pause that a touch ends before the sender has looked: it still has its canvas. Only the
        // agreement hears of the time, so that the sender can't look.
        var nowUs = mirror.Listening.World.NowMicros;
        var touchUs = nowUs + MirrorAgreement.PauseAfterUs;
        for (var seenUs = nowUs; seenUs < touchUs; seenUs += MirrorAgreement.MaxWithoutSignUs / 2)
            agreement.SignSeen(seenUs);
        agreement.Lost(touchUs);
        agreement.Touched(touchUs, touchUs);
        Assert.True(agreement.NeedsWholePicture);

        pictures.Change(Dot, 1);
        await NextAsync(mirror, iPad);
        Assert.Equal((2, 0), (iPad.Wholes, iPad.Tiles));

        await mirror.AnswerAsync();
        agreement.Shown(touchUs);
        pictures.Change(Dot, 1);
        await NextAsync(mirror, iPad);
        Assert.Equal((2, 1), (iPad.Wholes, iPad.Tiles));
    }

    [Fact]
    public async Task After_the_sign_was_not_ready_a_whole_picture_goes()
    {
        var isReady = true;
        var pictures = new TiledPictures();
        using var mirror = await Mirror.StartAsync(tiled: pictures, signSaysSeen: () => Volatile.Read(ref isReady));
        await mirror.OpenAsync();
        var iPad = new PaintingIPad();
        await NextAsync(mirror, iPad);
        await mirror.AnswerAsync();

        Volatile.Write(ref isReady, false);
        await Listening.Eventually(() => pictures.IsDisposed);
        Volatile.Write(ref isReady, true);
        pictures.Change(Dot, 1);
        await NextAsync(mirror, iPad);

        Assert.Equal((2, 0), (iPad.Wholes, iPad.Tiles));
    }

    [Fact]
    public async Task Tiles_that_say_they_are_of_another_place_are_never_sent()
    {
        var failed = new ConcurrentQueue<Exception>();
        var pictures = new TiledPictures { Mistakes = header => header with { Left = 0.1f } };
        using var mirror = await Mirror.StartAsync(tiled: pictures, failed: failed.Enqueue);
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();
        await mirror.AnswerAsync();
        pictures.Change(Dot, 1);

        mirror.Later(20);

        await mirror.NoPictureUntilClosedAsync();
        await Listening.Eventually(() => !failed.IsEmpty);
        Assert.IsType<InvalidOperationException>(Assert.Single(failed));
    }

    [Fact]
    public async Task What_went_is_told_apart_and_counted_with_and_without_its_padding()
    {
        var (mirror, pictures, iPad) = await WithCanvasAsync();
        using var _ = mirror;
        for (var i = 0; i < 39; i++)
        {
            pictures.Change(Dot, 1);
            await NextAsync(mirror, iPad);
            await mirror.AnswerAsync();
        }

        await Listening.Eventually(() => mirror.Timings.Text().Contains("Tiles answered: ", StringComparison.Ordinal));
        var text = mirror.Timings.Text();
        // One whole one and 39 of one tile: 64 by 64 pixels of 4 bytes, and 16 bytes before them.
        Assert.Contains("\nSent whole: 2 %, only what changed: 98 %, about 40\n", text, StringComparison.Ordinal);
        Assert.Contains(
            "\nSize of only what changed: p50 17, p95 17 KB, filled up to p50 32, p95 32 KB", text, StringComparison.Ordinal);
        Assert.Contains(
            "\nPieces in one packet: p50 1, p95 1, covering p50 5.0, p95 5.0 % of the picture", text,
            StringComparison.Ordinal);
        Assert.Contains("\nBetween pictures: ", text, StringComparison.Ordinal);
    }

    /// <summary>With its first picture shown and answered.</summary>
    private static async Task<(Mirror Mirror, TiledPictures Pictures, PaintingIPad IPad)> WithCanvasAsync()
    {
        var pictures = new TiledPictures();
        var mirror = await Mirror.StartAsync(tiled: pictures);
        await mirror.OpenAsync();
        var iPad = new PaintingIPad();
        await NextAsync(mirror, iPad);
        await mirror.AnswerAsync();
        return (mirror, pictures, iPad);
    }

    /// <summary>Time goes on until the next packet comes. The iPad takes it, and doesn't answer it yet.</summary>
    private static async Task NextAsync(Mirror mirror, PaintingIPad iPad)
    {
        var next = mirror.ReceiveAsync();
        mirror.Later(20);
        // Slowly, so that a busy PC doesn't run out of the 3 s for an answer.
        while (await Task.WhenAny(next, Task.Delay(10, TestContext.Current.CancellationToken)) != next)
            mirror.Later(4);
        iPad.Take(await next);
    }

    private static PenRegion Anywhere(Random random)
    {
        var (left, top) = (random.Next(TiledPictures.Width), random.Next(TiledPictures.Height));
        // Mostly small, and sometimes nearly everything.
        var most = random.Next(12) == 0 ? 300 : 40;
        return new PenRegion(
            left, top, random.Next(1, Math.Min(most, TiledPictures.Width - left) + 1),
            random.Next(1, Math.Min(most, TiledPictures.Height - top) + 1));
    }
}
#endif
