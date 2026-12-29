using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>How a picture is written for each kind of client, and which canvas a client has (spec-v0 §5, "Tiles").</summary>
public sealed class PictureWriterTests
{
    private static readonly PenRegion Monitor = new(0, 0, 1920, 1080);
    private static readonly MirrorScope Agreed = new(new MonitorPlace("one", Monitor, 0), new PenRegion(480, 270, 960, 540));

    // 5 by 4 tiles, with cut ones at the edges.
    private static readonly PictureHeader Picture = Agreed.Header(3, Agreed.Area, 300, 200);
    private static readonly PictureHeader Behind = Agreed.Header(0, Agreed.Area, 30, 20);
    private static readonly TilePiece Piece = new(4, 3, 1, 1, 10);

    private readonly byte[] _inside = new byte[PictureCodec.MaxBytes];
    private readonly PictureWriter _writer;

    public PictureWriterTests() => _writer = new PictureWriter(Agreed, takesTiles: true, _inside);

    [Fact]
    public void A_client_without_the_bit_gets_the_same_bytes_as_ever_and_never_a_canvas()
    {
        var writer = new PictureWriter(Agreed, takesTiles: false, _inside);
        var expected = new byte[_inside.Length];
        byte[] jpeg = [1, 2, 3];

        Assert.Equal(PictureCodec.Encode(Picture, jpeg, expected), writer.Whole(Picture, jpeg));
        Assert.Equal(expected, _inside);
        writer.Sealed(true);
        Assert.False(writer.HasCanvas);
        Assert.Equal(0, writer.Tiles(Picture, [Piece], new byte[10]));

        Assert.Equal(PictureCodec.Encode(Behind, jpeg, expected), writer.Backdrop(Behind, jpeg));
        Assert.Equal(expected, _inside);
    }

    [Fact]
    public void Each_whole_picture_begins_a_canvas_with_the_next_number_and_after_the_last_comes_1()
    {
        for (var i = 1; i <= ushort.MaxValue + 2; i++)
        {
            Assert.NotEqual(0, _writer.Whole(Picture, [1]));
            if (i is not (1 or 2 or ushort.MaxValue or > ushort.MaxValue))
                continue;
            Assert.True(PictureCodec.TryDecode(_inside.AsSpan(0, 100), out var picture, out var jpeg, out _));
            var number = i <= ushort.MaxValue ? i : i - ushort.MaxValue;
            Assert.Equal(Picture with { Canvas = (ushort)number, Tile = 4 }, picture);
            Assert.Equal([1], jpeg.ToArray());
        }
    }

    [Fact]
    public void Tiles_go_only_after_a_whole_picture_was_sealed_and_until_something_was_not()
    {
        Assert.Equal(0, Tiles());
        _writer.Whole(Picture, [1]);
        Assert.Equal(0, Tiles());
        Assert.False(_writer.HasCanvas);

        _writer.Sealed(true);

        Assert.True(_writer.HasCanvas);
        Assert.NotEqual(0, Tiles());
        Assert.True(TilesCodec.TryDecode(
            _inside, new TilePiece[TilesCodec.MaxPieces], out var header, out var count, out var data, out _));
        Assert.Equal((new TilesHeader(3, 1), 1, 10), (header, count, data.Length));
        _writer.Sealed(true);
        Assert.NotEqual(0, Tiles());
        _writer.Sealed(false);
        Assert.False(_writer.HasCanvas);
        Assert.Equal(0, Tiles());

        _writer.Whole(Picture, [1]);
        _writer.Forget();
        _writer.Sealed(true);
        Assert.Equal(0, Tiles());
    }

    [Fact]
    public void A_backdrop_begins_no_canvas_and_leaves_the_one_there_is()
    {
        Begin();

        var length = _writer.Backdrop(Behind, [1, 2]);

        Assert.True(PictureCodec.TryDecode(_inside.AsSpan(0, length), out var picture, out var jpeg, out _));
        Assert.Equal(Behind, picture);
        Assert.Equal([1, 2], jpeg.ToArray());
        Assert.NotEqual(0, Tiles());
    }

