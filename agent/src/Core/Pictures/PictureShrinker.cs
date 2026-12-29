using System.Numerics;
using System.Runtime.InteropServices;
using Umbrapen.Core.Pen;

namespace Umbrapen.Core.Pictures;

/// <summary>
/// Writes a picture of 4 bytes a pixel into another buffer, smaller where it must be: each new pixel is the average of
/// the old ones that it covers, so nothing is left out and nothing from beside the picture is mixed in. For one size,
/// used by one thread.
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
    private readonly int[] _columnStarts;
    private readonly int[] _rowStarts;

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
        (_columnStarts, _rowStarts) = (Starts(_columns, Width), Starts(_rows, Height));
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
        Write(source, sourceStride, destination, destinationStride, All, isCounted: false);

#if DEBUG
    /// <summary>The same, and counts for the figures how much of the new picture differs from what the buffer held.</summary>
    public bool Write(
        ReadOnlySpan<byte> source, int sourceStride, Span<byte> destination, int destinationStride, out PictureTiles tiles)
    {
        var isNew = WritePart(source, sourceStride, destination, destinationStride, All);
        tiles = TakeTiles();
        return isNew;
    }

    /// <summary>For the figures: how much of the new picture was changed, and what <see cref="ForgetChanges"/> does.</summary>
    public PictureTiles TakeTiles() => _tiles.Take();
#endif

    /// <summary>
    /// The same where only a part of the old picture changed since the last call. Every new pixel that covers some of it is
    /// made anew, from all the old ones that it covers, so the bytes are those of a whole <c>Write</c> (ADR 0023, step 1).
    /// What changed is kept until <see cref="ForgetChanges"/>.
    /// </summary>
    /// <param name="source">The whole old picture.</param>
    /// <param name="sourceStride">Bytes from one of its rows to the next.</param>
    /// <param name="destination">The whole new picture.</param>
    /// <param name="destinationStride">Bytes from one of its rows to the next.</param>
    /// <param name="part">Of the old picture. It must lie inside.</param>
    public bool WritePart(
        ReadOnlySpan<byte> source, int sourceStride, Span<byte> destination, int destinationStride, PenRegion part) =>
        Write(source, sourceStride, destination, destinationStride, part, isCounted: true);

    /// <summary>Which tiles of the new picture changed since the last <see cref="ForgetChanges"/>.</summary>
    public ChangedTiles Changed => _tiles;

    public void ForgetChanges() => _tiles.Clear();

    private PenRegion All => new(0, 0, _fromWidth, _fromHeight);

    private bool Write(
        ReadOnlySpan<byte> source, int sourceStride, Span<byte> destination, int destinationStride, PenRegion part,
        bool isCounted)
    {
        if (!All.Contains(part))
            throw new ArgumentOutOfRangeException(nameof(part));
        var isNew = false;
        // When nothing is shrunk these are the part's own edges.
        var (left, right) = Touched(part.Left, part.Width, _fromWidth, Width);
        var (top, bottom) = Touched(part.Top, part.Height, _fromHeight, Height);
        var (oldLeft, oldRight) = Touched(left, right - left, Width, _fromWidth);
        var rowBytes = (right - left) * BytesPerPixel;
        var isAsItIs = (Width, Height) == (_fromWidth, _fromHeight);
        for (var y = top; y < bottom; y++)
        {
            scoped ReadOnlySpan<byte> row;
            if (isAsItIs)
            {
                row = source.Slice((y * sourceStride) + (left * BytesPerPixel), rowBytes);
            }
            else
            {
                AddRows(source, sourceStride, y, oldLeft, oldRight);
                AddColumns(left, right);
                row = MemoryMarshal.AsBytes(_row.AsSpan(left, right - left));
            }

            var place = destination.Slice((y * destinationStride) + (left * BytesPerPixel), rowBytes);
            if (row.SequenceEqual(place))
                continue;
            if (isCounted)
                _tiles.CopyRow(row, place, y, left);
            else
                row.CopyTo(place);
            isNew = true;
        }

        return isNew;
    }

    /// <summary>The first pixel, and the one after the last, that share a spot with a part of the other picture's side.</summary>
    private static (int First, int End) Touched(int start, int length, int from, int to) =>
        ((int)((long)start * to / from), (int)((((long)start + length) * to + from - 1) / from));

    /// <summary>Leaves nothing of the last rows.</summary>
    public void Clear()
    {
        Array.Clear(_sums);
        Array.Clear(_row);
        _tiles.Clear();
    }

    /// <summary>The weighted sum of the old rows that a new one covers, for the old columns from one up to another.</summary>
    private void AddRows(ReadOnlySpan<byte> source, int stride, int y, int left, int right)
    {
        var (first, length) = (left * BytesPerPixel, (right - left) * BytesPerPixel);
        _sums.AsSpan(first, length).Fill(Half);
        foreach (var share in _rows.AsSpan(_rowStarts[y].._rowStarts[y + 1]))
        {
            var row = source.Slice((share.Old * stride) + first, length);
            var weight = (ushort)share.Weight;
            var i = 0;
            for (; i <= row.Length - Vector<byte>.Count; i += Vector<byte>.Count)
            {
                Vector.Widen(new Vector<byte>(row[i..]), out var low, out var high);
                var place = first + i;
                var second = place + Vector<ushort>.Count;
                (new Vector<ushort>(_sums, place) + (low * weight)).CopyTo(_sums, place);
                (new Vector<ushort>(_sums, second) + (high * weight)).CopyTo(_sums, second);
            }

            for (; i < row.Length; i++)
                _sums[first + i] += (ushort)(row[i] * weight);
        }
    }

    /// <summary>The new pixels from one column up to another.</summary>
    private void AddColumns(int left, int right)
    {
        var old = MemoryMarshal.Cast<ushort, ulong>(_sums.AsSpan());
        var (sum, at) = (EachHalf, left);
        foreach (var share in _columns.AsSpan(_columnStarts[left].._columnStarts[right]))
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

    /// <summary>Where the shares of each new pixel begin, and after the last one their end. Each has at least one.</summary>
    private static int[] Starts(Share[] shares, int to)
    {
        var starts = new int[to + 1];
        starts[to] = shares.Length;
        for (var i = shares.Length - 1; i >= 0; i--)
            starts[shares[i].New] = i;
        return starts;
    }

    private readonly record struct Share(int New, int Old, int Weight);
}
