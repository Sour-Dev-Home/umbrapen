#if DEBUG
namespace Umbrapen.Core.Protocol;

/// <summary>The view and the canvas that a packet of tiles belongs to.</summary>
public readonly record struct TilesHeader(byte View, ushort Canvas);

/// <summary>
/// A rectangle of whole tiles, compressed by itself: its top left tile, how many tiles it covers, and the bytes of its JPEG.
/// </summary>
public readonly record struct TilePiece(byte Column, byte Row, byte Columns, byte Rows, int Length);

/// <summary>
/// A packet with only the tiles that changed (spec-v0 §5, "Tiles"; ADR 0023). What depends on the canvas is checked by
/// <see cref="PictureCanvas"/>. Only for a client that takes tiles, and in development builds only, as mirroring is.
/// </summary>
public static class TilesCodec
{
    public const int HeaderBytes = 7;
    public const int EntryBytes = 9;
    public const int MaxPieces = 32;

    /// <summary>Columns or rows of the largest grid: 1920 pixels in tiles of 32.</summary>
    public const int MaxTilesPerSide =
        PictureCodec.MaxSidePixels / (PictureCodec.MinTile * PictureCodec.TileUnitPixels);

    private const byte TilesType = 4;
    private const byte JpegKind = 1;

    /// <summary>Whether this is what <see cref="TryDecode"/> reads.</summary>
    public static bool IsTiles(ReadOnlySpan<byte> source) => !source.IsEmpty && source[0] == TilesType;

    /// <summary>
    /// Never throws for any <paramref name="source"/>, and reserves no memory. Without pieces the packet says nothing, and
    /// the header means nothing.
    /// </summary>
    /// <param name="source">What was sealed, from the type on. Another type is <see cref="DecodeError.UnknownType"/>.</param>
    /// <param name="pieces">Room for <see cref="MaxPieces"/>.</param>
    /// <param name="header">The view and the canvas.</param>
    /// <param name="count">How many pieces there are.</param>
    /// <param name="data">Their JPEGs, one after another, without the padding.</param>
    /// <param name="error">Why it was refused.</param>
    public static bool TryDecode(
        ReadOnlySpan<byte> source, Span<TilePiece> pieces, out TilesHeader header, out int count,
        out ReadOnlySpan<byte> data, out DecodeError error)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pieces.Length, MaxPieces);
        error = Read(source, pieces, out header, out count, out data);
        if (error == DecodeError.None)
            return true;
        (header, count) = (default, 0);
        return false;
    }

    /// <summary>Checks sizes, but not field values: the receiver rejects those.</summary>
    /// <param name="header">The view and the canvas, or nothing when there are no pieces.</param>
    /// <param name="pieces">What the packet holds.</param>
    /// <param name="data">Their JPEGs, one after another.</param>
    /// <param name="length">Of the content with its padding, which is written as zeros.</param>
    /// <param name="destination">Where it goes. All <paramref name="length"/> bytes are written.</param>
    /// <exception cref="ArgumentException">Too many pieces, other data than theirs, or a length that doesn't fit.</exception>
    public static int Encode(
        in TilesHeader header, ReadOnlySpan<TilePiece> pieces, ReadOnlySpan<byte> data, int length,
        Span<byte> destination)
    {
        long inPieces = 0;
        foreach (var piece in pieces)
            inPieces += piece.Length;
        if (pieces.Length > MaxPieces || inPieces != data.Length)
            throw new ArgumentException("The pieces don't fit their data.", nameof(pieces));
        var start = HeaderBytes + (pieces.Length * EntryBytes);
        if (length > Math.Min(PictureCodec.MaxBytes, destination.Length) || length - start < data.Length)
            throw new ArgumentException("The pieces don't fit.", nameof(length));

        var writer = new BodyWriter(destination);
        writer.U8(TilesType);
        writer.U8(HeaderBytes);
        writer.U8(header.View);
        writer.U16(header.Canvas);
        writer.U8((byte)pieces.Length);
        writer.U8(EntryBytes);
        foreach (var piece in pieces)
        {
            writer.U8(JpegKind);
            writer.U8(piece.Column);
            writer.U8(piece.Row);
            writer.U8(piece.Columns);
            writer.U8(piece.Rows);
            writer.U32((uint)piece.Length);
        }

        writer.Bytes(data);
        // An older picture may lie there.
        destination[(start + data.Length)..length].Clear();
        return length;
    }

    private static DecodeError Read(
        ReadOnlySpan<byte> source, Span<TilePiece> pieces, out TilesHeader header, out int count,
        out ReadOnlySpan<byte> data)
    {
        (header, count) = (default, 0);
        data = default;
        if (source.IsEmpty)
            return DecodeError.TooShort;
        if (source.Length > PictureCodec.MaxBytes)
            return DecodeError.OutOfRange;
        if (source[0] != TilesType)
            return DecodeError.UnknownType;
        if (source.Length < HeaderBytes)
            return DecodeError.Truncated;

        var reader = new BodyReader(source[1..]);
        int headerBytes = reader.U8();
        header = new TilesHeader(reader.U8(), reader.U16());
        count = reader.U8();
        int entryBytes = reader.U8();
        if (headerBytes < HeaderBytes || headerBytes > source.Length || entryBytes < EntryBytes)
            return DecodeError.LengthMismatch;
        if (count > MaxPieces)
            return DecodeError.OutOfRange;
        var start = headerBytes + (count * entryBytes);
        if (start > source.Length)
            return DecodeError.Truncated;
        if (count > 0 && (header.View == 0 || header.Canvas == 0))
            return DecodeError.OutOfRange;

        long total = 0;
        for (var i = 0; i < count; i++)
        {
            var entry = new BodyReader(source.Slice(headerBytes + (i * entryBytes), EntryBytes));
            var kind = entry.U8();
            var (column, row, columns, rows) = (entry.U8(), entry.U8(), entry.U8(), entry.U8());
            var length = entry.U32();
            // The sums are of 32 bits, though the fields are bytes.
            if (kind != JpegKind || columns == 0 || rows == 0 || length == 0
                || column + columns > MaxTilesPerSide || row + rows > MaxTilesPerSide)
            {
                return DecodeError.OutOfRange;
            }

            total += length;
            // One that is too long for an int fails below: no packet is that long.
            pieces[i] = new TilePiece(column, row, columns, rows, unchecked((int)length));
        }

        if (total > source.Length - start)
            return DecodeError.Truncated;
        data = source.Slice(start, (int)total);
        return DecodeError.None;
    }
}
#endif
