#if DEBUG
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform.Capture;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App.Tests.Capture;

/// <summary>From a monitor that doesn't exist to a JPEG. Colours are 0xAARRGGBB.</summary>
public sealed class ScreenPicturesTests
{
    // As far apart as they can be, so that a trace of the outside would show, also after the compression.
    private const uint Inside = 0xFF10_2040;
    private const uint Outside = 0xFFFF_FFFF;

    [Theory]
    [InlineData(200, 150, 64, 32, 96, 80, 96, 80)] // As it is.
    [InlineData(2560, 1440, 160, 90, 2240, 1260, 1920, 1080)] // Shrunk.
    [InlineData(200, 2400, 33, 101, 101, 2200, 88, 1920)] // Shrunk by its height, at odd pixels.
    public void A_picture_shows_the_agreed_area_and_nothing_from_around_it(
        int monitorWidth, int monitorHeight, int left, int top, int width, int height, int pictureWidth, int pictureHeight)
    {
        var area = new PenRegion(left, top, width, height);
        using var desktop = new FakeDesktop(monitorWidth, monitorHeight);
        desktop.Paint(area, Inside, Outside);
        var agreed = Scope(monitorWidth, monitorHeight, area);
        var pictures = WholeOf(agreed, desktop);

        var (header, jpeg) = Take(pictures);

        Assert.Equal(agreed.Header(1, area, (ushort)pictureWidth, (ushort)pictureHeight), header);
        Assert.True(agreed.Holds(header));
        // Beside the picture the buffer is still empty.
        Assert.All(
            MemoryMarshal.Cast<byte, uint>(pictures.Pixels).ToArray().Distinct(),
            pixel => Assert.Contains(pixel & 0xFF_FFFF, new[] { Inside & 0xFF_FFFF, 0u }));
        var (size, pixels) = Decode(jpeg);
        Assert.Equal((pictureWidth, pictureHeight), size);
        AssertAll(Inside, pixels, tolerance: 4);
    }

    [Fact]
    public void Without_a_known_view_there_is_no_picture_and_no_backdrop_until_there_is_one()
    {
        var area = new PenRegion(0, 0, 200, 150);
        var small = new PenView(1, area, new PenRegion(0, 0, 100, 75), ViewFingers.Two);
        PenView? view = null;
        using var desktop = new FakeDesktop(200, 150);
        desktop.Paint(area, Inside, Outside);
        using var pictures = new ScreenPictures(Scope(200, 150, area), _ => desktop, () => view);
        Assert.True(pictures.WaitForChange(out _));

        Assert.False(pictures.Draw(0, out var loss));

        Assert.Null(loss);
        Assert.Equal(BackdropNeed.None, pictures.Backdrop);
        // The screen stands still from here.
        desktop.Result = FakeDesktop.WaitTimeout;
        view = small;
        Assert.Equal(1, Take(pictures).Header.View);
        view = null;
        Assert.True(pictures.WaitForChange(out _));
        Assert.False(pictures.Draw(0, out _));
        Assert.Equal(BackdropNeed.None, pictures.Backdrop);
    }

    [Fact]
    public void A_picture_is_sent_only_when_the_agreed_area_changed()
    {
        var area = new PenRegion(64, 32, 96, 80);
        using var desktop = new FakeDesktop(200, 150);
        var pictures = WholeOf(Scope(200, 150, area), desktop);
        // A black one too, as the buffer is at the start: it is the first.
        desktop.Paint(area, 0, Outside);
        AssertAll(0, Decode(Take(pictures).Jpeg).Pixels, tolerance: 4);

        // Windows says that something changed, and it was elsewhere on the monitor.
        desktop.Paint(area, 0, 0xFF12_3456);
        Assert.True(pictures.WaitForChange(out _));
        Assert.False(pictures.Draw(0, out var loss));
        Assert.Null(loss);

        desktop.Paint(area, Inside, Outside);
        AssertAll(Inside, Decode(Take(pictures).Jpeg).Pixels, tolerance: 4);
        pictures.Dispose();
    }

