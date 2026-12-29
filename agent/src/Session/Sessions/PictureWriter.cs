using Umbrapen.Core.Pen;
using Umbrapen.Core.Pictures;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// Writes the pictures of one mirroring as its client takes them (spec-v0 §5, "Tiles"): for one that takes tiles with the
/// longer header, in one of the fixed sizes, and in pieces once it has a canvas. For any other as they always were. It also
/// knows which canvas that client has. Used by the thread that sends.
/// </summary>
/// <param name="agreed">What the user agreed to show.</param>
/// <param name="takesTiles">Whether the client said so.</param>
/// <param name="inside">Where the packets' content goes, all of <see cref="PictureCodec.MaxBytes"/>.</param>
internal sealed partial class PictureWriter(MirrorScope agreed, bool takesTiles, byte[] inside)
{
    private const byte Tile = ChangedTiles.Side / PictureCodec.TileUnitPixels;

    // The whole picture that began the canvas. Null when the client has none, or may have none.
    private PictureHeader? _whole;
    private PictureCanvas? _canvas;

    // A whole picture that isn't sealed yet.
    private PictureHeader? _made;
    private ushort _number;

    /// <summary>Whether the client has a canvas that tiles can go onto.</summary>
    public bool HasCanvas => _canvas is not null;

    /// <summary>Whether what was written last are tiles. They don't say themselves which view they are of.</summary>
    public bool WroteTiles { get; private set; }

    /// <summary>A whole picture of the view. Gives the length of the content, or 0 when it doesn't fit in a packet.</summary>
    public int Whole(in PictureHeader picture, ReadOnlySpan<byte> jpeg)
    {
        Check(picture);
        _made = null;
        if (!takesTiles)
            return Encode(picture, jpeg);
        var header = picture with { Canvas = _number = (ushort)((_number % ushort.MaxValue) + 1), Tile = Tile };
        var length = Encode(header, jpeg);
        if (length > 0)
            _made = header;
        return length;
    }

    /// <summary>The same for a small picture of the whole agreed area. No tiles follow it.</summary>
    public int Backdrop(in PictureHeader picture, ReadOnlySpan<byte> jpeg)
    {
        Check(picture);
        return Encode(picture, jpeg);
    }

    /// <summary>
    /// Only what changed. A type 4 names no area itself, so its canvas is looked at (spec-v0 §5, "The agent checks").
    /// </summary>
    /// <param name="picture">Which picture they are of.</param>
    /// <param name="pieces">Where they lie and how long they are.</param>
    /// <param name="data">Their JPEGs, one after another.</param>
    /// <returns>The length of the content, or 0 when a whole picture must go.</returns>
    /// <exception cref="InvalidOperationException">A mistake in the source: they aren't pieces of the canvas.</exception>
    public int Tiles(in PictureHeader picture, ReadOnlySpan<TilePiece> pieces, ReadOnlySpan<byte> data)
    {
        if (_whole is not { } whole || _canvas is not { } canvas || pieces.IsEmpty)
            return 0;
        Check(whole);
        var header = new TilesHeader(whole.View, whole.Canvas);
        if (picture with { Canvas = whole.Canvas, Tile = whole.Tile } != whole || !canvas.Takes(header, pieces))
            throw new InvalidOperationException("Tiles of another picture.");
        var content = TilesCodec.HeaderBytes + (pieces.Length * TilesCodec.EntryBytes) + data.Length;
        if (content > PictureCodec.MaxBytes)
            return 0;
        var length = TilesCodec.Encode(header, pieces, data, PictureSizes.Padded(content), inside);
        WroteTiles = true;
        Measure(content, length, pieces);
        return length;
    }

    /// <summary>
    /// What <see cref="Whole"/> or <see cref="Tiles"/> wrote last was sealed. Or it wasn't, and then the client may lack what
    /// the source thinks it has, so the next one is a whole picture.
    /// </summary>
    public void Sealed(bool isSealed)
    {
        if (!isSealed)
            Forget();
        else if (_made is { } made)
            (_whole, _canvas, _made) = (made, PictureCanvas.BeginWith(made), null);
    }

    /// <summary>The client wiped its canvas, or nothing may be added to it any more.</summary>
    public void Forget() => (_whole, _canvas, _made) = (null, null, null);

    // A mistake in the source. The thread's handler reports it, and the end of the thread ends the mirroring.
    private void Check(in PictureHeader picture)
    {
        if (!agreed.Holds(picture))
            throw new InvalidOperationException("A picture reaches outside the agreed area.");
    }

    private int Encode(in PictureHeader picture, ReadOnlySpan<byte> jpeg)
    {
        // One that doesn't fit in a packet is left out.
        if (jpeg.Length > PictureSizes.MaxJpegBytes)
            return 0;
        var length = takesTiles
            ? PictureCodec.EncodePadded(
                picture, jpeg, PictureSizes.Padded(PictureCodec.CanvasHeaderBytes + jpeg.Length), inside)
            : PictureCodec.Encode(picture, jpeg, inside);
        WroteTiles = false;
        Measure(takesTiles ? PictureCodec.CanvasHeaderBytes + jpeg.Length : length, length, []);
        return length;
    }

    /// <summary>For the figures. Gone from a release (PictureWriter.Measuring.cs).</summary>
    /// <param name="bytes">Of what was written, without its padding.</param>
    /// <param name="paddedBytes">With it.</param>
    /// <param name="pieces">None for a whole picture.</param>
    partial void Measure(int bytes, int paddedBytes, ReadOnlySpan<TilePiece> pieces);
}