    [Fact]
    public void All_have_one_of_the_fixed_sizes_and_nothing_of_a_larger_one_behind_them()
    {
        _inside.AsSpan().Fill(0xEE);
        Assert.Equal(16_000, Whole(8_000));
        AssertZeros(PictureCodec.CanvasHeaderBytes + 8_000, 16_000);
        _writer.Sealed(true);

        _inside.AsSpan().Fill(0xEE);
        Assert.Equal(8_000, Tiles() + PictureChannel.OverheadBytes);
        AssertZeros(TilesCodec.HeaderBytes + TilesCodec.EntryBytes + 10, 8_000);

        _inside.AsSpan().Fill(0xEE);
        Assert.Equal(8_000, _writer.Backdrop(Behind, [1]) + PictureChannel.OverheadBytes);
        AssertZeros(PictureCodec.CanvasHeaderBytes + 1, 8_000);

        void AssertZeros(int from, int size)
        {
            var end = size - PictureChannel.OverheadBytes;
            Assert.False(_inside.AsSpan(from, end - from).ContainsAnyExcept((byte)0));
            Assert.Equal(0xEE, _inside[end]);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_fits_in_no_packet_is_left_out(bool takesTiles)
    {
        var writer = new PictureWriter(Agreed, takesTiles, _inside);
        Assert.Equal(0, writer.Whole(Picture, new byte[PictureSizes.MaxJpegBytes + 1]));
        Assert.Equal(0, writer.Backdrop(Behind, new byte[PictureSizes.MaxJpegBytes + 1]));

        Assert.NotEqual(0, writer.Backdrop(Behind, new byte[PictureSizes.MaxJpegBytes]));
        Assert.NotEqual(0, writer.Whole(Picture, new byte[PictureSizes.MaxJpegBytes]));
        writer.Sealed(true);

        var most = PictureCodec.MaxBytes - TilesCodec.HeaderBytes - TilesCodec.EntryBytes;
        Assert.Equal(takesTiles, writer.Tiles(Picture, [Piece with { Length = most }], new byte[most]) > 0);
        Assert.Equal(0, writer.Tiles(Picture, [Piece with { Length = most + 1 }], new byte[most + 1]));
    }

    [Fact]
    public void Tiles_that_are_not_of_the_canvas_are_a_mistake()
    {
        Begin();
        TilePiece[][] wrong = [[Piece with { Column = 5 }], [Piece with { Rows = 2 }], [Piece, Piece]];
        foreach (var pieces in wrong)
        {
            Assert.Throws<InvalidOperationException>(
                () => _writer.Tiles(Picture, pieces, new byte[pieces.Length * 10]));
        }

        PictureHeader[] others = [Picture with { View = 4 }, Picture with { Width = 301 }, Picture with { Left = 0.3f }];
        foreach (var other in others)
            Assert.Throws<InvalidOperationException>(() => _writer.Tiles(other, [Piece], new byte[10]));

        Assert.NotEqual(0, Tiles());
    }

    [Fact]
    public void Nothing_from_outside_the_agreed_area_is_written()
    {
        var outside = Picture with { Left = 0.2f };

        Assert.Throws<InvalidOperationException>(() => _writer.Whole(outside, [1]));
        Assert.Throws<InvalidOperationException>(() => _writer.Backdrop(outside with { View = 0 }, [1]));
        Assert.False(_inside.AsSpan().ContainsAnyExcept((byte)0));
    }

    [Fact]
    public void It_says_whether_the_last_one_had_tiles()
    {
        Assert.False(_writer.WroteTiles);
        Begin();
        Assert.False(_writer.WroteTiles);
        Tiles();
        Assert.True(_writer.WroteTiles);
        _writer.Sealed(true);
        Whole(1);
        Assert.False(_writer.WroteTiles);
    }

#if DEBUG
    [Fact]
    public void It_says_how_large_the_last_one_was()
    {
        Whole(100);
        Assert.Equal((130, 7_971, 0, 1.0), Last());
        _writer.Sealed(true);
        Tiles();
        Assert.Equal((26, 7_971, 1, 0.05), Last());

        (int, int, int, double) Last() =>
            (_writer.Last.Bytes, _writer.Last.PaddedBytes, _writer.Last.Pieces, _writer.Last.Covered01);
    }
#endif

    private void Begin()
    {
        Whole(1);
        _writer.Sealed(true);
    }

    /// <summary>The size as it would be sealed.</summary>
    private int Whole(int jpeg) => _writer.Whole(Picture, new byte[jpeg]) + PictureChannel.OverheadBytes;

    private int Tiles() => _writer.Tiles(Picture, [Piece], new byte[10]);
}
