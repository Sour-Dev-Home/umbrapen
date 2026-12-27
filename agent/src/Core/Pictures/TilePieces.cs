#if DEBUG
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Pictures;

/// <summary>
/// Joins changed tiles to the pieces of one packet, or says that a whole picture is the better way (ADR 0023, "How a change
/// is packed" and "When a whole picture goes"). For pictures of one size, used by one thread. Pieces tell where something
/// changed, so <see cref="Clear"/> removes them.
/// </summary>
public sealed class TilePieces(int width, int height)
{
    /// <summary>With more than this share of the tiles changed, a whole picture goes.</summary>
    public const double MostTiles01 = 0.6;

    // Joined in blocks of so many tiles a side, the first that gives few enough pieces.
    private static readonly int[] _blocks = [1, 2, 4];

    // Pinned, as the picture's own memory is.
    private readonly TilePiece[] _pieces = GC.AllocateArray<TilePiece>(TilesCodec.MaxPieces, pinned: true);
    private readonly bool[] _marks = GC.AllocateArray<bool>(
        ChangedTiles.Across(width) * ChangedTiles.Across(height), pinned: true);
    private int _count;

    /// <summary>Whether no place of a change is left.</summary>
    public bool IsClear => !_pieces.AsSpan().ContainsAnyExcept(default(TilePiece)) && !_marks.AsSpan().Contains(true);

    /// <summary>The pieces of the last <see cref="TryJoin"/>. Their lengths are for the caller to fill in.</summary>
    public Memory<TilePiece> Pieces => _pieces.AsMemory(0, _count);

    /// <summary>False when nothing is marked or when a whole picture should go.</summary>
    /// <param name="changed">Of the same size. Its marks stay.</param>
    public bool TryJoin(ChangedTiles changed)
    {
        _count = 0;
        var tiles = changed.Marks.Count(true);
        if (tiles == 0 || tiles > changed.Marks.Length * MostTiles01)
            return false;
        foreach (var block in _blocks)
        {
            if (!TryJoin(changed, block, out var covered))
                continue;
            // Larger blocks would cover even more.
            if (covered >= 2 * tiles)
                _count = 0;
            return _count > 0;
        }

        return false;
    }

    /// <summary>Where a piece lies in the picture, in pixels. The last column and row are cut off at its edge.</summary>
    public PenRegion PlaceOf(in TilePiece piece)
    {
        var (left, top) = (piece.Column * ChangedTiles.Side, piece.Row * ChangedTiles.Side);
        return new PenRegion(
            left, top, Math.Min(width - left, piece.Columns * ChangedTiles.Side),
            Math.Min(height - top, piece.Rows * ChangedTiles.Side));
    }

    public void Clear()
    {
        Array.Clear(_pieces);
        Array.Clear(_marks);
        _count = 0;
    }

    /// <summary>Joins whole blocks, of which one tile at least is marked. False when there are too many pieces.</summary>
    private bool TryJoin(ChangedTiles changed, int block, out int covered)
    {
        var (columns, rows) = ((changed.Columns + block - 1) / block, (changed.Rows + block - 1) / block);
        var marks = _marks.AsSpan(0, columns * rows);
        marks.Clear();
        for (var i = 0; i < changed.Marks.Length; i++)
        {
            if (changed.Marks[i])
                marks[(i / changed.Columns / block * columns) + (i % changed.Columns / block)] = true;
        }

        (_count, covered) = (0, 0);
        while (ChangedTiles.TryTake(marks, columns, out var joined))
        {
            if (_count == _pieces.Length)
            {
                marks.Clear();
                _count = 0;
                return false;
            }

            var (left, top) = (joined.Left * block, joined.Top * block);
            var piece = new TilePiece(
                (byte)left, (byte)top, (byte)Math.Min(changed.Columns - left, joined.Width * block),
                (byte)Math.Min(changed.Rows - top, joined.Height * block), 0);
            covered += piece.Columns * piece.Rows;
            _pieces[_count++] = piece;
        }

        return true;
    }
}
#endif
