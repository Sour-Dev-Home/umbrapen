#if DEBUG
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Pictures;
using Umbrapen.Core.Protocol;

namespace Umbrapen.App;

/// <summary>
/// One picture and its JPEG, by WPF's encoder, in the same two pieces of memory each time. WPF reads the pixels where
/// they are, so there is no copy per picture that nobody could clear; what its encoder keeps for itself, nobody knows.
/// Made and used by one thread, but for <see cref="Clear"/>.
/// </summary>
internal sealed unsafe class PictureJpeg
{
    private const int BytesPerPixel = 4;
    private const double Dpi = 96; // Means nothing here, but WPF wants one.

    // As measured for ADR 0016.
    private const int SharpQuality = 75;

    // The later ones are only for a picture that wouldn't fit in a packet.
    private readonly int[] _qualities;

    private readonly WriteableBitmap _bitmap;
    private readonly byte* _pixels;

    /// <param name="width">The widest that a picture may be.</param>
    /// <param name="height">The highest that a picture may be.</param>
    /// <param name="quality">Of WPF's encoder, over 50.</param>
    public PictureJpeg(int width, int height, int quality = SharpQuality)
    {
        _qualities = [quality, 50, 25];
        Stride = width * BytesPerPixel;
        _bitmap = new WriteableBitmap(width, height, Dpi, Dpi, PixelFormats.Bgr32, null);
        if (_bitmap.BackBufferStride != width * BytesPerPixel)
            throw new InvalidOperationException("WPF leaves space between the rows of a picture.");
        // It stays where it is for as long as the bitmap lives, and that is as long as this object.
        _pixels = (byte*)_bitmap.BackBuffer;
        Length = _bitmap.BackBufferStride * height;
    }

    public int Length { get; }

    /// <summary>Bytes from one row to the next, however wide the picture is.</summary>
    public int Stride { get; }

    /// <summary>Blue, green, red and a byte without meaning. A picture fills the upper left corner.</summary>
    public Span<byte> Pixels => new(_pixels, Length);

    /// <summary>Where the JPEG goes, or those of the pieces. Never larger than what fits in a packet, and never moved.</summary>
    public byte[] Bytes { get; } = GC.AllocateArray<byte>(PictureSizes.MaxJpegBytes, pinned: true);

    /// <summary>Compresses the corner. False when it doesn't fit in a packet, however poor the quality.</summary>
    public bool TryMake(int width, int height, out ReadOnlyMemory<byte> jpeg)
    {
        var corner = new CroppedBitmap(_bitmap, new Int32Rect(0, 0, width, height));
        foreach (var quality in _qualities)
        {
            if (!TryMake(corner, quality, 0, out var length))
                continue;
            jpeg = Bytes.AsMemory(0, length);
            return true;
        }

        jpeg = default;
        return false;
    }

    /// <summary>
    /// Compresses a part, as <see cref="PieceMaker"/> says. Only at the first quality: when that doesn't fit, a whole picture
    /// goes, and it has the others.
    /// </summary>
    public bool TryMakePart(PenRegion place, int at, out int length) => TryMake(
        new CroppedBitmap(_bitmap, new Int32Rect(place.Left, place.Top, place.Width, place.Height)), _qualities[0], at,
        out length);

    private bool TryMake(BitmapSource pixels, int quality, int at, out int length)
    {
        using var target = new Target(Bytes, at);
        var encoder = new JpegBitmapEncoder { QualityLevel = quality };
        encoder.Frames.Add(BitmapFrame.Create(pixels));
        encoder.Save(target);
        length = target.IsTooSmall ? 0 : (int)target.Position;
        return !target.IsTooSmall;
    }

    /// <summary>From any thread, but not while a picture is written or compressed.</summary>
    public void Clear()
    {
        Pixels.Clear();
        Array.Clear(Bytes);
        GC.KeepAlive(this);
    }

    /// <summary>
    /// Drops what doesn't fit. A stream that grew would leave its old memory behind, uncleared, and one that throws would
    /// do so through WPF's own code.
    /// </summary>
    private sealed class Target(byte[] buffer, int at) : MemoryStream(buffer, at, buffer.Length - at, writable: true)
    {
        public bool IsTooSmall { get; private set; }

        // The only way that WPF writes to a stream.
        public override void Write(byte[] buffer, int offset, int count)
        {
            if (count > Capacity - Position)
                IsTooSmall = true;
            else
                base.Write(buffer, offset, count);
        }
    }
}
#endif
