#if DEBUG
using System.Diagnostics;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Pictures;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform.Capture;
using Umbrapen.Session.Sessions;
using Umbrapen.Tests.Shared;

namespace Umbrapen.App.Tests.Capture;

/// <summary>Only what changed of a view, as JPEGs of their own (ADR 0023, step 3).</summary>
public sealed partial class ScreenPicturesTests
{
    // Grey, so that the shrunk colour of a JPEG plays no part, and so far apart that an old tile shows.
    private static readonly uint[] _greys = [0xFF00_0000, 0xFF80_8080, 0xFFFF_FFFF];

    public static TheoryData<int, int, int> TiledRuns
    {
        get
        {
            var runs = new TheoryData<int, int, int>();
            foreach (var seed in Enumerable.Range(1, 2 * LongRun.Times))
            {
                runs.Add(400, 300, seed);
                runs.Add(2560, 330, seed); // Shrunk.
            }

            return runs;
        }
    }

    [Theory]
    [MemberData(nameof(TiledRuns))]
    public void An_iPad_that_paints_what_was_sealed_always_has_the_PCs_picture(int width, int height, int seed)
    {
        var random = new Random(seed);
        var all = new PenRegion(0, 0, width, height);
        var view = new PenView(1, all, all, ViewFingers.Two);
        using var desktop = new FakeDesktop(width, height);
        var screen = new uint[width * height];
        Array.Fill(screen, _greys[0]);
        using var pictures = new ScreenPictures(Scope(width, height, all), _ => desktop, () => view);
        byte[] painted = [];
        PictureCanvas? canvas = null;
        var (tiled, refused) = (0, 0);
        for (var round = 0; round < 60; round++)
        {
            var dirty = Enumerable.Range(0, random.Next(1, 5)).Select(_ => Rect()).ToArray();
            foreach (var rect in dirty)
            {
                var grey = _greys[random.Next(_greys.Length)];
                for (var y = rect.Top; y < rect.Bottom; y++)
                    screen.AsSpan((y * width) + rect.Left, rect.Right - rect.Left).Fill(grey);
            }

            desktop.Paint((x, y) => screen[(y * width) + x]);
            desktop.Dirty = dirty;
            if (random.Next(12) == 0)
                view = view with { Number = (byte)(view.Number + 1), Shown = Part() };
            Assert.True(pictures.WaitForChange(out _));
            if (!pictures.Draw(round, out _))
                continue;
            // As the sender does. Now and then nothing gets sealed, and the iPad gets nothing.
            var isSealed = random.Next(6) > 0;
            if (canvas is not null && pictures.TryCompressTiles(out var picture, out var pieces, out var data))
            {
                Assert.True(canvas.Takes(new TilesHeader(1, 1), pieces.Span));
                Assert.Equal(view.Number, picture.View);
                if (isSealed)
                {
                    Paint(pieces.Span, data);
                    tiled++;
                }
            }
            else
            {
                Assert.True(pictures.TryCompress(out picture, out var jpeg));
                if (isSealed)
                {
                    painted = Decode(jpeg).Pixels;
                    canvas = PictureCanvas.BeginWith(picture with { View = 1, Canvas = 1, Tile = 4 });
                }
            }

            pictures.Sealed(isSealed);
            if (!isSealed)
            {
                canvas = null;
                refused++;
                continue;
            }

            AssertPainted(picture.Width, picture.Height);
        }

        Assert.InRange(tiled, 10, 58);
        Assert.NotEqual(0, refused);

        DesktopRect Rect()
        {
            var (left, top) = (random.Next(width), random.Next(height));
            return new DesktopRect
            {
                Left = left,
                Top = top,
                Right = left + random.Next(1, Math.Min(width - left, width / 5) + 1),
                Bottom = top + random.Next(1, Math.Min(height - top, height / 3) + 1),
            };
        }

        PenRegion Part()
        {
            var (w, h) = (random.Next(width / 2, width + 1), random.Next(height / 2, height + 1));
            return new PenRegion(random.Next(width - w + 1), random.Next(height - h + 1), w, h);
        }

        void Paint(ReadOnlySpan<TilePiece> pieces, ReadOnlyMemory<byte> data)
        {
            foreach (var piece in pieces)
            {
                var place = canvas.PlaceOf(piece);
                var (size, pixels) = Decode(data[..piece.Length]);
                Assert.Equal((place.Width, place.Height), size);
                for (var y = 0; y < size.Height; y++)
                {
                    pixels.AsSpan(y * size.Width * 4, size.Width * 4).CopyTo(
                        painted.AsSpan((((place.Top + y) * CanvasWidth()) + place.Left) * 4));
                }

                data = data[piece.Length..];
            }

            Assert.True(data.IsEmpty);
        }

        int CanvasWidth() => Math.Min(view.Shown.Width, PictureCodec.MaxSidePixels);

        void AssertPainted(int shownWidth, int shownHeight)
        {
            var stride = pictures.Pixels.Length / Math.Min(height, PictureCodec.MaxSidePixels);
            var worst = 0;
            for (var y = 0; y < shownHeight; y++)
            {
                var now = pictures.Pixels.Slice(y * stride, shownWidth * 4);
                var then = painted.AsSpan(y * shownWidth * 4);
                for (var x = 0; x < now.Length; x += 4)
                    worst = Math.Max(worst, Math.Abs(now[x] - then[x]));
            }

            // Compression alone stays well below what an old tile would show.
            Assert.InRange(worst, 0, 90);
        }
    }

