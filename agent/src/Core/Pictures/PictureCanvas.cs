#if DEBUG
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Pictures;

/// <summary>
/// The grid of tiles over the lasting picture that the iPad keeps of a view (ADR 0023). It begins with a whole picture and
/// holds no pixels. Nothing uses it yet, and in development builds only.
/// </summary>
public sealed class PictureCanvas
{
    private readonly byte _view;
    private readonly ushort _number;
    private readonly int _width;
    private readonly int _height;
    private readonly int _side;

    private PictureCanvas(in PictureHeader picture)
    {
        (_view, _number) = (picture.View, picture.Canvas);
        (_width, _height) = (picture.Width, picture.Height);
        _side = picture.Tile * PictureCodec.TileUnitPixels;
        (Columns, Rows) = (Tiles(_width), Tiles(_height));

        int Tiles(int pixels) => (pixels + _side - 1) / _side;
    }

    public int Columns { get; }

    public int Rows { get; }

    /// <summary>
    /// The canvas that this picture begins. Null when no tiles follow it, or when a decoder wouldn't take its header.
    /// </summary>
    public static PictureCanvas? BeginWith(in PictureHeader picture) =>
        picture is { View: not 0, Canvas: not 0, Tile: >= PictureCodec.MinTile and <= PictureCodec.MaxTile }
            and { Width: > 0 and <= PictureCodec.MaxSidePixels, Height: > 0 and <= PictureCodec.MaxSidePixels }
            ? new PictureCanvas(picture)
            : null;

    /// <summary>
    /// Whether these pieces belong to this canvas, lie in its grid and cover no tile twice, so that all of them together are
    /// never larger than the canvas.
    /// </summary>
    public bool Takes(in TilesHeader header, ReadOnlySpan<TilePiece> pieces)
    {
        if (header.View != _view || header.Canvas != _number)
            return false;
        Span<bool> isCovered = stackalloc bool[Columns * Rows];
        foreach (var piece in pieces)
        {
            if (piece.Columns == 0 || piece.Rows == 0
                || piece.Column + piece.Columns > Columns || piece.Row + piece.Rows > Rows)
            {
                return false;
            }

            for (var row = piece.Row; row < piece.Row + piece.Rows; row++)
            {
                var covered = isCovered.Slice((row * Columns) + piece.Column, piece.Columns);
                if (covered.Contains(true))
                    return false;
                covered.Fill(true);
            }
        }

        return true;
    }

    /// <summary>Where a piece lies on the canvas, in pixels. The last column and row are cut off at its edge.</summary>
    public PenRegion PlaceOf(in TilePiece piece)
    {
        var (left, top) = (piece.Column * _side, piece.Row * _side);
        return new PenRegion(
            left, top, Math.Min(_width, left + (piece.Columns * _side)) - left,
            Math.Min(_height, top + (piece.Rows * _side)) - top);
    }
}
#endif
