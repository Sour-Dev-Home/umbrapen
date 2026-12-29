#if DEBUG
using System.IO;
using System.Windows.Media.Imaging;
using Umbrapen.Core.Delay;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>The made-up pictures, the start option and the timings in the window.</summary>
public sealed class MirroringTests
{
    private const long Second = 1_000_000;

    private static readonly PenRegion Monitor = new(0, 0, 2560, 1440);
    private static readonly MirrorScope Whole = new(new MonitorPlace("one", Monitor, 0), Monitor);

    private static readonly PenView AllOfIt = new(1, Monitor, Monitor);

    [Fact]
    public void A_made_up_picture_says_that_it_is_of_the_agreed_area()
    {
        var agreed = Whole with { Area = new PenRegion(640, 360, 1280, 720) };
        var view = AllOfIt with { Shown = agreed.Area };
        using var pictures = new MadeUpPictures(agreed, () => view);

        Assert.True(pictures.Draw(0, out var loss));
        Assert.True(pictures.TryCompress(out var header, out _));

        Assert.Null(loss);
        Assert.Equal(new PictureHeader(1, 1920, 1080, 0.25f, 0.25f, 0.75f, 0.75f), header);
    }

    [Fact]
    public void Without_a_known_view_no_picture_is_made_up_until_there_is_one()
    {
        PenView? view = null;
        using var pictures = new MadeUpPictures(Whole, () => view);
        Assert.False(pictures.Draw(0, out _));
        Assert.Equal(BackdropNeed.None, pictures.Backdrop);

        view = AllOfIt;

        Assert.True(pictures.Draw(21 * Second, out _));
        view = null;
        Assert.False(pictures.Draw(21 * Second, out _));
    }