    [Fact]
    public void A_refused_picture_comes_again_whole_though_the_screen_stands_still()
    {
        using var desktop = new FakeDesktop(200, 150);
        using var pictures = WithCanvas(desktop);
        Dot(desktop);
        Assert.True(pictures.WaitForChange(out _));
        Assert.True(pictures.Draw(0, out _));
        Assert.True(pictures.TryCompressTiles(out _, out _, out _));
        desktop.Result = FakeDesktop.WaitTimeout;
        Assert.False(pictures.WaitForChange(out _));

        pictures.Sealed(false);

        Assert.Equal(BackdropNeed.None, pictures.Backdrop);
        Assert.True(pictures.WaitForChange(out _));
        Assert.True(pictures.Draw(0, out _));
        Assert.False(pictures.TryCompressTiles(out _, out _, out _));
        Assert.True(pictures.TryCompress(out _, out _));
        pictures.Sealed(true);
        Assert.False(pictures.WaitForChange(out _));
    }

    [Fact]
    public void Tiles_that_go_after_a_whole_picture_that_fitted_nowhere_leave_nothing_to_try_again()
    {
        const int Side = 1920;
        var random = new Random(1);
        var specks = new uint[Side * Side];
        for (var i = 0; i < specks.Length; i++)
            specks[i] = random.Next(2) == 0 ? 0u : 0xFF_FFFF;
        // 13 of the 30 rows of tiles. The specks of the others are under 60 %, but too much for a packet.
        const int Edge = 13 * ChangedTiles.Side;
        using var desktop = new FakeDesktop(Side, Side);
        desktop.Paint((x, y) => y < Edge ? specks[(y * Side) + x] : 0);
        using var pictures = WholeOf(Scope(Side, Side, new PenRegion(0, 0, Side, Side)), desktop);
        _ = Take(pictures);
        pictures.Sealed(true);
        desktop.Paint((x, y) => specks[(y * Side) + x]);
        Assert.True(pictures.WaitForChange(out _));
        Assert.True(pictures.Draw(5_000_000, out _));
        Assert.False(pictures.TryCompressTiles(out _, out _, out _));
        Assert.False(pictures.TryCompress(out _, out _));

        desktop.Paint((x, y) => y < Edge ? specks[(y * Side) + x] : 0xFF_FFFF);
        Assert.True(pictures.WaitForChange(out _));
        Assert.True(pictures.Draw(5_000_001, out _));
        Assert.True(pictures.TryCompressTiles(out _, out _, out _));
        pictures.Sealed(true);

        desktop.Result = FakeDesktop.WaitTimeout;
        _ = pictures.CatchUp(60_000_000, out _);
        Assert.False(pictures.WaitForChange(out _));
        Assert.False(pictures.Draw(60_000_000, out _));
    }

