#if DEBUG
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App;

/// <summary>
/// Pictures that this program draws itself, to try the picture connection (ADR 0016, step 2): a page of made-up
/// writing with a square that moves for 20 s and stands still for 5. Nothing here looks at the screen or at a window.
/// </summary>
internal sealed class MadeUpPictures : IPictureSource
{
    private const int Width = 1920;
    private const int Height = 1080;
    private const int BytesPerPixel = 4;
    private const int Stride = Width * BytesPerPixel;
    private const int Quality = 75; // As measured for ADR 0016.

    // The made-up writing: lines of specks, which compress about as badly as a screen full of text.
    private const int LineEveryPx = 24;
    private const int LineHeightPx = 12;
    private const int SpeckPx = 2;
    private const int OneSpeckIn = 32; // For about the 336 KB a picture that was measured for ADR 0016.

    private const int SquarePx = 240;
    private const int SquareTopPx = (Height - SquarePx) / 2;
    private const int SquarePxPerSecond = 480;
    private const long MovingUs = 20_000_000;
    private const long StillUs = 5_000_000;

    private readonly byte[] _page = new byte[Stride * Height];
    private readonly byte[] _pixels = new byte[Stride * Height];
    private readonly MemoryStream _jpeg = new(PictureCodec.MaxBytes);
    private long? _startUs;

    public MadeUpPictures()
    {
        WritePage();
        _page.CopyTo(_pixels.AsSpan());
    }

    public bool Draw(long nowUs)
    {
        _startUs ??= nowUs;
        var intoUs = (nowUs - _startUs.Value) % (MovingUs + StillUs);
        if (intoUs >= MovingUs)
            return false;

        // The square's rows are put back, and drawn again further right.
        _page.AsSpan(SquareTopPx * Stride, SquarePx * Stride).CopyTo(_pixels.AsSpan(SquareTopPx * Stride));
        var left = (int)(intoUs * SquarePxPerSecond / 1_000_000 % (Width - SquarePx));
        for (var y = SquareTopPx; y < SquareTopPx + SquarePx; y++)
            _pixels.AsSpan((y * Stride) + (left * BytesPerPixel), SquarePx * BytesPerPixel).Fill(0x60);
        return true;
    }

    public bool TryCompress(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg)
    {
        var bitmap = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgr32, null, _pixels, Stride);
        var encoder = new JpegBitmapEncoder { QualityLevel = Quality };
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        _jpeg.SetLength(0);
        encoder.Save(_jpeg);
        picture = new PictureHeader(0, Width, Height, 0, 0, 1, 1);
        jpeg = _jpeg.GetBuffer().AsMemory(0, (int)_jpeg.Length);
        return true;
    }

    public void Dispose()
    {
        Array.Clear(_page);
        Array.Clear(_pixels);
        Array.Clear(_jpeg.GetBuffer());
        _jpeg.Dispose();
    }

    private void WritePage()
    {
        _page.AsSpan().Fill(0xF0);
        // A fixed seed: the same page every time, so that two runs can be compared.
        var random = new Random(1);
        for (var y = 0; y < Height; y += SpeckPx)
        {
            if (y % LineEveryPx >= LineHeightPx)
                continue;
            for (var x = 0; x < Width; x += SpeckPx)
            {
                if (random.Next(OneSpeckIn) != 0)
                    continue;
                for (var row = y; row < y + SpeckPx; row++)
                    _page.AsSpan((row * Stride) + (x * BytesPerPixel), SpeckPx * BytesPerPixel).Fill(0x20);
            }
        }
    }
}

/// <summary>The start option that stands in for the question on the PC until step 3.</summary>
internal static class MirrorOption
{
    public const string Name = "--mirror-test";

    /// <param name="arguments">As Windows gives them: the program's own name first.</param>
    public static bool IsAsked(IReadOnlyList<string> arguments) => arguments.Skip(1).Contains(Name);
}
#endif
