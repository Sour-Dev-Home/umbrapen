#if DEBUG
namespace Umbrapen.Core.Pictures;

/// <summary>
/// Which tiles of a picture hold a change, for mirroring's figures. The grid begins at the upper left corner, and its
/// last column and row are cut short. The marks tell where something changed, so they stay in here and are gone once
/// they were counted. For one size, used by one thread.
/// </summary>
internal sealed class ChangedTiles(int width, int height)
{
    /// <summary>Of a tile, in pixels.</summary>
    public const int Side = 64;

    private const int BytesPerPixel = 4;
    private const int TileBytes = Side * BytesPerPixel;

    private readonly int _columns = Across(width);
    private readonly int _rows = Across(height);

    // Pinned, as the picture's own memory is.
    private readonly bool[] _marks = GC.AllocateArray<bool>(Across(width) * Across(height), pinned: true);

    /// <summary>Whether no mark is left.</summary>
    public bool IsClear => !_marks.AsSpan().Contains(true);

    public void Clear() => Array.Clear(_marks);

    /// <summary>
    /// Copies a row over the one before it, tile by tile and only where they differ, and marks those tiles.
    /// </summary>
    public void CopyRow(ReadOnlySpan<byte> row, Span<byte> before, int y)
    {
        var marks = _marks.AsSpan(y / Side * _columns, _columns);
        for (var column = 0; column < marks.Length; column++)
        {
            var from = column * TileBytes;
            var length = Math.Min(TileBytes, row.Length - from);
            var now = row.Slice(from, length);
            var place = before.Slice(from, length);
            if (now.SequenceEqual(place))
                continue;
            now.CopyTo(place);
            marks[column] = true;
        }
    }

    /// <summary>Counts the marks and clears them.</summary>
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

        var (pieces, pixels) = Join();
        return new PictureTiles(
            (double)changed / _marks.Length, (double)ofDouble / (((_columns + 1) / 2) * ((_rows + 1) / 2)), pieces,
            pixels / ((double)width * height));
    }

    private static int Across(int pixels) => (pixels + Side - 1) / Side;

    private bool IsMarked(int column, int row) => column < _columns && row < _rows && _marks[(row * _columns) + column];

    /// <summary>
    /// The joining rule: from the first changed tile that is left, to the right first, then down while the whole row below
    /// is changed too, changed tiles only and each in one rectangle. The limit of 32 pieces of ADR 0023 isn't applied.
    /// </summary>
    private (int Pieces, long Pixels) Join()
    {
        var (pieces, pixels) = (0, 0L);
        for (var first = _marks.AsSpan().IndexOf(true); first >= 0; first = _marks.AsSpan().IndexOf(true))
        {
            var (top, left) = Math.DivRem(first, _columns);
            var rest = _marks.AsSpan(first, _columns - left);
            var end = rest.IndexOf(false);
            var across = end < 0 ? rest.Length : end;
            var bottom = top;
            for (; bottom < _rows; bottom++)
            {
                var below = _marks.AsSpan((bottom * _columns) + left, across);
                if (below.Contains(false))
                    break;
                below.Clear();
            }

            pieces++;
            pixels += (long)(Math.Min((left + across) * Side, width) - (left * Side))
                * (Math.Min(bottom * Side, height) - (top * Side));
        }

        return (pieces, pixels);
    }
}
#endif
