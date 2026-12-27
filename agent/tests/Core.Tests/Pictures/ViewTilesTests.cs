#if DEBUG
using Umbrapen.Core.Pen;
using Umbrapen.Core.Pictures;

namespace Umbrapen.Core.Tests.Pictures;

/// <summary>What is still to be sent of a view.</summary>
public sealed class ViewTilesTests
{
    private const int Side = ChangedTiles.Side;

    private readonly ViewTiles _tiles = new(4 * Side, 3 * Side);
    private readonly List<(PenRegion Place, int At)> _made = [];

    [Fact]
    public void Before_a_whole_picture_was_sealed_nothing_is_marked_and_nothing_goes_in_pieces()
    {
        Change("#...|....|....");
        Assert.True(_tiles.IsClear);
        Assert.False(Make());

        _tiles.Sealed(true);
        Change("#...|....|....");

        Assert.True(Make());
    }

    [Fact]
    public void Pieces_are_made_one_after_the_other_with_their_lengths()
    {
        _tiles.Sealed(true);
        Change("#...|....|..##");

        Assert.True(_tiles.TryMake(Tens, out var pieces, out var length));

        Assert.Equal(20, length);
        Assert.Equal([10, 10], pieces.ToArray().Select(piece => piece.Length));
        Assert.Equal(
            [(new PenRegion(0, 0, Side, Side), 0), (new PenRegion(2 * Side, 2 * Side, 2 * Side, Side), 10)], _made);
    }

    [Fact]
    public void A_mark_stays_until_its_packet_is_sealed()
    {
        _tiles.Sealed(true);
        Change("#...|....|....");
        // One that can't be made, and then one that nobody seals.
        Assert.False(_tiles.TryMake(None, out _, out _));
        Assert.True(Make());
        Change("...#|....|....");
        Assert.True(_tiles.TryMake(Tens, out var pieces, out _));
        Assert.Equal(2, pieces.Length);

        _tiles.Sealed(true);

        Assert.True(_tiles.IsClear);
        Assert.False(Make());
        Change("....|....|#...");
        Assert.True(_tiles.TryMake(Tens, out pieces, out _));
        var piece = Assert.Single(pieces.ToArray());
        Assert.Equal((0, 2), (piece.Column, piece.Row));

        static bool None(PenRegion place, int at, out int length)
        {
            length = 0;
            return false;
        }
    }

    [Fact]
    public void After_a_refusal_only_a_whole_picture_can_go()
    {
        _tiles.Sealed(true);
        Change("#...|....|....");
        Assert.True(Make());

        _tiles.Sealed(false);

        Assert.False(Make());
        Change(".#..|....|....");
        Assert.False(Make());
        _tiles.Sealed(true);
        Assert.True(_tiles.IsClear);
    }

    [Fact]
    public void Clearing_leaves_no_place_and_no_picture_to_add_to()
    {
        _tiles.Sealed(true);
        Change("#...|....|....");
        Assert.True(Make());
        Assert.False(_tiles.IsClear);

        _tiles.Clear();

        Assert.True(_tiles.IsClear);
        Change("#...|....|....");
        Assert.False(Make());
    }

    private bool Make() => _tiles.TryMake(Tens, out _, out _);

    private bool Tens(PenRegion place, int at, out int length)
    {
        _made.Add((place, at));
        length = 10;
        return true;
    }

    private void Change(string map) => _tiles.Add(TilePiecesTests.Marked(map, out _, out _));
}
#endif
