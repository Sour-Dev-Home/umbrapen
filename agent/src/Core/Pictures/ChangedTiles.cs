using Umbrapen.Core.Pen;

namespace Umbrapen.Core.Pictures;

/// <summary>
/// Which tiles of a picture hold a change (ADR 0023). The grid begins at the upper left corner, and its last column and
/// row are cut short. The marks tell where something changed, so they never leave the program, and
/// <see cref="Clear"/> removes them. For one size, used by one thread.
/// </summary>
public sealed class ChangedTiles(int width, int height)
{
    /// <summary>Of a tile, in pixels.</summary>
    public const int Side = 64;

    private const int BytesPerPixel = 4;

    private readonly int _columns = Across(width);
    private readonly int _rows = Across(height);

    // Pinned, as the picture's own memory is.
    private readonly bool[] _marks = GC.AllocateArray<bool>(Across(width) * Across(height), pinned: true);

    /// <summary>Whether no mark is left.</summary>
    public bool IsClear => !_marks.AsSpan().Contains(true);

    public void Clear() => Array.Clear(_marks);

    /// <summary>Marks all that another one of the same size has marked.</summary>
    public void Add(ChangedTiles other)
    {
        var from = other._marks.AsSpan(0, _marks.Length);
        for (var i = 0; i < from.Length; i++)
            _marks[i] |= from[i];
    }

    /// <summary>
    /// Copies a part of a picture over the same part of the one before, only where they differ, and marks those tiles.
    /// True when anything differed.
    /// </summary>
    /// <param name="pixels">Begins with the part's first pixel.</param>
    /// <param name="stride">Bytes from one of its rows to the next.</param>
    /// <param name="part">Where it lies in the picture. It must lie inside.</param>
    /// <param name="before">The whole picture before.</param>
    /// <param name="beforeStride">Bytes from one of its rows to the next.</param>
    public bool CopyPart(ReadOnlySpan<byte> pixels, int stride, PenRegion part, Span<byte> before, int beforeStride)
    {
        if (!new PenRegion(0, 0, width, height).Contains(part))
            throw new ArgumentOutOfRangeException(nameof(part));
        var isNew = false;
        var length = part.Width * BytesPerPixel;
        for (var y = 0; y < part.Height; y++)
        {
            var row = pixels.Slice(y * stride, length);
            var place = before.Slice(((part.Top + y) * beforeStride) + (part.Left * BytesPerPixel), length);
            if (row.SequenceEqual(place))
                continue;
            CopyRow(row, place, part.Top + y, part.Left);
            isNew = true;
        }

        return isNew;
    }

    /// <summary>
    /// Copies a row, or a part of one, over the one before it, tile by tile and only where they differ, and marks those
    /// tiles.
    /// </summary>
    /// <param name="row">The new pixels.</param>
    /// <param name="before">The old ones, at the same place.</param>
    /// <param name="y">Which row it is.</param>
    /// <param name="left">The column of the first pixel.</param>
    public void CopyRow(ReadOnlySpan<byte> row, Span<byte> before, int y, int left = 0)
    {
        var marks = _marks.AsSpan(y / Side * _columns, _columns);
        var right = left + (row.Length / BytesPerPixel);
        for (var x = left; x < right;)
        {
            var column = x / Side;
            var end = Math.Min((column + 1) * Side, right);
            var (from, length) = ((x - left) * BytesPerPixel, (end - x) * BytesPerPixel);
            x = end;
            var now = row.Slice(from, length);
            var place = before.Slice(from, length);
            if (now.SequenceEqual(place))
                continue;
            now.CopyTo(place);
            marks[column] = true;
        }
    }

    /// <summary>
    /// The next rectangle of marked tiles, in pixels, whose marks it clears. False when none is left. The joining rule of
    /// ADR 0023: from the first marked tile, to the right first, then down while the whole row below is marked too. So
    /// rectangles hold marked tiles only and never overlap. The limit of 32 pieces isn't applied.
    /// </summary>
    public bool TryTake(out PenRegion piece)
    {
        if (!TryTake(_marks, _columns, out piece))
            return false;
        var (left, top) = (piece.Left * Side, piece.Top * Side);
        piece = new PenRegion(
            left, top, Math.Min(piece.Width * Side, width - left), Math.Min(piece.Height * Side, height - top));
        return true;
    }

    /// <summary>The same for the marks of any grid, and in its squares.</summary>
    internal static bool TryTake(Span<bool> marks, int columns, out PenRegion squares)
    {
        squares = default;
        var first = marks.IndexOf(true);
        if (first < 0)
            return false;
        var (top, left) = Math.DivRem(first, columns);
        var rest = marks.Slice(first, columns - left);
        var end = rest.IndexOf(false);
        var across = end < 0 ? rest.Length : end;
        var bottom = top;
        for (; bottom < marks.Length / columns; bottom++)
        {
            var below = marks.Slice((bottom * columns) + left, across);
            if (below.Contains(false))
                break;
            below.Clear();
        }

        squares = new PenRegion(left, top, across, bottom - top);
        return true;
    }

#if DEBUG
    /// <summary>For the figures, so in development builds only: counts the marks and clears them.</summary>
    public PictureTiles Take()
    {
        var changed = _marks.AsSpan().Count(true);
        if (changed == 0)
            return default;
        var ofDouble = 0;
        for (var y = 0; y < _rows; y += 2)
        {
            for (var x = 0; x < _columns; x += 2)
                ofDouble += IsMarked(x, y) || IsMarked(x + 1, y) || IsMarked(x, y + 1) || IsMarked(x + 1, y + 1) ? 1 : 0;
        }

        var (pieces, pixels) = (0, 0L);
        while (TryTake(out var piece))
        {
            pieces++;
            pixels += (long)piece.Width * piece.Height;
        }

        return new PictureTiles(
            (double)changed / _marks.Length, (double)ofDouble / (((_columns + 1) / 2) * ((_rows + 1) / 2)), pieces,
            pixels / ((double)width * height));

        bool IsMarked(int column, int row) => column < _columns && row < _rows && _marks[(row * _columns) + column];
    }
#endif

    /// <summary>Row by row.</summary>
    internal ReadOnlySpan<bool> Marks => _marks;

    internal int Columns => _columns;

    internal int Rows => _rows;

    /// <summary>How many tiles so many pixels take.</summary>
    internal static int Across(int pixels) => (pixels + Side - 1) / Side;
}