    [Fact]
    public void A_moved_view_is_not_the_present_one_until_it_is_drawn_and_begins_with_a_whole_picture()
    {
        var area = new PenRegion(0, 0, 200, 150);
        var view = new PenView(1, area, area, ViewFingers.Two);
        using var desktop = new FakeDesktop(200, 150);
        using var pictures = new ScreenPictures(Scope(200, 150, area), _ => desktop, () => view);
        _ = Take(pictures);
        pictures.Sealed(true);
        Assert.True(pictures.ShowsPresentView);

        view = view with { Number = 2, Shown = new PenRegion(0, 0, 100, 75) };

        Assert.False(pictures.ShowsPresentView);
        Assert.True(pictures.WaitForChange(out _));
        Assert.True(pictures.Draw(0, out _));
        Assert.True(pictures.ShowsPresentView);
        Assert.False(pictures.TryCompressTiles(out _, out _, out _));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Nothing_of_the_pieces_is_left_at_the_end_also_in_the_middle_of_a_round(bool isMade)
    {
        using var desktop = new FakeDesktop(200, 150);
        using var pictures = WithCanvas(desktop);
        Dot(desktop);
        Assert.True(pictures.WaitForChange(out _));
        Assert.True(pictures.Draw(0, out _));
        if (isMade)
            Assert.True(pictures.TryCompressTiles(out _, out _, out _));
        // The control.
        Assert.False(pictures.HasNoMarks);

        pictures.Clear();

        AssertEmpty(pictures);
    }

    /// <summary>
    /// ADR 0023, step 3: under 1.5 ms. Not part of a normal run:
    /// <c>Umbrapen.App.Tests -explicit only -showLiveOutput</c>.
    /// </summary>
    [Fact(Explicit = true)]
    public void Compressing_a_stroke_takes_under_one_and_a_half_milliseconds()
    {
        const int Rounds = 300;
        var area = new PenRegion(0, 0, 1920, 1440);
        using var desktop = new FakeDesktop(1920, 1440);
        var random = new Random(1);
        var page = new uint[1920 * 1440];
        // Specks, which compress about as badly as writing.
        for (var i = 0; i < page.Length; i++)
            page[i] = random.Next(32) == 0 ? 0xFF20_2020 : 0xFFF0_F0F0;
        using var pictures = WholeOf(Scope(1920, 1440, area), desktop);
        desktop.Paint((x, y) => page[(y * 1920) + x]);
        _ = Take(pictures);
        pictures.Sealed(true);
        var took = new List<double>();
        for (var i = 0; i < Rounds; i++)
        {
            // About what a pen draws in a sixtieth of a second: 60 pixels long, and 8 wide.
            var (left, top) = (random.Next(1800), random.Next(1400));
            for (var step = 0; step < 60; step++)
                page.AsSpan(((top + (step / 2)) * 1920) + left + step, 8).Fill(0xFF00_0000 | (uint)i);
            desktop.Paint((x, y) => page[(y * 1920) + x]);
            desktop.Dirty = [new DesktopRect { Left = left, Top = top, Right = left + 68, Bottom = top + 30 }];
            Assert.True(pictures.WaitForChange(out _));
            Assert.True(pictures.Draw(0, out _));
            var from = Stopwatch.GetTimestamp();
            Assert.True(pictures.TryCompressTiles(out _, out _, out _));
            took.Add(Stopwatch.GetElapsedTime(from).TotalMilliseconds);
            pictures.Sealed(true);
        }

        took.Sort();
        TestContext.Current.TestOutputHelper!.WriteLine(
            $"p50 {took[Rounds / 2]:F2}, p95 {took[Rounds * 95 / 100]:F2}, most {took[^1]:F2} ms");
        Assert.InRange(took[Rounds / 2], 0, 1.5);
    }

    /// <summary>One whose first picture was sealed.</summary>
    private static ScreenPictures WithCanvas(FakeDesktop desktop)
    {
        var pictures = WholeOf(Scope(200, 150, new PenRegion(0, 0, 200, 150)), desktop);
        _ = Take(pictures);
        pictures.Sealed(true);
        return pictures;
    }

    private static void Dot(FakeDesktop desktop) => desktop.Paint(new PenRegion(70, 70, 5, 5), Outside, 0);
}
#endif
