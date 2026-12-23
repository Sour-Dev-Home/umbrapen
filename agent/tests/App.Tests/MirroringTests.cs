#if DEBUG
using System.IO;
using System.Windows.Media.Imaging;
using Umbrapen.Core.Delay;
using Umbrapen.Core.Protocol;

namespace Umbrapen.App.Tests;

/// <summary>The made-up pictures, the start option and the timings in the window.</summary>
public sealed class MirroringTests
{
    private const long Second = 1_000_000;

    [Fact]
    public void A_made_up_picture_is_a_jpeg_of_1920_by_1080_that_fits_in_a_packet()
    {
        using var pictures = new MadeUpPictures();

        Assert.True(pictures.Draw(0));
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
        using var pictures = new MadeUpPictures();
        Assert.True(pictures.Draw(100 * Second));
        Assert.True(pictures.TryCompress(out _, out var first));
        var before = first.ToArray();

        Assert.True(pictures.Draw(101 * Second));
        Assert.True(pictures.TryCompress(out _, out var moved));
        Assert.False(before.AsSpan().SequenceEqual(moved.Span));

        // 20 s moving, 5 s still, and again.
        Assert.True(pictures.Draw((120 * Second) - 1));
        Assert.False(pictures.Draw(120 * Second));
        Assert.False(pictures.Draw(124 * Second));
        Assert.True(pictures.Draw(125 * Second));
    }

    [Fact]
    public async Task It_is_made_on_a_thread_that_has_no_window()
    {
        var length = 0;
        var thread = new Thread(() =>
        {
            using var pictures = new MadeUpPictures();
            if (pictures.Draw(0) && pictures.TryCompress(out _, out var jpeg))
                length = jpeg.Length;
        });

        thread.Start();
        await Task.Run(thread.Join, TestContext.Current.CancellationToken);

        Assert.NotEqual(0, length);
    }

    [Fact]
    public void Nothing_of_a_picture_is_left_at_the_end()
    {
        var pictures = new MadeUpPictures();
        Assert.True(pictures.Draw(0));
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
