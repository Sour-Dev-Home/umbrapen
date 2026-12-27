#if DEBUG
using Umbrapen.Core.Pen;
using Umbrapen.Core.Pictures;
using Umbrapen.Core.Protocol;
using Umbrapen.Tests.Shared;

namespace Umbrapen.Core.Tests.Pictures;

/// <summary>From changed tiles to the pieces of a packet (ADR 0023). In a map, # is a tile that changed.</summary>
public sealed class TilePiecesTests
{
    private const int Side = ChangedTiles.Side;

    public static TheoryData<int> Seeds => LongRun.Seeds(5);

    [Theory]
    [InlineData("#....|.....|.....", "0,0,1,1")]
    [InlineData("##...|##...|.....", "0,0,2,2")]
    [InlineData("##...|.##..|.....", "0,0,2,1 1,1,2,1")]
    [InlineData("....#|.....|....#", "4,0,1,1 4,2,1,1")]
    public void Neighbours_go_as_one_piece(string map, string pieces)
    {
        var changed = Marked(map, out var width, out var height);
        var joined = new TilePieces(width, height);

        Assert.True(joined.TryJoin(changed));

        Assert.Equal(pieces, Text(joined.Pieces.Span));
        // The marks stay until the packet is sealed.
        Assert.False(changed.IsClear);
    }

    [Theory]
    [InlineData(6, true)]
    [InlineData(7, false)]
    [InlineData(10, false)]
    [InlineData(0, false)] // Nothing to send.
    public void Over_60_percent_of_the_tiles_a_whole_picture_goes(int tiles, bool isInPieces)
    {
        var changed = Marked(new string('#', tiles).PadRight(10, '.'), out var width, out var height);

        Assert.Equal(isInPieces, new TilePieces(width, height).TryJoin(changed));
    }

    [Fact]
    public void Thirty_two_pieces_go_as_they_are_and_more_are_joined_in_blocks()
    {
        // 16 single tiles in a row, and rows between them that have none.
        var (row, none) = (Repeated("#.", 16), new string('.', 32));
        var fits = Marked($"{row}|{none}|{row}|{none}", out var width, out var height);
        var joined = new TilePieces(width, height);
        Assert.True(joined.TryJoin(fits));
        Assert.Equal(32, joined.Pieces.Length);
        Assert.All(joined.Pieces.ToArray(), piece => Assert.Equal((1, 1), (piece.Columns, piece.Rows)));

        // Two tiles that touch at a corner: 40 pieces, and blocks of 2 by 2 cover twice as much.
        var corners = Marked($"{Repeated("#...", 15)}|{Repeated(".#..", 15)}|{Repeated("....", 15)}|{Repeated("#...", 15)}|"
            + Repeated(".#..", 15), out width, out height);
        Assert.False(new TilePieces(width, height).TryJoin(corners));

        // Three of the four tiles of each block: 60 pieces, and 30 blocks cover a third more.
        var (two, one, no) = (Repeated("##..", 15), Repeated("#...", 15), Repeated("....", 15));
        var threes = Marked($"{two}|{one}|{no}|{no}|{two}|{one}", out width, out height);
        joined = new TilePieces(width, height);
        Assert.True(joined.TryJoin(threes));
        Assert.Equal(30, joined.Pieces.Length);
        Assert.All(joined.Pieces.ToArray(), piece => Assert.Equal((2, 2), (piece.Columns, piece.Rows)));
    }

    [Fact]
    public void Blocks_end_at_the_edge_of_the_grid()
    {
        // 57 columns and 3 rows, so that the last block of 2 by 2 has one of each.
        var (two, one) = (Repeated("##..", 14) + "#", Repeated("#...", 14) + "#");
        var changed = Marked($"{two}|{one}|{two}", out var width, out var height, 10, 20);
        var joined = new TilePieces(width, height);

        Assert.True(joined.TryJoin(changed));

        var last = joined.Pieces.ToArray().Single(piece => piece.Column == 56);
        Assert.Equal((0, 1, 3), (last.Row, last.Columns, last.Rows));
        Assert.Equal(new PenRegion(56 * Side, 0, Side - 10, (3 * Side) - 20), joined.PlaceOf(last));
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Any_change_goes_in_pieces_that_a_canvas_takes_or_as_a_whole(int seed)
    {
        var random = new Random(seed);
        var wholes = 0;
        for (var round = 0; round < 500; round++)
        {
            var (width, height) = (random.Next(1, 1921), random.Next(1, 1921));
            var canvas = PictureCanvas.BeginWith(
                new PictureHeader(1, (ushort)width, (ushort)height, 0, 0, 1, 1, 1, Side / PictureCodec.TileUnitPixels))!;
            var marks = new bool[canvas.Columns * canvas.Rows];
            var share = random.NextDouble() * random.NextDouble();
            for (var i = 0; i < marks.Length; i++)
                marks[i] = random.NextDouble() < share;
            var joined = new TilePieces(width, height);
            var tiles = marks.Count(mark => mark);
            if (!joined.TryJoin(Marked(marks, canvas.Columns, width, height)))
            {
                wholes++;
                continue;
            }

            var pieces = joined.Pieces.Span;
            Assert.InRange(pieces.Length, 1, TilesCodec.MaxPieces);
            Assert.InRange(tiles, 1, marks.Length * TilePieces.MostTiles01);
            Assert.True(canvas.Takes(new TilesHeader(1, 1), pieces));
            var covered = 0;
            foreach (var piece in pieces)
            {
                Assert.Equal(canvas.PlaceOf(piece), joined.PlaceOf(piece));
                covered += piece.Columns * piece.Rows;
                for (var row = (int)piece.Row; row < piece.Row + piece.Rows; row++)
                    marks.AsSpan((row * canvas.Columns) + piece.Column, piece.Columns).Clear();
            }

            Assert.DoesNotContain(true, marks);
            Assert.InRange(covered, tiles, (2 * tiles) - 1);
        }

        // The control.
        Assert.InRange(wholes, 10, 490);
    }

    [Fact]
    public void No_place_is_left_after_clearing()
    {
        var changed = Marked(".#....", out var width, out var height);
        var joined = new TilePieces(width, height);
        Assert.True(joined.TryJoin(changed));
        Assert.False(joined.IsClear);

        joined.Clear();

        Assert.True(joined.IsClear);
        Assert.True(joined.Pieces.IsEmpty);
    }

    /// <summary>The marks of a map, in a picture whose last column and row may be cut.</summary>
    internal static ChangedTiles Marked(string map, out int width, out int height, int cutRight = 0, int cutBottom = 0)
    {
        var rows = map.Split('|');
        (width, height) = ((rows[0].Length * Side) - cutRight, (rows.Length * Side) - cutBottom);
        return Marked([.. string.Concat(rows).Select(tile => tile == '#')], rows[0].Length, width, height);
    }

    private static ChangedTiles Marked(bool[] marks, int columns, int width, int height)
    {
        var changed = new ChangedTiles(width, height);
        byte[] after = [1, 1, 1, 1];
        for (var i = 0; i < marks.Length; i++)
        {
            if (marks[i])
                changed.CopyRow(after, new byte[4], i / columns * Side, i % columns * Side);
        }

        return changed;
    }

    private static string Repeated(string tiles, int times) => string.Concat(Enumerable.Repeat(tiles, times));

    private static string Text(ReadOnlySpan<TilePiece> pieces) => string.Join(
        ' ', pieces.ToArray().Select(piece => $"{piece.Column},{piece.Row},{piece.Columns},{piece.Rows}"));
}
#endif
