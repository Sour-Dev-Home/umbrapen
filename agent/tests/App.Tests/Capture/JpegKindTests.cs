#if DEBUG
using System.IO;
using System.Windows.Media.Imaging;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App.Tests.Capture;

/// <summary>
/// The iPad's app takes only a baseline JPEG (<c>swift/Sources/Umbrapen/Mirroring/JpegSize.swift</c>), so the agent may make
/// no other kind. The marker layout is that of ITU-T T.81, annex B.
/// </summary>
public sealed class JpegKindTests
{
    private const byte Baseline = 0xC0;
    private const byte Scan = 0xDA;
    private const byte End = 0xD9;

    [Theory]
    [InlineData(1920, 1080, 75, false)] // A picture of the view.
    [InlineData(960, 540, 60, false)] // A backdrop.
    [InlineData(1920, 1080, 100, true)] // Too large at first, so it is made again with a lower quality.
    [InlineData(33, 1, 75, true)]
    public void A_picture_of_the_screen_is_a_baseline_jpeg_with_one_scan(int width, int height, int quality, bool isNoise)
    {
        var picture = new PictureJpeg(width, height, quality);
        if (isNoise)
            new Random(1).NextBytes(picture.Pixels);

        Assert.True(picture.TryMake(width, height, out var jpeg));

        AssertBaseline(jpeg.Span);
    }

    [Fact]
    public void Pieces_are_baseline_jpegs_of_their_own_size_one_after_another()
    {
        var picture = new PictureJpeg(1000, 700);
        new Random(1).NextBytes(picture.Pixels);

        Assert.True(picture.TryMakePart(new PenRegion(64, 128, 192, 64), 0, out var first));
        var before = picture.Bytes.AsSpan(0, first).ToArray();
        // At the right and lower edge of the picture a tile is cut.
        Assert.True(picture.TryMakePart(new PenRegion(960, 640, 40, 60), first, out var second));

        Assert.Equal(before, picture.Bytes.AsSpan(0, first).ToArray());
        AssertPiece(picture.Bytes.AsSpan(0, first), 192, 64);
        AssertPiece(picture.Bytes.AsSpan(first, second), 40, 60);
        Assert.False(picture.Bytes.AsSpan(first + second).ContainsAnyExcept((byte)0));

        static void AssertPiece(ReadOnlySpan<byte> jpeg, int width, int height)
        {
            AssertBaseline(jpeg);
            var decoded = new JpegBitmapDecoder(
                new MemoryStream(jpeg.ToArray()), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            Assert.Equal((width, height), (decoded.PixelWidth, decoded.PixelHeight));
        }
    }

    [Fact]
    public void A_piece_that_does_not_fit_is_refused_and_leaves_what_is_before_it()
    {
        var picture = new PictureJpeg(640, 640);
        new Random(1).NextBytes(picture.Pixels);
        var at = picture.Bytes.Length - 1_000;
        picture.Bytes.AsSpan(0, at).Fill(0xAB);

        Assert.False(picture.TryMakePart(new PenRegion(0, 0, 640, 640), at, out var length));

        Assert.Equal(0, length);
        Assert.False(picture.Bytes.AsSpan(0, at).ContainsAnyExcept((byte)0xAB));
    }

    [Fact]
    public void A_made_up_picture_and_its_backdrop_are_too()
    {
        var monitor = new PenRegion(0, 0, 2560, 1440);
        var view = new PenView(4, monitor, new PenRegion(640, 360, 1280, 720), ViewFingers.Two);
        using var pictures = new MadeUpPictures(new MirrorScope(new MonitorPlace("one", monitor, 0), monitor), () => view);
        Assert.True(pictures.Draw(0, out _));
        Assert.True(pictures.TryCompress(out _, out var jpeg));
        AssertBaseline(jpeg.Span);

        Assert.True(pictures.TryMakeBackdrop(out _, out var backdrop));
        AssertBaseline(backdrop.Span);
    }

    private static void AssertBaseline(ReadOnlySpan<byte> jpeg)
    {
        var markers = Markers(jpeg);
        // Every frame header, but for the Huffman tables, a reserved one and the arithmetic conditioning.
        Assert.Equal([Baseline], markers.Where(marker => marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC)));
        Assert.Single(markers, Scan);
        Assert.Equal(End, markers[^1]);
    }

    /// <summary>All markers after the first, but for the restarts inside a scan.</summary>
    private static List<byte> Markers(ReadOnlySpan<byte> jpeg)
    {
        Assert.True(jpeg.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8]));
        List<byte> markers = [];
        var at = 2;
        while (at < jpeg.Length)
        {
            Assert.Equal(0xFF, jpeg[at]);
            var marker = jpeg[at + 1];
            markers.Add(marker);
            at += 2;
            if (marker == End)
                break;
            at += (jpeg[at] << 8) | jpeg[at + 1];
            // The scan's data goes on to the next marker. In it, 0xFF stands only before a 0 or a restart.
            while (marker == Scan && (jpeg[at] != 0xFF || jpeg[at + 1] is 0 or (>= 0xD0 and <= 0xD7)))
                at++;
        }

        // The app refuses a JPEG with anything after its end marker, and closes the connection.
        Assert.Equal(jpeg.Length, at);
        return markers;
    }
}
#endif