    [Fact]
    public void It_knows_about_a_picture_of_a_new_frame_and_nothing_about_a_moved_view()
    {
        var area = new PenRegion(0, 0, 200, 100);
        var view = new PenView(1, area, area, ViewFingers.Two);
        using var desktop = new FakeDesktop(200, 100);
        desktop.Paint((_, _) => Outside);
        using var pictures = new ScreenPictures(Scope(200, 100, area), _ => desktop, () => view);
        _ = Take(pictures);
        Assert.Null(pictures.Facts.Tiles);

        // Two pixels in 4 by 2 tiles of 64, of which the last row is 36 high.
        desktop.Paint((x, y) => (x, y) is (0, 0) or (127, 99) ? Inside : Outside);
        _ = Take(pictures);
        Assert.Equal((1, 2), (pictures.Facts.Frames, pictures.Facts.Tiles!.Value.Pieces));
        Assert.Equal(0.25, pictures.Facts.Tiles.Value.Changed01);

        // Another view on a still screen comes from no new frame of the screen.
        desktop.Result = FakeDesktop.WaitTimeout;
        view = new PenView(2, area, new PenRegion(0, 0, 100, 50), ViewFingers.Two);
        _ = Take(pictures);
        Assert.Equal(default, pictures.Facts);
    }

    [Fact]
    public void At_the_end_nothing_is_known_about_the_last_picture()
    {
        var area = new PenRegion(0, 0, 200, 100);
        using var desktop = new FakeDesktop(200, 100);
        var pictures = WholeOf(Scope(200, 100, area), desktop);
        _ = Take(pictures);
        desktop.Paint((_, _) => Inside);
        _ = Take(pictures);
        Assert.NotEqual(default, pictures.Facts);

        pictures.Dispose();

        Assert.Equal(default, pictures.Facts);
    }

    [Theory]
    [InlineData(1920, 1080, 480, 270, 960, 540, 960, 540)] // Sharper than the whole: nothing is left out.
    [InlineData(3840, 2160, 801, 501, 2880, 1620, 1920, 1080)] // Still shrunk.
    [InlineData(2160, 3840, 0, 1919, 1080, 1921, 1079, 1920)]
    public void A_moved_view_shows_only_that_part_though_the_screen_stands_still(
        int width, int height, int left, int top, int viewWidth, int viewHeight, int pictureWidth, int pictureHeight)
    {
        var area = new PenRegion(0, 0, width, height);
        var part = new PenRegion(left, top, viewWidth, viewHeight);
        var view = new PenView(8, area, area, ViewFingers.Two);
        using var desktop = new FakeDesktop(width, height);
        desktop.Paint(part, Inside, Outside);
        var agreed = Scope(width, height, area);
        var pictures = new ScreenPictures(agreed, _ => desktop, () => view);
        _ = Take(pictures);
        desktop.Result = FakeDesktop.WaitTimeout;
        Assert.False(pictures.WaitForChange(out _));

        view = new PenView(9, area, part, ViewFingers.Two);
        var (header, jpeg) = Take(pictures);

        Assert.InRange(desktop.WaitedMs, 0, 1);
        Assert.Equal(agreed.Header(9, part, (ushort)pictureWidth, (ushort)pictureHeight), header);
        var (size, pixels) = Decode(jpeg);
        Assert.Equal((pictureWidth, pictureHeight), size);
        AssertAll(Inside, pixels, tolerance: 4);
        // And then nothing until something changes.
        Assert.False(pictures.WaitForChange(out _));
        pictures.Dispose();
    }

    [Fact]
    public void A_change_beside_the_view_is_sent_only_once_the_view_goes_there()
    {
        var area = new PenRegion(0, 0, 200, 150);
        var (one, two) = (new PenRegion(0, 0, 100, 75), new PenRegion(100, 75, 100, 75));
        var view = new PenView(1, area, one, ViewFingers.Two);
        using var desktop = new FakeDesktop(200, 150);
        desktop.Paint(one, Inside, 0);
        var pictures = new ScreenPictures(Scope(200, 150, area), _ => desktop, () => view);
        _ = Take(pictures);

        desktop.Paint(one, Inside, Outside);
        Assert.True(pictures.WaitForChange(out _));
        Assert.False(pictures.Draw(0, out _));

        desktop.Result = FakeDesktop.WaitTimeout;
        view = view with { Number = 2, Shown = two };
        AssertAll(Outside, Decode(Take(pictures).Jpeg).Pixels, tolerance: 4);
        pictures.Dispose();
    }

