namespace Umbrapen.Core.Protocol;

/// <summary>
/// The fields in front of a picture's JPEG: the view it was made for, its size in pixels, and the edges of the part
/// of the monitor it shows, in fractions of the monitor.
/// </summary>
/// <remarks>
/// <paramref name="Canvas"/> and <paramref name="Tile"/> are only for a client that takes tiles (ADR 0023): the number of the
/// canvas that the picture begins, or 0 when no tiles follow, and the side of a tile in units of 16 pixels.
/// </remarks>
public readonly record struct PictureHeader(
    byte View, ushort Width, ushort Height, float Left, float Top, float Right, float Bottom, ushort Canvas = 0,
    byte Tile = 0);

/// <summary>
/// What the agent's mirroring packets hold (spec-v0 §5, "Mirroring"): a picture or a keep-alive. These aren't §3
/// messages, whose length field is too small for a picture. Only a development build sends them (ADR 0016, step 2).
/// </summary>
public static class PictureCodec
{
    /// <summary>The header this version knows and sends. A newer one may be longer.</summary>
    public const int HeaderBytes = 23;

    /// <summary>The longer header, with a canvas, the size of its tiles and the length of the JPEG.</summary>
    public const int CanvasHeaderBytes = 30;

    /// <summary>What is left of a packet of 1,000,000 bytes after its header and tag.</summary>
    public const int MaxBytes = 999_971;

    /// <summary>The longer side of a picture, in pixels (ADR 0016).</summary>
    public const int MaxSidePixels = 1920;

    /// <summary>The side of a tile, in units of <see cref="TileUnitPixels"/>.</summary>
    public const int MinTile = 2;
    public const int MaxTile = 8;
    public const int TileUnitPixels = 16;

    private const byte PictureType = 1;
    private const byte KeepAliveType = 2;
    private const byte PausedType = 3;

    /// <summary>
    /// Never throws. When true, a null <paramref name="picture"/> means nothing to draw: a keep-alive, "paused", or a
    /// type this doesn't read, tiles included. Otherwise <paramref name="jpeg"/> is what follows the header, without the
    /// padding; header bytes past the known ones are ignored. The JPEG itself isn't looked at.
    /// </summary>
    public static bool TryDecode(
        ReadOnlySpan<byte> source, out PictureHeader? picture, out ReadOnlySpan<byte> jpeg, out DecodeError error)
    {
        picture = null;
        jpeg = default;
        error = Check(source);
        if (error != DecodeError.None || source[0] != PictureType)
            return error == DecodeError.None;

        var reader = new BodyReader(source[2..]);
        var header = new PictureHeader(
            reader.U8(), reader.U16(), reader.U16(), reader.F32(), reader.F32(), reader.F32(), reader.F32());
        error = Check(header);
        if (error != DecodeError.None)
            return false;
        var rest = source[source[1]..];
        if (source[1] >= CanvasHeaderBytes)
        {
            var (canvas, tile, length) = (reader.U16(), reader.U8(), reader.U32());
            if (canvas == 0)
                tile = 0;
            else if (header.View == 0 || tile is < MinTile or > MaxTile)
                error = DecodeError.OutOfRange;
            if (error == DecodeError.None && length > rest.Length)
                error = DecodeError.Truncated;
            if (error != DecodeError.None)
                return false;
            header = header with { Canvas = canvas, Tile = tile };
            // 0: it goes to the end.
            if (length > 0)
                rest = rest[..(int)length];
        }

        picture = header;
        jpeg = rest;
        return true;
    }

    public static int EncodeKeepAlive(Span<byte> destination)
    {
        destination[0] = KeepAliveType;
        return 1;
    }

    /// <summary>The pictures are paused: the iPad wipes the last one.</summary>
    public static int EncodePaused(Span<byte> destination)
    {
        destination[0] = PausedType;
        return 1;
    }

    /// <summary>Whether this content, which <see cref="TryDecode"/> takes, says that the pictures are paused.</summary>
    public static bool IsPaused(ReadOnlySpan<byte> source) => source is [PausedType];

#if DEBUG
    public static bool IsKeepAlive(ReadOnlySpan<byte> source) => source is [KeepAliveType];
#endif

