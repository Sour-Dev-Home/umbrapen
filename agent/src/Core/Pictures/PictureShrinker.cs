#if DEBUG
using System.Numerics;
using System.Runtime.InteropServices;

namespace Umbrapen.Core.Pictures;

/// <summary>
/// Writes a picture of 4 bytes a pixel into another buffer, smaller where it must be: each new pixel is the average of
/// the old ones that it covers, so nothing is left out and nothing from beside the picture is mixed in. For one size,
/// used by one thread. In development builds only, as mirroring is (ADR 0016).
/// </summary>
public sealed class PictureShrinker
{
    private const int BytesPerPixel = 4;

    // The weights of one new pixel are 8-bit fractions that add up to exactly 1, so that one colour stays that colour.
    private const int WeightBits = 8;
    private const int One = 1 << WeightBits;
    private const ushort Half = One / 2;
    private const ulong EachByte = 0x00FF_00FF_00FF_00FF; // Four channels, each in 16 bits.
    private const ulong EachHalf = 0x0080_0080_0080_0080;

    private readonly int _fromWidth;
    private readonly int _fromHeight;
    private readonly Share[] _columns;
    private readonly Share[] _rows;

    // Pinned, so that the garbage collector leaves no copy of a row elsewhere when it moves things.
    private readonly ushort[] _sums;
    private readonly uint[] _row;
    private readonly ChangedTiles _tiles;

    /// <param name="width">Of the old picture.</param>
    /// <param name="height">Of the old picture.</param>
    /// <param name="maxSide">The longest side that the new one may have. It never gets larger than the old one.</param>
    public PictureShrinker(int width, int height, int maxSide)
    {
        (_fromWidth, _fromHeight) = (width, height);
        var longer = Math.Max(width, height);
        (Width, Height) = longer <= maxSide ? (width, height) : (Fit(width), Fit(height));
        (_columns, _rows) = (Shares(width, Width), Shares(height, Height));
        _sums = GC.AllocateArray<ushort>(width * BytesPerPixel, pinned: true);
        _row = GC.AllocateArray<uint>(Width, pinned: true);
        _tiles = new ChangedTiles(Width, Height);

        int Fit(int side) => Math.Max(1, (int)Math.Round((double)side * maxSide / longer));
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Whether nothing of a picture is left in here.</summary>
    public bool IsClear => !_sums.AsSpan().ContainsAnyExcept((ushort)0) && !_row.AsSpan().ContainsAnyExcept(0u)
        && _tiles.IsClear;

    /// <summary>True when the new picture differs from what the buffer held.</summary>
    /// <param name="source">The old picture.</param>
    /// <param name="sourceStride">Bytes from one of its rows to the next.</param>
    /// <param name="destination">The new picture.</param>
    /// <param name="destinationStride">Bytes from one of its rows to the next. What lies between them stays.</param>
    public bool Write(ReadOnlySpan<byte> source, int sourceStride, Span<byte> destination, int destinationStride) =>
        Write(source, sourceStride, destination, destinationStride, isCounted: false);

    /// <summary>The same, and counts for the figures how much of the new picture differs from what the buffer held.</summary>
    public bool Write(
        ReadOnlySpan<byte> source, int sourceStride, Span<byte> destination, int destinationStride, out PictureTiles tiles)
    {
        var isNew = Write(source, sourceStride, destination, destinationStride, isCounted: true);
        tiles = _tiles.Take();
        return isNew;
    }

    private bool Write(
        ReadOnlySpan<byte> source, int sourceStride, Span<byte> destination, int destinationStride, bool isCounted)
    {
        var isNew = false;
        var rowBytes = Width * BytesPerPixel;
        var isAsItIs = (Width, Height) == (_fromWidth, _fromHeight);
        var next = 0;
        for (var y = 0; y < Height; y++)
        {
            scoped ReadOnlySpan<byte> row;
            if (isAsItIs)
            {
                row = source.Slice(y * sourceStride, rowBytes);
            }
            else
            {
                next = AddRows(source, sourceStride, y, next);
                AddColumns();
                row = MemoryMarshal.AsBytes(_row.AsSpan());
            }

            var place = destination.Slice(y * destinationStride, rowBytes);
            if (row.SequenceEqual(place))
                continue;
            if (isCounted)
                _tiles.CopyRow(row, place, y);
            else
                row.CopyTo(place);
            isNew = true;
        }

        return isNew;
    }

    /// <summary>Leaves nothing of the last rows.</summary>
    public void Clear()
    {
        Array.Clear(_sums);
        Array.Clear(_row);
        _tiles.Clear();
    }

    /// <summary>The weighted sum of the old rows that a new one covers. Returns the next share.</summary>
    private int AddRows(ReadOnlySpan<byte> source, int stride, int y, int next)
    {
        _sums.AsSpan().Fill(Half);
        for (; next < _rows.Length && _rows[next].New == y; next++)
        {
            var row = source.Slice(_rows[next].Old * stride, _fromWidth * BytesPerPixel);
            var weight = (ushort)_rows[next].Weight;
            var i = 0;
            for (; i <= row.Length - Vector<byte>.Count; i += Vector<byte>.Count)
            {
                Vector.Widen(new Vector<byte>(row[i..]), out var low, out var high);
                var second = i + Vector<ushort>.Count;
                (new Vector<ushort>(_sums, i) + (low * weight)).CopyTo(_sums, i);
                (new Vector<ushort>(_sums, second) + (high * weight)).CopyTo(_sums, second);
            }

            for (; i < row.Length; i++)
                _sums[i] += (ushort)(row[i] * weight);
        }

        return next;
    }

    private void AddColumns()
    {
        var old = MemoryMarshal.Cast<ushort, ulong>(_sums.AsSpan());
        var (sum, at) = (EachHalf, 0);
        foreach (var share in _columns)
        {
            if (share.New != at)
            {
                _row[at] = Packed(sum);
                (sum, at) = (EachHalf, share.New);
            }

            sum += ((old[share.Old] >> WeightBits) & EachByte) * (uint)share.Weight;
        }

        _row[at] = Packed(sum);
    }

    private static uint Packed(ulong sum)
    {
        var channels = (sum >> WeightBits) & EachByte;
        channels = (channels | (channels >> 8)) & 0x0000_FFFF_0000_FFFF;
        return (uint)(channels | (channels >> 16));
    }

    /// <summary>For each new pixel along one side, the old ones that it covers and how much each counts.</summary>
    private static Share[] Shares(int from, int to)
    {
        var shares = new List<Share>();
        for (var pixel = 0; pixel < to; pixel++)
        {
            // Measured in parts of an old pixel, of which each has as many as there are new pixels.
            var (start, end) = ((long)pixel * from, (long)(pixel + 1) * from);
            var before = 0;
            for (var old = start / to; old * to < end; old++)
            {
                var covered = Math.Min(end, (old + 1) * to) - start;
                var upTo = (int)Math.Round((double)covered * One / from);
                if (upTo > before)
                    shares.Add(new Share(pixel, (int)old, upTo - before));
                before = upTo;
            }
        }

        return [.. shares];
    }

    private readonly record struct Share(int New, int Old, int Weight);
}
#endif