    [Theory]
    [InlineData(1920, 1080, 960, 540)]
    [InlineData(1080, 1920, 540, 960)]
    [InlineData(200, 150, 200, 150)] // Never made larger.
    public void A_backdrop_shows_the_whole_agreed_area_and_only_that(
        int width, int height, int pictureWidth, int pictureHeight)
    {
        // Around it a bright monitor that nobody agreed to show.
        var area = new PenRegion(10, 20, width, height);
        var part = new PenRegion(10, 20, width / 2, height / 2);
        using var desktop = new FakeDesktop(width + 30, height + 40);
        desktop.Paint(area, Inside, Outside);
        var agreed = Scope(width + 30, height + 40, area);
        var view = new PenView(5, area, part, ViewFingers.Two);
        var pictures = new ScreenPictures(agreed, _ => desktop, () => view);
        IPictureSource source = pictures;
        Assert.Equal(BackdropNeed.None, source.Backdrop);
        Assert.True(pictures.WaitForChange(out _));
        Assert.Equal(BackdropNeed.None, source.Backdrop);
        Assert.True(pictures.Draw(0, out _));
        Assert.Equal(BackdropNeed.None, source.Backdrop);
        Assert.True(pictures.TryCompress(out _, out _));
        Assert.Equal(BackdropNeed.Missing, source.Backdrop);

        Assert.True(source.TryMakeBackdrop(out var header, out var jpeg));

        Assert.Equal(agreed.Header(0, area, (ushort)pictureWidth, (ushort)pictureHeight), header);
        Assert.True(agreed.Holds(header));
        var (size, pixels) = Decode(jpeg);
        Assert.Equal((pictureWidth, pictureHeight), size);
        AssertAll(Inside, pixels, tolerance: 6);
        Assert.Equal(BackdropNeed.None, source.Backdrop);
        pictures.Dispose();
    }

    [Fact]
    public void A_change_beside_the_view_makes_a_new_backdrop_and_one_that_changed_nothing_does_not()
    {
        var area = new PenRegion(0, 0, 200, 150);
        var part = new PenRegion(0, 0, 100, 75);
        using var desktop = new FakeDesktop(200, 150);
        desktop.Paint(part, Inside, 0);
        var view = new PenView(1, area, part, ViewFingers.Two);
        var pictures = new ScreenPictures(Scope(200, 150, area), _ => desktop, () => view);
        IPictureSource source = pictures;
        _ = Take(pictures);
        Assert.True(source.TryMakeBackdrop(out _, out _));

        // Windows tells of a change that can't be seen.
        Assert.True(pictures.WaitForChange(out _));
        Assert.False(pictures.Draw(0, out _));
        Assert.Equal(BackdropNeed.None, source.Backdrop);

        desktop.Paint(part, Inside, Outside);
        Assert.True(pictures.WaitForChange(out _));
        Assert.False(pictures.Draw(0, out _));
        Assert.Equal(BackdropNeed.Stale, source.Backdrop);
        Assert.True(source.TryMakeBackdrop(out _, out var jpeg));

        var pixels = Decode(jpeg).Pixels;
        Assert.InRange(pixels[^2], 250, 255);
        Assert.Equal(BackdropNeed.None, source.Backdrop);
        pictures.Dispose();
    }