    /// <summary>
    /// Checks sizes, but not field values: the receiver rejects those. The canvas isn't written, because this header is for
    /// a client that doesn't take tiles.
    /// </summary>
    /// <exception cref="ArgumentException">No image, too large an image, or too small a buffer.</exception>
    public static int Encode(in PictureHeader picture, ReadOnlySpan<byte> jpeg, Span<byte> destination)
    {
        if (jpeg.Length is 0 or > MaxBytes - HeaderBytes || destination.Length < HeaderBytes + jpeg.Length)
            throw new ArgumentException("The picture doesn't fit.", nameof(jpeg));

        var writer = new BodyWriter(destination);
        Write(ref writer, picture, HeaderBytes);
        writer.Bytes(jpeg);
        return HeaderBytes + jpeg.Length;
    }

#if DEBUG
    /// <summary>For a client that takes tiles: with the longer header, and filled up with zeros. Not used yet.</summary>
    /// <param name="picture">The header.</param>
    /// <param name="jpeg">The image.</param>
    /// <param name="length">Of the content with its padding.</param>
    /// <param name="destination">Where it goes. All <paramref name="length"/> bytes are written.</param>
    /// <exception cref="ArgumentException">No image, or a length that is too small, too large or past the buffer.</exception>
    public static int EncodePadded(
        in PictureHeader picture, ReadOnlySpan<byte> jpeg, int length, Span<byte> destination)
    {
        if (jpeg.IsEmpty || length > Math.Min(MaxBytes, destination.Length)
            || length - CanvasHeaderBytes < jpeg.Length)
        {
            throw new ArgumentException("The picture doesn't fit.", nameof(length));
        }

        var writer = new BodyWriter(destination);
        Write(ref writer, picture, CanvasHeaderBytes);
        writer.U16(picture.Canvas);
        writer.U8(picture.Tile);
        writer.U32((uint)jpeg.Length);
        writer.Bytes(jpeg);
        // An older picture may lie there.
        destination[(CanvasHeaderBytes + jpeg.Length)..length].Clear();
        return length;
    }
#endif

    private static void Write(ref BodyWriter writer, in PictureHeader picture, byte headerBytes)
    {
        writer.U8(PictureType);
        writer.U8(headerBytes);
        writer.U8(picture.View);
        writer.U16(picture.Width);
        writer.U16(picture.Height);
        writer.F32(picture.Left);
        writer.F32(picture.Top);
        writer.F32(picture.Right);
        writer.F32(picture.Bottom);
    }

    private static DecodeError Check(ReadOnlySpan<byte> source)
    {
        if (source.IsEmpty)
            return DecodeError.TooShort;
        if (source.Length > MaxBytes)
            return DecodeError.OutOfRange;
        return source[0] switch
        {
            KeepAliveType or PausedType => source.Length == 1 ? DecodeError.None : DecodeError.LengthMismatch,
            PictureType => CheckLengths(source),
            // A type of a newer minor version: it counts as handled, and nothing is done with it.
            _ => DecodeError.None,
        };
    }

    private static DecodeError CheckLengths(ReadOnlySpan<byte> picture)
    {
        if (picture.Length <= HeaderBytes)
            return DecodeError.Truncated;
        var header = picture[1];
        if (header < HeaderBytes || header > picture.Length)
            return DecodeError.LengthMismatch;
        return header < picture.Length ? DecodeError.None : DecodeError.Truncated;
    }

    private static DecodeError Check(in PictureHeader p)
    {
        if (p.Width is 0 or > MaxSidePixels || p.Height is 0 or > MaxSidePixels)
            return DecodeError.OutOfRange;
        if (float.IsNaN(p.Left) || float.IsNaN(p.Top) || float.IsNaN(p.Right) || float.IsNaN(p.Bottom))
            return DecodeError.NotANumber;
        // Edges rather than a width and height: nothing is added, so rounding can't push an area past the monitor.
        var inside = p.Left >= 0 && p.Left < p.Right && p.Right <= 1
            && p.Top >= 0 && p.Top < p.Bottom && p.Bottom <= 1;
        return inside ? DecodeError.None : DecodeError.OutOfRange;
    }
}