    [Fact]
    public void A_moved_view_shows_that_part_of_the_page_also_while_it_stands_still()
    {
        var view = AllOfIt;
        using var pictures = new MadeUpPictures(Whole, () => view);
        Assert.True(pictures.Draw(0, out _));
        Assert.False(pictures.Draw(21 * Second, out _));

        view = new PenView(4, Monitor, new PenRegion(640, 360, 1280, 720));

        Assert.True(pictures.Draw(21 * Second, out _));
        Assert.True(pictures.TryCompress(out var header, out var jpeg));
        Assert.Equal(new PictureHeader(4, 960, 540, 0.25f, 0.25f, 0.75f, 0.75f), header);
        var frame = new JpegBitmapDecoder(
            new MemoryStream(jpeg.ToArray()), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        Assert.Equal((960, 540), (frame.PixelWidth, frame.PixelHeight));
        Assert.False(pictures.Draw(22 * Second, out _));
    }

    [Fact]
    public void A_made_up_backdrop_is_the_whole_page_made_smaller()
    {
        PenView? view = new(4, Monitor, new PenRegion(640, 360, 1280, 720));
        using var pictures = new MadeUpPictures(Whole, () => view);
        IPictureSource source = pictures;
        Assert.True(pictures.Draw(0, out _));
        Assert.True(pictures.TryCompress(out _, out _));
        Assert.Equal(BackdropNeed.Missing, source.Backdrop);

        Assert.True(source.TryMakeBackdrop(out var header, out var jpeg));

        Assert.Equal(new PictureHeader(0, 960, 540, 0, 0, 1, 1), header);
        // Under half of a whole picture at 1920 by 1080.
        Assert.InRange(jpeg.Length, 10_000, 140_000);
        Assert.Equal(BackdropNeed.None, source.Backdrop);
        Assert.True(pictures.Draw(Second, out _));
        Assert.Equal(BackdropNeed.Stale, source.Backdrop);

        view = view with { Number = 5, Shown = Monitor };
        Assert.True(pictures.Draw(Second, out _));
        Assert.Equal(BackdropNeed.None, source.Backdrop);
    }

    [Fact]
    public void A_made_up_picture_is_a_jpeg_of_1920_by_1080_that_fits_in_a_packet()
    {
        using var pictures = new MadeUpPictures(Whole, () => AllOfIt);

        Assert.True(pictures.Draw(0, out _));
        Assert.True(pictures.TryCompress(out var header, out var jpeg));

        Assert.Equal(new PictureHeader(1, 1920, 1080, 0, 0, 1, 1), header);
        // About what was measured for ADR 0016 (336 KB), so that opening one costs what it would.
        Assert.InRange(jpeg.Length, 280_000, 400_000);
        var decoded = new JpegBitmapDecoder(
            new MemoryStream(jpeg.ToArray()), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Assert.Equal((1920, 1080), (decoded.Frames[0].PixelWidth, decoded.Frames[0].PixelHeight));
    }

    [Fact]
    public void The_picture_moves_for_a_while_and_then_stays_still()
    {
        using var pictures = new MadeUpPictures(Whole, () => AllOfIt);
        Assert.True(pictures.Draw(100 * Second, out _));
        Assert.True(pictures.TryCompress(out _, out var first));
        var before = first.ToArray();

        Assert.True(pictures.Draw(101 * Second, out _));
        Assert.True(pictures.TryCompress(out _, out var moved));
        Assert.False(before.AsSpan().SequenceEqual(moved.Span));

        // 20 s moving, 5 s still, and again.
        Assert.True(pictures.Draw((120 * Second) - 1, out _));
        Assert.False(pictures.Draw(120 * Second, out _));
        Assert.False(pictures.Draw(124 * Second, out _));
        Assert.True(pictures.Draw(125 * Second, out _));
    }

    [Fact]
    public void Only_the_moving_square_goes_after_a_whole_made_up_picture()
    {
        using var pictures = new MadeUpPictures(Whole, () => AllOfIt);
        Assert.True(pictures.Draw(0, out _));
        Assert.False(pictures.TryCompressTiles(out _, out _, out _));
        Assert.True(pictures.TryCompress(out _, out var whole));
        var wholeBytes = whole.Length;
        pictures.Sealed(true);

        Assert.True(pictures.Draw(Second / 60, out _));
        Assert.True(pictures.TryCompressTiles(out var header, out var pieces, out var data));

        Assert.Equal(new PictureHeader(1, 1920, 1080, 0, 0, 1, 1), header);
        Assert.InRange(data.Length, 1, wholeBytes / 3);
        // The square is from pixel 420 to 660 down, so in the rows of tiles 6 to 10.
        Assert.All(pieces.ToArray(), piece => Assert.True(piece.Row >= 6 && piece.Row + piece.Rows <= 11));
        Assert.Equal(data.Length, pieces.ToArray().Sum(piece => piece.Length));
    }

    [Fact]
    public void A_made_up_picture_that_was_refused_goes_again_whole_while_it_stands_still()
    {
        using var pictures = new MadeUpPictures(Whole, () => AllOfIt);
        Assert.True(pictures.Draw(0, out _));
        Assert.True(pictures.TryCompress(out _, out _));
        pictures.Sealed(false);

        Assert.True(pictures.Draw(21 * Second, out _));
        Assert.False(pictures.TryCompressTiles(out _, out _, out _));
        Assert.True(pictures.TryCompress(out _, out _));
        pictures.Sealed(true);
        Assert.False(pictures.Draw(21 * Second, out _));
    }

    [Fact]
    public async Task It_is_made_on_a_thread_that_has_no_window()
    {
        var length = 0;
        var thread = new Thread(() =>
        {
            using var pictures = new MadeUpPictures(Whole, () => AllOfIt);
            if (pictures.Draw(0, out _) && pictures.TryCompress(out _, out var jpeg))
                length = jpeg.Length;
        });

        thread.Start();
        await Task.Run(thread.Join, TestContext.Current.CancellationToken);

        Assert.NotEqual(0, length);
    }

    [Fact]
    public void Nothing_of_a_picture_is_left_at_the_end()
    {
        var pictures = new MadeUpPictures(Whole, () => AllOfIt);
        Assert.True(pictures.Draw(0, out _));
        Assert.True(pictures.TryCompress(out _, out var jpeg));
        Assert.True(pictures.TryMakeBackdrop(out _, out _));
        var buffers = pictures.Buffers;
        Assert.All(buffers, buffer => Assert.True(buffer.AsSpan().ContainsAnyExcept((byte)0)));

        pictures.Dispose();

        // As they were, and asked again: the last two are WPF's memory, so the list has only copies of them.
        Assert.All(buffers.SkipLast(2), buffer => Assert.False(buffer.AsSpan().ContainsAnyExcept((byte)0)));
        Assert.All(pictures.Buffers, buffer => Assert.False(buffer.AsSpan().ContainsAnyExcept((byte)0)));
        Assert.False(jpeg.Span.ContainsAnyExcept((byte)0));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Mirroring_stays_off_when_Windows_would_keep_pictures_in_crash_reports(bool isLeftOut)
    {
        var (isOn, told) = (false, new List<string>());

        // Only Windows makes a yes; the default is a refusal.
        var answer = isLeftOut ? CrashReports.LeaveOutHeap() : default;
        Assert.Equal(isLeftOut, answer.IsHeapLeftOut);

        AgentWiring.TurnOnMirroring(answer, () => isOn = true, told.Add);

        Assert.Equal(isLeftOut, isOn);
        Assert.Equal(isLeftOut ? [] : [AgentWiring.NoMirroring], told);
    }

    [Theory]
    [InlineData(true, "Umbrapen.exe", "--mirror-test")]
    [InlineData(false, "Umbrapen.exe")]
    [InlineData(false, "Umbrapen.exe", "--mirror")]
    [InlineData(false, "Umbrapen.exe", "--Mirror-Test")]
    [InlineData(false, "--mirror-test")] // The first is the program's own name.
    public void Mirroring_is_on_only_with_its_start_option(bool expected, params string[] arguments) =>
        Assert.Equal(expected, MirrorOption.IsAsked(arguments));

    [Theory]
    [InlineData(true, "Umbrapen.exe", "--mirror-screen")]
    [InlineData(false, "Umbrapen.exe")]
    [InlineData(false, "Umbrapen.exe", "--mirror")]
    [InlineData(false, "Umbrapen.exe", "--Mirror-Screen")]
    [InlineData(false, "Umbrapen.exe", "--mirror-test")]
    [InlineData(false, "Umbrapen.exe", "--mirror-screen", "--mirror-test")] // Asked for both: the harmless one.
    [InlineData(false, "--mirror-screen")]
    public void The_real_screen_is_captured_only_with_an_option_of_its_own(bool expected, params string[] arguments) =>
        Assert.Equal(expected, MirrorOption.IsScreenAsked(arguments));

    [Fact]
    public void A_failure_of_mirroring_has_a_notice_of_its_own()
    {
        var told = new List<string>();

        AgentWiring.MirrorFailures(told.Add)(new InvalidOperationException("secret detail"));

        var notice = Assert.Single(told);
        Assert.StartsWith("Mirroring stopped because of a problem.", notice, StringComparison.Ordinal);
        Assert.DoesNotContain("secret detail", notice, StringComparison.Ordinal);
        PlainWordsTests.AssertPlain(notice);
    }

    [Fact]
    public void Every_loss_of_the_picture_has_words_of_its_own()
    {
        var told = new List<string>();
        var tell = AgentWiring.MirrorLosses(told.Add);

        foreach (var loss in Enum.GetValues<PictureLoss>())
            tell(loss);

        Assert.Equal(Enum.GetValues<PictureLoss>().Length, told.Distinct().Count());
        Assert.Contains("without saying why", told[0], StringComparison.Ordinal);
        Assert.All(told, notice => Assert.StartsWith("Mirroring stopped, because ", notice, StringComparison.Ordinal));
    }

    [Fact]
    public void The_pen_reaches_the_whole_of_its_monitor_and_nothing_known_when_Windows_does_not_say()
    {
        MonitorPlace? now = Whole.Monitor;
        var reach = AgentWiring.PenReach(() => now, Monitor);
        Assert.Equal(Whole, reach());

        now = null;

        Assert.Null(reach());
    }

    // What Windows says about the sign's window. That it is what the user sees is checked by hand (agent/README.md).
    [Theory]
    [InlineData((int)SignFault.None, "")]
    [InlineData((int)SignFault.Hidden, "hidden")]
    [InlineData((int)SignFault.Minimised, "minimised")]
    [InlineData((int)SignFault.NotOnTop, "not on top")]
    [InlineData((int)SignFault.Cloaked, "cloaked")]
    [InlineData((int)SignFault.Unknown, "no answer about cloaking")]
    [InlineData((int)SignFault.Unknown, "no sign")]
    [InlineData((int)SignFault.Unknown, "no monitor")]
    [InlineData((int)SignFault.OffTheMonitor, "a pixel left")]
    [InlineData((int)SignFault.OffTheMonitor, "a pixel above")]
    [InlineData((int)SignFault.OffTheMonitor, "a pixel right")]
    [InlineData((int)SignFault.OffTheMonitor, "another monitor")]
    [InlineData((int)SignFault.Hidden, "hidden and cloaked")]
    [InlineData((int)SignFault.None, "where it was put")]
    [InlineData((int)SignFault.Elsewhere, "a pixel from where it was put")]
    [InlineData((int)SignFault.Elsewhere, "another size than it had there")]
    [InlineData((int)SignFault.OffTheMonitor, "put off the monitor")]
    public void The_sign_is_fine_only_when_everything_Windows_says_is(int expected, string change)
    {
        var fine = new SignFacts(true, false, true, false, new PenRegion(1080, 0, 400, 50), Monitor);

        var facts = change switch
        {
            "hidden" => fine with { IsVisible = false },
            "minimised" => fine with { IsMinimised = true },
            "not on top" => fine with { IsOnTop = false },
            "cloaked" => fine with { IsCloaked = true },
            "no answer about cloaking" => fine with { IsCloaked = null },
            "no sign" => fine with { Sign = null },
            "no monitor" => fine with { Monitor = null },
            "a pixel left" => fine with { Sign = new PenRegion(-1, 0, 400, 50) },
            "a pixel above" => fine with { Sign = new PenRegion(1080, -1, 400, 50) },
            "a pixel right" => fine with { Sign = new PenRegion(2161, 0, 400, 50) },
            "another monitor" => fine with { Sign = new PenRegion(2960, 0, 400, 50) },
            "hidden and cloaked" => fine with { IsVisible = false, IsCloaked = true },
            "where it was put" => fine with { Asked = fine.Sign },
            "a pixel from where it was put" => fine with { Asked = new PenRegion(1081, 0, 400, 50) },
            "another size than it had there" => fine with { Asked = new PenRegion(1080, 0, 100, 50) },
            "put off the monitor" => fine with { Sign = new PenRegion(-1, 0, 400, 50), Asked = new PenRegion(-1, 0, 400, 50) },
            _ => fine,
        };

        Assert.Equal((SignFault)expected, facts.Fault);
    }

    [Fact]
    public void The_window_and_the_file_show_the_mirroring_figures_and_start_again_clears_them()
    {
        var timings = new MirrorTimings();
        var model = new DelayModel(
            new DelayStats(), new DelayFiles(Path.GetTempPath(), TimeProvider.System, _ => { }),
            mirror: timings);
        var changed = new List<string?>();
        model.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.Null(model.MirrorText);
        Assert.DoesNotContain("Mirroring", model.Write(new DateOnly(2027, 1, 1)), StringComparison.Ordinal);
        timings.Add(MirrorStage.Compress, 12_000);
        timings.Skip(MirrorSkip.NoRoom);

        model.Refresh();

        Assert.Contains("Compress: p50 12.0", model.MirrorText, StringComparison.Ordinal);
        Assert.Contains(nameof(DelayModel.MirrorText), changed);
        // All of it, at the end.
        Assert.Equal(timings.Text(), model.MirrorText);
        Assert.EndsWith($"\n\n{timings.Text()}\n", model.Write(new DateOnly(2027, 1, 1)), StringComparison.Ordinal);

        model.StartAgain();

        Assert.Equal("", timings.Text());
        Assert.Null(model.MirrorText);
        Assert.DoesNotContain("Mirroring", model.Write(new DateOnly(2027, 1, 1)), StringComparison.Ordinal);
    }
}
#endif