    [Fact]
    public void A_view_of_the_whole_monitor_needs_no_backdrop_and_the_next_smaller_one_a_new_one()
    {
        var area = new PenRegion(0, 0, 200, 150);
        var small = new PenView(1, area, new PenRegion(0, 0, 100, 75), ViewFingers.Two);
        PenView? view = small;
        using var desktop = new FakeDesktop(200, 150);
        var pictures = new ScreenPictures(Scope(200, 150, area), _ => desktop, () => view);
        IPictureSource source = pictures;
        _ = Take(pictures);
        Assert.True(source.TryMakeBackdrop(out _, out _));

        view = small with { Number = 2, Shown = area };
        _ = Take(pictures);
        Assert.Equal(BackdropNeed.None, source.Backdrop);

        // The iPad has the last picture of the whole behind it now, and it isn't known which one that is.
        view = small with { Number = 3 };
        _ = Take(pictures);
        Assert.Equal(BackdropNeed.Missing, source.Backdrop);
        Assert.True(source.TryMakeBackdrop(out _, out _));

        // Between two smaller views it stays good.
        view = small with { Number = 4, Shown = new PenRegion(50, 50, 100, 75) };
        desktop.Result = FakeDesktop.WaitTimeout;
        _ = Take(pictures);
        Assert.Equal(BackdropNeed.None, source.Backdrop);
        pictures.Dispose();
    }

    [Fact]
    public void The_same_part_under_another_number_is_sent_again()
    {
        var area = new PenRegion(0, 0, 200, 150);
        var view = new PenView(1, area, area, ViewFingers.Two);
        using var desktop = new FakeDesktop(200, 150);
        var pictures = new ScreenPictures(Scope(200, 150, area), _ => desktop, () => view);
        Assert.Equal(1, Take(pictures).Header.View);

        desktop.Result = FakeDesktop.WaitTimeout;
        view = view with { Number = 2 };

        Assert.Equal(2, Take(pictures).Header.View);
        pictures.Dispose();
    }

    [Fact]
    public void A_moved_view_shows_nothing_of_a_lost_screen()
    {
        var area = new PenRegion(0, 0, 200, 150);
        var view = new PenView(1, area, area, ViewFingers.Two);
        using var desktop = new FakeDesktop(200, 150);
        var pictures = new ScreenPictures(Scope(200, 150, area), _ => desktop, () => view);
        _ = Take(pictures);

        desktop.Result = FakeDesktop.AccessLost;
        view = view with { Number = 2, Shown = new PenRegion(0, 0, 100, 75) };

        Assert.False(pictures.WaitForChange(out var loss));
        Assert.Equal(PictureLoss.Unknown, loss);
        Assert.False(pictures.Draw(0, out loss));
        Assert.Equal(PictureLoss.Unknown, loss);
        pictures.Dispose();
    }

    [Fact]
    public void A_picture_full_of_noise_still_fits_in_a_packet()
    {
        var random = new Random(1);
        using var desktop = new FakeDesktop(1920, 1080);
        desktop.Paint((_, _) => (uint)random.Next());
        var pictures = WholeOf(Scope(1920, 1080, new PenRegion(0, 0, 1920, 1080)), desktop);

        var (_, jpeg) = Take(pictures);

        Assert.InRange(jpeg.Length, 100_000, PictureCodec.MaxBytes - PictureCodec.HeaderBytes);
        Assert.Equal((1920, 1080), Decode(jpeg).Size);
        pictures.Dispose();
    }

    [Fact]
    public void A_lost_screen_is_told_while_waiting_and_while_drawing()
    {
        using var desktop = new FakeDesktop(200, 150);
        var pictures = WholeOf(Scope(200, 150, new PenRegion(0, 0, 200, 150)), desktop);
        Assert.True(pictures.WaitForChange(out _));
        desktop.ReleaseResult = FakeDesktop.AccessLost;

        Assert.False(pictures.Draw(0, out var loss));

        Assert.Equal(PictureLoss.Unknown, loss);
        Assert.False(pictures.WaitForChange(out loss));
        Assert.Equal(PictureLoss.Unknown, loss);
    }

