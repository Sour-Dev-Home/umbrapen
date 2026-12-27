#if DEBUG
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Pictures;

/// <summary>Compresses one piece. False when it doesn't fit.</summary>
/// <param name="place">In the picture, in pixels.</param>
/// <param name="at">Where its bytes go in the memory that all pieces of a packet share.</param>
/// <param name="length">How many they are.</param>
public delegate bool PieceMaker(PenRegion place, int at, out int length);

/// <summary>
/// What changed in the picture of one view since the iPad was last sent it (ADR 0023). A mark stays until the packet with its
/// tile is sealed. Without a whole picture that was sealed there is nothing to add tiles to, and nothing is marked. Used by one
/// thread, but for <see cref="Clear"/>, which mustn't come during another call.
/// </summary>
public sealed class ViewTiles(int width, int height)
{
    private readonly ChangedTiles _unsent = new(width, height);
    private readonly TilePieces _pieces = new(width, height);

    // Whether the iPad was sent a whole picture of this view, and all that changed since then is marked.
    private bool _hasCanvas;

    /// <summary>Whether no place of a change is left.</summary>
    public bool IsClear => _unsent.IsClear && _pieces.IsClear;

    /// <summary>The picture changed in these tiles.</summary>
    public void Add(ChangedTiles changed)
    {
        if (_hasCanvas)
            _unsent.Add(changed);
    }

    /// <summary>Makes the pieces of all that wasn't sent. False when a whole picture must go.</summary>
    public bool TryMake(PieceMaker make, out ReadOnlyMemory<TilePiece> pieces, out int length)
    {
        (pieces, length) = (default, 0);
        if (!_hasCanvas || !_pieces.TryJoin(_unsent))
            return false;
        var joined = _pieces.Pieces;
        foreach (ref var piece in joined.Span)
        {
            if (!make(_pieces.PlaceOf(piece), length, out var bytes))
            {
                length = 0;
                return false;
            }

            piece = piece with { Length = bytes };
            length += bytes;
        }

        pieces = joined;
        return true;
    }

    /// <summary>What was made last, whole or in pieces, was sealed, or it was refused and a whole picture must go.</summary>
    public void Sealed(bool isSealed)
    {
        Clear();
        _hasCanvas = isSealed;
    }

    public void Clear()
    {
        _unsent.Clear();
        _pieces.Clear();
        _hasCanvas = false;
    }
}
#endif
