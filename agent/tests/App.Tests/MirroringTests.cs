#if DEBUG
using System.IO;
using System.Windows.Media.Imaging;
using Umbrapen.Core.Delay;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>The made-up pictures, the start option and the timings in the window.</summary>
public sealed class MirroringTests
{
    private const long Second = 1_000_000;

    private static readonly PenRegion Monitor = new(0, 0, 2560, 1440);
    private static readonly MirrorScope Whole = new(new MonitorPlace("one", Monitor, 0), Monitor);

    [Fact]
    public void A_made_up_picture_says_that_it_is_of_the_agreed_area()
    {
        var agreed = Whole with { Area = new PenRegion(640, 360, 1280, 720) };
        using var pictures = new MadeUpPictures(agreed, () => null);

        Assert.True(pictures.Draw(0, out var loss));
        Assert.True(pictures.TryCompress(out var header, out _));

        Assert.Null(loss);
        Assert.Equal(new PictureHeader(0, 1920, 1080, 0.25f, 0.25f, 0.75f, 0.75f), header);
    }

    [Fact]
    public void A_moved_view_shows_that_part_of_the_page_also_while_it_stands_still()
    {
        PenView? view = null;
        using var pictures = new MadeUpPictures(Whole, () => view);
        Assert.True(pictures.Draw(0, out _));
        Assert.False(pictures.Draw(21 * Second, out _));

        view = new PenView(4, Monitor, Monitor, new PenRegion(640, 360, 1280, 720));

        Assert.True(pictures.Draw(21 * Second, out _));
        Assert.True(pictures.TryCompress(out var header, out var jpeg));
        Assert.Equal(new PictureHeader(4, 960, 540, 0.25f, 0.25f, 0.75f, 0.75f), header);
        var frame = new JpegBitmapDecoder(
            new MemoryStream(jpeg.ToArray()), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        Assert.Equal((960, 540), (frame.PixelWidth, frame.PixelHeight));
        Assert.False(pictures.Draw(22 * Second, out _));
    }

    [Fact]
    public void A_made_up_picture_is_a_jpeg_of_1920_by_1080_that_fits_in_a_packet()
    {
        using var pictures = new MadeUpPictures(Whole, () => null);

        Assert.True(pictures.Draw(0, out _));
        Assert.True(pictures.TryCompress(out var header, out var jpeg));

        Assert.Equal(new PictureHeader(0, 1920, 1080, 0, 0, 1, 1), header);
        // About what was measured for ADR 0016 (336 KB), so that opening one costs what it would.
        Assert.InRange(jpeg.Length, 280_000, 400_000);
        var decoded = new JpegBitmapDecoder(
            new MemoryStream(jpeg.ToArray()), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Assert.Equal((1920, 1080), (decoded.Frames[0].PixelWidth, decoded.Frames[0].PixelHeight));
    }

    [Fact]
    public void The_picture_moves_for_a_while_and_then_stays_still()
    {
        using var pictures = new MadeUpPictures(Whole, () => null);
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
    public async Task It_is_made_on_a_thread_that_has_no_window()
    {
        var length = 0;
        var thread = new Thread(() =>
        {
            using var pictures = new MadeUpPictures(Whole, () => null);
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
        var pictures = new MadeUpPictures(Whole, () => null);
        Assert.True(pictures.Draw(0, out _));
        Assert.True(pictures.TryCompress(out _, out var jpeg));
        var buffers = pictures.Buffers;
        Assert.All(buffers, buffer => Assert.True(buffer.AsSpan().ContainsAnyExcept((byte)0)));

        pictures.Dispose();

        Assert.All(buffers, buffer => Assert.False(buffer.AsSpan().ContainsAnyExcept((byte)0)));
        Assert.False(jpeg.Span.ContainsAnyExcept((byte)0));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Mirroring_stays_off_when_Windows_would_keep_pictures_in_crash_reports(bool isLeftOut)
    {
        var (isOn, told) = (false, new List<string>());

        AgentWiring.TurnOnMirroring(() => isLeftOut, () => isOn = true, told.Add);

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
        Assert.Contains("Mirroring stopped (InvalidOperationException)", notice, StringComparison.Ordinal);
        Assert.DoesNotContain("secret detail", notice, StringComparison.Ordinal);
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
    public void A_new_area_is_looked_at_before_the_pen_can_go_there()
    {
        var steps = new List<string>();
        var reach = new PenReach(() => Whole.Monitor, Monitor);
        Assert.Null(reach.Now());
        var choose = AgentWiring.EndsPicturesFirst(
            reach, () => steps.Add($"look at {reach.Now()?.Area.Width}"), chosen => steps.Add($"pen {chosen.Area.Width}"));

        choose(PenSettings.Default with { Area = DrawingArea.Centred(0.5) });

        Assert.Equal(["look at 1280", "pen 0.5"], steps);
    }

    [Fact]
    public void The_pens_reach_is_unknown_when_Windows_does_not_say()
    {
        var reach = new PenReach(() => null, Monitor);
        reach.Choose(DrawingArea.Whole);

        Assert.Null(reach.Now());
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
            _ => fine,
        };

        Assert.Equal((SignFault)expected, facts.Fault);
    }

    [Fact]
    public void The_window_shows_the_mirroring_times_and_no_file_holds_them()
    {
        var timings = new MirrorTimings();
        var model = new DelayModel(
            new DelayStats(), new DelayFiles(Path.GetTempPath(), TimeProvider.System, _ => { }),
            mirrorTimes: timings.Text);
        var changed = new List<string?>();
        model.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.Equal("", model.MirrorText);
        timings.Add(MirrorStage.Compress, 12_000);

        model.Refresh();

        Assert.Contains("Compress: p50 12.0", model.MirrorText, StringComparison.Ordinal);
        Assert.Contains(nameof(DelayModel.MirrorText), changed);
        Assert.DoesNotContain("Compress", model.Write(new DateOnly(2027, 1, 1)), StringComparison.Ordinal);
    }
}
#endif