    [Fact]
    public async Task Another_thread_can_clear_it_while_Windows_does_not_answer()
    {
        using var hangs = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var desktop = new FakeDesktop(200, 150);
        desktop.Paint((_, _) => Inside);
        ScreenPictures? pictures = null;
        var sender = Task.Run(
            () =>
            {
                pictures = WholeOf(Scope(200, 150, new PenRegion(1, 1, 90, 90)), desktop);
                _ = Take(pictures);
                Assert.True(pictures.TryMakeBackdrop(out _, out _));
                // Only a part is read, so the graphics card keeps all of it.
                desktop.Paint(new PenRegion(0, 0, 20, 20), Outside, Inside);
                desktop.Dirty = [new DesktopRect { Right = 20, Bottom = 20 }];
                _ = Take(pictures);
                Assert.False(desktop.IsEmpty(pictures.Capture.Own));
                Assert.False(pictures.HasNoMarks);
                Assert.True(pictures.Pixels.ContainsAnyExcept((byte)0));
                Assert.True(pictures.Jpeg.AsSpan().ContainsAnyExcept((byte)0));
                desktop.WhileWaiting = () =>
                {
                    hangs.Set();
                    release.Wait(TimeSpan.FromSeconds(10));
                };
                _ = pictures.WaitForChange(out _);
                // Before anything else, and not only at the end.
                Assert.True(desktop.IsEmpty(pictures.Capture.Own));
                pictures.Dispose();
            },
            TestContext.Current.CancellationToken);
        Assert.True(hangs.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        pictures!.Clear();

        Assert.False(sender.IsCompleted);
        AssertEmpty(pictures);
        // Only its own thread may reach the graphics card, so that copy waits for it (ADR 0023).
        Assert.False(desktop.IsEmpty(pictures.Capture.Own));
        release.Set();
        await sender;
        Assert.Single(desktop.Threads);
    }

    [Fact]
    public void A_picture_that_could_not_be_sent_is_tried_again_once_a_second_though_the_screen_stands_still()
    {
        // Black and white specks: too much for a packet at any quality.
        var random = new Random(1);
        using var desktop = new FakeDesktop(1920, 1920);
        desktop.Paint((_, _) => random.Next(2) == 0 ? 0u : 0xFF_FFFF);
        using var pictures = WholeOf(Scope(1920, 1920, new PenRegion(0, 0, 1920, 1920)), desktop);
        Assert.True(pictures.WaitForChange(out _));
        Assert.True(pictures.Draw(5_000_000, out _));
        Assert.False(pictures.TryCompress(out _, out _));
        desktop.Result = FakeDesktop.WaitTimeout;

        _ = pictures.CatchUp(5_999_999, out _);
        Assert.False(pictures.WaitForChange(out _));
        _ = pictures.CatchUp(6_000_000, out _);
        Assert.True(pictures.WaitForChange(out _));
        Assert.True(pictures.Draw(6_000_000, out _));
        Assert.False(pictures.TryCompress(out _, out _));
        // Not in a loop.
        Assert.False(pictures.WaitForChange(out _));

        _ = pictures.CatchUp(7_000_000, out _);
        desktop.Result = 0;
        desktop.Paint((_, _) => Inside);
        _ = Take(pictures);
        desktop.Result = FakeDesktop.WaitTimeout;
        _ = pictures.CatchUp(60_000_000, out _);
        Assert.False(pictures.WaitForChange(out _));
    }

    [Theory]
    [InlineData(200, 150)]
    [InlineData(2000, 150)] // Shrunk.
    public void Nothing_of_a_picture_is_left_at_the_end(int width, int height)
    {
        using var desktop = new FakeDesktop(width, height);
        desktop.Paint((_, _) => Inside);
        var pictures = WholeOf(Scope(width, height, new PenRegion(0, 0, width, height)), desktop);
        var jpeg = Take(pictures).Jpeg;
        Assert.True(pictures.TryMakeBackdrop(out _, out _));
        Assert.True(pictures.BehindView.Pixels.ContainsAnyExcept((byte)0));
        Assert.True(pictures.BehindView.Jpeg.AsSpan().ContainsAnyExcept((byte)0));
        Assert.True(pictures.Pixels.ContainsAnyExcept((byte)0));
        Assert.True(pictures.Area.AsSpan().ContainsAnyExcept((byte)0));

        pictures.Dispose();

        AssertEmpty(pictures);
        Assert.False(jpeg.Span.ContainsAnyExcept((byte)0));
        // Once more, as an end that comes from two sides does.
        pictures.Clear();
    }

    /// <summary>
    /// ADR 0023, "No old square stays": Windows, or this program, forgets a changed place, and the screen stands still from
    /// then on.
    /// </summary>
    [Theory]
    [InlineData("in the view")]
    [InlineData("beside the view")]
    [InlineData("after the view moved there")]
    public void A_forgotten_change_is_found_though_no_new_picture_of_the_screen_comes(string where)
    {
        var area = new PenRegion(0, 0, 400, 300);
        var named = new PenRegion(0, 0, 32, 32);
        var forgotten = where == "in the view" ? new PenRegion(96, 64, 32, 32) : new PenRegion(296, 214, 32, 32);
        var view = new PenView(1, area, new PenRegion(0, 0, 200, 150), ViewFingers.Two);
        using var desktop = new FakeDesktop(400, 300);
        desktop.Paint((_, _) => Inside);
        using var pictures = new ScreenPictures(Scope(400, 300, area), _ => desktop, () => view);
        _ = Take(pictures);
        Assert.True(pictures.TryMakeBackdrop(out _, out _));

        desktop.Paint((x, y) =>
            named.Contains(new PenRegion(x, y, 1, 1)) || forgotten.Contains(new PenRegion(x, y, 1, 1)) ? Outside : Inside);
        desktop.Dirty = [new DesktopRect { Right = 32, Bottom = 32 }];
        var (_, first) = Take(pictures);
        Assert.InRange(At(first, 16, 16), 250, 255);
        Assert.True(pictures.TryMakeBackdrop(out _, out _));
        desktop.Result = FakeDesktop.WaitTimeout;
        // The control: it is still missing, and nobody looks by himself.
        Assert.Equal(unchecked((byte)Inside), pictures.Area[Middle(forgotten)]);
        Assert.False(pictures.WaitForChange(out _));

        Assert.Null(pictures.CatchUp(ScreenCapture.RestUs - 1, out _));
        Assert.True(pictures.CatchUp(ScreenCapture.RestUs, out var loss));

        Assert.Null(loss);
        Assert.Equal(unchecked((byte)Outside), pictures.Area[Middle(forgotten)]);
        Assert.Equal(BackdropNeed.Stale, pictures.Backdrop);
        // The next turn waits for no new picture.
        Assert.True(pictures.WaitForChange(out _));
        Assert.InRange(desktop.WaitedMs, 0, 1);
        if (where == "after the view moved there")
            view = view with { Number = 2, Shown = new PenRegion(200, 150, 200, 150) };
        Assert.Equal(where != "beside the view", pictures.Draw(ScreenCapture.RestUs, out _));
        if (where != "beside the view")
        {
            Assert.True(pictures.TryCompress(out _, out var jpeg));
            var (left, top) = where == "in the view" ? (0, 0) : (200, 150);
            Assert.InRange(At(jpeg, forgotten.Left + 16 - left, forgotten.Top + 16 - top), 250, 255);
        }

        Assert.True(pictures.TryMakeBackdrop(out _, out var backdrop));
        Assert.InRange(At(backdrop, forgotten.Left + 16, forgotten.Top + 16), 250, 255);
        // And then nothing until something changes.
        Assert.False(pictures.WaitForChange(out _));
        Assert.Null(pictures.CatchUp(long.MaxValue, out _));

        static int Middle(PenRegion place) => (((place.Top + 16) * 400) + place.Left + 16) * 4;
    }

    [Theory]
    [InlineData(300, 200, 1)]
    [InlineData(300, 200, 2)]
    [InlineData(2_400, 130, 3)] // Shrunk.
    [InlineData(130, 2_400, 4)]
    public void Pictures_made_of_parts_equal_those_that_are_read_whole(int width, int height, int seed)
    {
        var random = new Random(seed);
        var area = new PenRegion(3, 2, width - 5, height - 4);
        var view = new PenView(1, area, area, ViewFingers.Two);
        using var partDesktop = new FakeDesktop(width, height);
        using var wholeDesktop = new FakeDesktop(width, height);
        var agreed = Scope(width, height, area);
        using var parts = new ScreenPictures(agreed, _ => partDesktop, () => view);
        using var whole = new ScreenPictures(agreed, _ => wholeDesktop, () => view);
        var pixels = new uint[width * height];
        var nowUs = 0L;
        var (found, misses) = (0, 0);
        for (var round = 0; round < 30; round++)
        {
            nowUs += 10_000;
            var changes = Enumerable.Range(0, random.Next(1, 4)).Select(_ => RandomRect()).ToList();
            foreach (var change in changes)
            {
                for (var y = change.Top; y < change.Bottom; y++)
                    pixels.AsSpan((y * width) + change.Left, change.Right - change.Left).Fill((uint)random.Next());
            }

            partDesktop.Paint((x, y) => pixels[(y * width) + x]);
            wholeDesktop.Paint((x, y) => pixels[(y * width) + x]);
            // Now and then Windows forgets one.
            partDesktop.Dirty = [.. random.Next(3) == 0 ? changes.Skip(1) : changes];
            if (random.Next(4) == 0)
            {
                var (left, top) = (random.Next(area.Width / 2), random.Next(area.Height / 2));
                view = new PenView(
                    (byte)(view.Number + 1), area,
                    new PenRegion(area.Left + left, area.Top + top, area.Width / 2, area.Height / 2), ViewFingers.Two);
            }

            Turn(whole);
            Turn(parts);
            partDesktop.Result = FakeDesktop.WaitTimeout;
            nowUs += ScreenCapture.RestUs;
            var isRight = whole.Area.AsSpan().SequenceEqual(parts.Area);
            if (parts.CatchUp(nowUs, out _) is { } hasFound)
            {
                Assert.Equal(!isRight, hasFound);
                misses += hasFound ? 1 : 0;
                found++;
                if (parts.WaitForChange(out _) && parts.Draw(nowUs, out _))
                    Assert.True(parts.TryCompress(out _, out _));
            }

            partDesktop.Result = 0;
            _ = whole.TryMakeBackdrop(out _, out _);
            _ = parts.TryMakeBackdrop(out _, out _);

            Assert.True(whole.Area.AsSpan().SequenceEqual(parts.Area), $"The area, round {round}");
            Assert.True(whole.Pixels.SequenceEqual(parts.Pixels), $"The view, round {round}");
            Assert.True(whole.BehindView.Pixels.SequenceEqual(parts.BehindView.Pixels), $"The backdrop, round {round}");
        }

        // The control: most were read in parts, which then owe the rest.
        Assert.InRange(found, 10, 29);
        Assert.InRange(misses, 1, found - 1);

        void Turn(ScreenPictures pictures)
        {
            Assert.True(pictures.WaitForChange(out _));
            if (pictures.Draw(nowUs, out var loss))
                Assert.True(pictures.TryCompress(out _, out _));
            Assert.Null(loss);
        }

        DesktopRect RandomRect()
        {
            var (left, top) = (random.Next(width), random.Next(height));
            return new DesktopRect
            {
                Left = left,
                Top = top,
                Right = left + random.Next(1, Math.Min(width - left, width / 3) + 1),
                Bottom = top + random.Next(1, Math.Min(height - top, height / 3) + 1),
            };
        }
    }

    [Fact]
    public void The_place_of_a_change_that_was_found_and_not_drawn_yet_is_cleared_too()
    {
        using var desktop = new FakeDesktop(200, 150);
        using var pictures = WholeOf(Scope(200, 150, new PenRegion(0, 0, 200, 150)), desktop);
        _ = Take(pictures);
        Assert.True(pictures.TryMakeBackdrop(out _, out _));
        desktop.Paint(new PenRegion(0, 0, 20, 20), Outside, 0);
        desktop.Dirty = [new DesktopRect { Left = 100, Right = 120, Bottom = 20 }];
        Assert.True(pictures.WaitForChange(out _));
        Assert.False(pictures.Draw(0, out _));
        Assert.True(pictures.HasNoMarks);
        Assert.True(pictures.CatchUp(ScreenCapture.RestUs, out _));
        // The control.
        Assert.False(pictures.HasNoMarks);

        pictures.Clear();

        AssertEmpty(pictures);
    }

    [Fact]
    public void A_screen_that_is_lost_while_all_is_read_again_is_told()
    {
        using var desktop = new FakeDesktop(200, 150);
        using var pictures = WholeOf(Scope(200, 150, new PenRegion(0, 0, 200, 150)), desktop);
        _ = Take(pictures);
        desktop.Paint(new PenRegion(0, 0, 20, 20), Outside, 0);
        desktop.Dirty = [new DesktopRect { Right = 20, Bottom = 20 }];
        _ = Take(pictures);
        desktop.MapResult = unchecked((int)0x887A_0005); // DXGI_ERROR_DEVICE_REMOVED

        Assert.Null(pictures.CatchUp(ScreenCapture.RestUs, out var loss));

        Assert.Equal(PictureLoss.Unknown, loss);
    }

    /// <summary>The blue of one pixel, which is 0x40 in <see cref="Inside"/> and 0xFF in <see cref="Outside"/>.</summary>
    private static byte At(ReadOnlyMemory<byte> jpeg, int x, int y)
    {
        var (size, pixels) = Decode(jpeg);
        return pixels[((y * size.Width) + x) * 4];
    }

    [Fact]
    public void The_question_says_that_it_is_the_real_screen_with_all_that_is_on_it()
    {
        Assert.StartsWith("This is your real screen", ScreenPictures.WhatItShows, StringComparison.Ordinal);
        Assert.All(
            ["other programs' windows", "messages", "passwords"],
            seen => Assert.Contains(seen, ScreenPictures.WhatItShows, StringComparison.Ordinal));
        Assert.DoesNotContain("made-up", ScreenPictures.WhatItShows, StringComparison.Ordinal);
    }

    /// <summary>Pictures of a view that is all of the agreed area.</summary>
    private static ScreenPictures WholeOf(MirrorScope agreed, FakeDesktop desktop)
    {
        var view = new PenView(1, agreed.Area, agreed.Area, ViewFingers.Two);
        return new ScreenPictures(agreed, _ => desktop, () => view);
    }

    private static MirrorScope Scope(int width, int height, PenRegion area) =>
        new(new MonitorPlace("one", new PenRegion(0, 0, width, height), 0), area);

    private static (PictureHeader Header, ReadOnlyMemory<byte> Jpeg) Take(ScreenPictures pictures)
    {
        Assert.True(pictures.WaitForChange(out _));
        Assert.True(pictures.Draw(0, out var loss));
        Assert.Null(loss);
        Assert.True(pictures.TryCompress(out var header, out var jpeg));
        return (header, jpeg);
    }

    private static ((int Width, int Height) Size, byte[] Pixels) Decode(ReadOnlyMemory<byte> jpeg)
    {
        var frame = new JpegBitmapDecoder(
            new MemoryStream(jpeg.ToArray()), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        var bitmap = new FormatConvertedBitmap(frame, PixelFormats.Bgr32, null, 0);
        var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
        bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        return ((bitmap.PixelWidth, bitmap.PixelHeight), pixels);
    }

    private static void AssertAll(uint colour, ReadOnlySpan<byte> pixels, int tolerance)
    {
        Assert.NotEqual(0, pixels.Length);
        var worst = 0;
        for (var i = 0; i < pixels.Length; i++)
        {
            // The fourth byte of a pixel means nothing.
            if (i % 4 != 3)
                worst = Math.Max(worst, Math.Abs(pixels[i] - (byte)(colour >> (i % 4 * 8))));
        }

        Assert.InRange(worst, 0, tolerance);
    }

    private static void AssertEmpty(ScreenPictures pictures)
    {
        Assert.True(pictures.HasNoMarks);
        Assert.False(pictures.Area.AsSpan().ContainsAnyExcept((byte)0));
        Assert.False(pictures.Pixels.ContainsAnyExcept((byte)0));
        Assert.False(pictures.Jpeg.AsSpan().ContainsAnyExcept((byte)0));
        Assert.False(pictures.BehindView.Pixels.ContainsAnyExcept((byte)0));
        Assert.False(pictures.BehindView.Jpeg.AsSpan().ContainsAnyExcept((byte)0));
    }
}
#endif
