#if DEBUG
using Umbrapen.Core.Delay;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Session.Sessions;

/// <summary>What the figures need of what was written, in development builds only.</summary>
internal sealed partial class PictureWriter
{
    public SentPicture Last { get; private set; }

    partial void Measure(int bytes, int paddedBytes, ReadOnlySpan<TilePiece> pieces)
    {
        var tiles = 0;
        foreach (var piece in pieces)
            tiles += piece.Columns * piece.Rows;
        Last = new SentPicture(
            bytes, paddedBytes, pieces.Length,
            _canvas is { } canvas && tiles > 0 ? (double)tiles / (canvas.Columns * canvas.Rows) : 1);
    }
}
#endif
