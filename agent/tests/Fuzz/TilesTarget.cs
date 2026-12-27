#if DEBUG
using Umbrapen.Core.Pictures;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Fuzz;

/// <summary>
/// What is inside the packets of pictures, one after another, as a client that takes tiles reads them (spec-v0 §5, "Tiles"):
/// whole pictures that begin a canvas, and tiles that are painted on it. A release has none of it.
/// </summary>
internal static class TilesTarget
{
    public static void Run(ReadOnlySpan<byte> input)
    {
        var script = new Script(input);
        Span<TilePiece> pieces = stackalloc TilePiece[TilesCodec.MaxPieces];
        PictureCanvas? canvas = null;
        PictureHeader begun = default;
        while (!script.IsOver)
        {
            var content = script.Bytes();
            if (TilesCodec.IsTiles(content))
            {
                if (!TilesCodec.TryDecode(content, pieces, out var header, out var count, out var data, out var error))
                {
                    Assert.True(error != DecodeError.None, "Refused without a reason");
                    Assert.Equal((default(TilesHeader), 0, 0), (header, count, data.Length), "Something of a refused packet");
                    continue;
                }

                Assert.True(error == DecodeError.None, "Taken with an error");
                SameBytes(content, header, pieces[..count], data);
                if (canvas is null)
                    continue;
                var isTaken = canvas.Takes(header, pieces[..count]);
                Assert.Equal(Fits(begun, header, pieces[..count]), isTaken, "Taken by the canvas");
                if (isTaken)
                    InsideAndApart(canvas, pieces[..count], begun.Width, begun.Height);
            }
            else if (PictureCodec.TryDecode(content, out var picture, out var jpeg, out _) && picture is { } whole)
            {
                Assert.True(!jpeg.IsEmpty, "A picture without an image");
                if (whole.View == 0)
                    continue;
                canvas = PictureCanvas.BeginWith(whole);
                Assert.Equal(whole.Canvas != 0, canvas is not null, "A canvas");
                begun = whole;
            }
        }
    }

    /// <summary>What was read is written as the same bytes, but for a newer version's longer header and the padding.</summary>
    private static void SameBytes(
        ReadOnlySpan<byte> content, in TilesHeader header, ReadOnlySpan<TilePiece> pieces, ReadOnlySpan<byte> data)
    {
        long inPieces = 0;
        foreach (var piece in pieces)
        {
            Assert.True(piece.Length > 0, "A piece without data");
            inPieces += piece.Length;
        }

        Assert.Equal(inPieces, data.Length, "The pieces' data");
        if (content[1] != TilesCodec.HeaderBytes || content[6] != TilesCodec.EntryBytes)
            return;
        var used = TilesCodec.HeaderBytes + (pieces.Length * TilesCodec.EntryBytes) + data.Length;
        var written = new byte[used];
        Assert.Equal(used, TilesCodec.Encode(header, pieces, data, used, written), "Length");
        Assert.Bytes(content[..used], written, "Written as something else");
    }

    /// <summary>
    /// What a canvas must say to these pieces, in the plainest way: it is theirs, each begins and ends inside the picture, and
    /// no two share a tile.
    /// </summary>
    private static bool Fits(in PictureHeader whole, in TilesHeader header, ReadOnlySpan<TilePiece> pieces)
    {
        if (header != new TilesHeader(whole.View, whole.Canvas))
            return false;
        var side = whole.Tile * PictureCodec.TileUnitPixels;
        for (var i = 0; i < pieces.Length; i++)
        {
            var one = pieces[i];
            // The last tile begins inside the picture. It may be cut off.
            if ((one.Column + one.Columns - 1) * side >= whole.Width || (one.Row + one.Rows - 1) * side >= whole.Height)
                return false;
            foreach (var other in pieces[(i + 1)..])
            {
                if (one.Column < other.Column + other.Columns && other.Column < one.Column + one.Columns
                    && one.Row < other.Row + other.Rows && other.Row < one.Row + one.Rows)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Each piece lies on the canvas, and no pixel is painted twice.</summary>
    private static void InsideAndApart(PictureCanvas canvas, ReadOnlySpan<TilePiece> pieces, int width, int height)
    {
        for (var i = 0; i < pieces.Length; i++)
        {
            var one = canvas.PlaceOf(pieces[i]);
            Assert.True(
                one.Left >= 0 && one.Top >= 0 && one.Left + one.Width <= width && one.Top + one.Height <= height,
                $"Outside the canvas: {one}");
            foreach (var piece in pieces[(i + 1)..])
            {
                var other = canvas.PlaceOf(piece);
                Assert.True(
                    one.Left + one.Width <= other.Left || other.Left + other.Width <= one.Left
                    || one.Top + one.Height <= other.Top || other.Top + other.Height <= one.Top,
                    $"Painted twice: {one}, {other}");
            }
        }
    }
}
#endif
