#if DEBUG
using System.Buffers.Binary;
using System.Text.Json.Nodes;
using Umbrapen.Core.Pictures;
using Umbrapen.Core.Protocol;
using Umbrapen.Tests.Shared;

namespace Umbrapen.Core.Tests.Protocol;

/// <summary>What only a client that takes tiles gets, with docs/protocol/vectors/tiles.json.</summary>
public sealed class TilesCodecTests
{
    private static readonly JsonNode File_ = JsonNode.Parse(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "vectors", "tiles.json")))!;

    private static readonly IReadOnlyDictionary<string, JsonObject> Packets = Named("packets");
    private static readonly IReadOnlyDictionary<string, JsonObject> Sequences = Named("sequences");

    public static TheoryData<string> ValidNames => [.. Packets.Keys.Where(k => Packets[k]["error"] is null)];

    public static TheoryData<string> InvalidNames => [.. Packets.Keys.Where(k => Packets[k]["error"] is not null)];

    // The agent makes JPEGs and never reads one.
    public static TheoryData<string> SequenceNames =>
        [.. Sequences.Keys.Where(k => Sequences[k]["of_jpeg"] is null)];

    public static TheoryData<int> Seeds => LongRun.Seeds(3);

    [Theory]
    [MemberData(nameof(ValidNames))]
    public void Valid_bytes_decode_and_encode_as_documented(string name)
    {
        var bytes = Vectors.Bytes(Packets[name]);
        // As a buffer that held another picture.
        var made = new byte[bytes.Length];
        Array.Fill(made, (byte)0xEE);
        var reencodes = (bool?)Packets[name]["reencodes"] ?? true;
        if (TilesCodec.IsTiles(bytes))
        {
            var pieces = new TilePiece[TilesCodec.MaxPieces];
            Assert.True(
                TilesCodec.TryDecode(bytes, pieces, out var header, out var count, out var data, out var error),
                $"{error}");
            AssertSame(Packets[name]["tiles"], Json(header, pieces.AsSpan(0, count), data));
            if (!reencodes)
                return;
            Assert.Equal(
                bytes.Length, TilesCodec.Encode(header, pieces.AsSpan(0, count), data, bytes.Length, made));
        }
        else
        {
            Assert.True(PictureCodec.TryDecode(bytes, out var picture, out var jpeg, out var error), $"{error}");
            AssertSame(Packets[name]["picture"], Json(picture!.Value, jpeg));
            if (!reencodes)
                return;
            Assert.Equal(bytes.Length, PictureCodec.EncodePadded(picture.Value, jpeg, bytes.Length, made));
        }

        Assert.Equal(bytes, made);

        static void AssertSame(JsonNode? expected, JsonNode actual) =>
            Assert.True(JsonNode.DeepEquals(expected, actual), $"Decoded {actual.ToJsonString()}");
    }

    [Theory]
    [MemberData(nameof(InvalidNames))]
    public void Invalid_bytes_are_rejected_with_the_documented_error(string name)
    {
        var bytes = Vectors.Bytes(Packets[name]);
        DecodeError error;
        if (TilesCodec.IsTiles(bytes))
        {
            Assert.False(TilesCodec.TryDecode(
                bytes, new TilePiece[TilesCodec.MaxPieces], out var header, out var count, out var data, out error));
            Assert.Equal((default, 0), (header, count));
            Assert.True(data.IsEmpty);
        }
        else
        {
            Assert.False(PictureCodec.TryDecode(bytes, out var picture, out var jpeg, out error));
            Assert.Null(picture);
            Assert.True(jpeg.IsEmpty);
        }

        Assert.Equal((string)Packets[name]["error"]!, error.ToString());
    }

    [Theory]
    [MemberData(nameof(SequenceNames))]
    public void A_canvas_takes_what_is_documented(string name)
    {
        PictureCanvas? canvas = null;
        foreach (var step in Sequences[name]["packets"]!.AsArray())
        {
            var bytes = Vectors.Bytes(step!.AsObject());
            var isTaken = true;
            var places = new JsonArray();
            if (TilesCodec.IsTiles(bytes))
            {
                var pieces = new TilePiece[TilesCodec.MaxPieces];
                Assert.True(TilesCodec.TryDecode(bytes, pieces, out var header, out var count, out _, out _));
                isTaken = count == 0 || (canvas is not null && canvas.Takes(header, pieces.AsSpan(0, count)));
                for (var i = 0; isTaken && i < count; i++)
                {
                    var place = canvas!.PlaceOf(pieces[i]);
                    places.Add(new JsonArray(place.Left, place.Top, place.Width, place.Height));
                }
            }
            else
            {
                Assert.True(PictureCodec.TryDecode(bytes, out var picture, out _, out _));
                if (PictureCodec.IsPaused(bytes))
                    canvas = null;
                else if (picture is { View: not 0 } whole)
                    canvas = PictureCanvas.BeginWith(whole);
            }

            Assert.Equal((bool)step["taken"]!, isTaken);
            Assert.True(JsonNode.DeepEquals(step["pieces"] ?? new JsonArray(), places), places.ToJsonString());
        }
    }

    [Fact]
    public void Another_type_and_nothing_at_all_are_no_tiles()
    {
        var pieces = new TilePiece[TilesCodec.MaxPieces];
        Assert.False(TilesCodec.TryDecode([], pieces, out _, out _, out _, out var error));
        Assert.Equal(DecodeError.TooShort, error);
        Assert.False(TilesCodec.TryDecode([1, 7, 0, 0, 0, 0, 9], pieces, out _, out _, out _, out error));
        Assert.Equal(DecodeError.UnknownType, error);
        Assert.False(TilesCodec.IsTiles([]));
        // So the agent never takes tiles for a picture of the view, whose answer gives the pen back.
        Assert.True(PictureCodec.TryDecode([4, 7, 1, 1, 0, 0, 9], out var picture, out _, out _));
        Assert.Null(picture);
    }

    [Fact]
    public void Content_above_the_largest_size_is_rejected_and_never_written()
    {
        var header = new TilesHeader(1, 1);
        TilePiece[] one = [new(0, 0, 1, 1, 4)];
        var buffer = new byte[PictureCodec.MaxBytes + 1];
        var pieces = new TilePiece[TilesCodec.MaxPieces];

        Assert.Equal(PictureCodec.MaxBytes, TilesCodec.Encode(header, one, new byte[4], PictureCodec.MaxBytes, buffer));
        Assert.True(TilesCodec.TryDecode(
            buffer.AsSpan(0, PictureCodec.MaxBytes), pieces, out _, out _, out var data, out _));
        Assert.Equal(4, data.Length);
        Assert.False(TilesCodec.TryDecode(buffer, pieces, out _, out _, out _, out var error));
        Assert.Equal(DecodeError.OutOfRange, error);

        const int Smallest = TilesCodec.HeaderBytes + TilesCodec.EntryBytes + 4;
        Assert.Equal(Smallest, TilesCodec.Encode(header, one, new byte[4], Smallest, buffer));
        Assert.Throws<ArgumentException>(() => TilesCodec.Encode(header, one, new byte[4], Smallest - 1, buffer));
        Assert.Throws<ArgumentException>(
            () => TilesCodec.Encode(header, one, new byte[4], PictureCodec.MaxBytes + 1, buffer));
        Assert.Throws<ArgumentException>(() => TilesCodec.Encode(header, one, new byte[4], 30, new byte[29]));
        Assert.Throws<ArgumentException>(() => TilesCodec.Encode(header, one, new byte[5], 30, buffer));
        Assert.Throws<ArgumentException>(() => TilesCodec.Encode(header, new TilePiece[33], [], 400, buffer));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => TilesCodec.TryDecode(buffer, new TilePiece[31], out _, out _, out _, out _));

        var picture = new PictureHeader(1, 4, 2, 0, 0, 1, 1, 1, 4);
        const int WithPicture = PictureCodec.CanvasHeaderBytes + 4;
        Assert.Equal(WithPicture, PictureCodec.EncodePadded(picture, new byte[4], WithPicture, buffer));
        Assert.Throws<ArgumentException>(
            () => PictureCodec.EncodePadded(picture, new byte[4], WithPicture - 1, buffer));
        Assert.Throws<ArgumentException>(() => PictureCodec.EncodePadded(picture, [], WithPicture, buffer));
        Assert.Throws<ArgumentException>(
            () => PictureCodec.EncodePadded(picture, new byte[4], PictureCodec.MaxBytes + 1, buffer));
        Assert.Throws<ArgumentException>(() => PictureCodec.EncodePadded(picture, new byte[4], 40, new byte[39]));
    }

    [Fact]
    public void A_client_without_tiles_gets_todays_bytes()
    {
        var today = new PictureHeader(3, 200, 100, 0, 0, 1, 1);
        var (old, made) = (new byte[30], new byte[30]);

        var length = PictureCodec.Encode(today, [1, 2, 3], old);

        Assert.Equal(length, PictureCodec.Encode(today with { Canvas = 5, Tile = 4 }, [1, 2, 3], made));
        Assert.Equal(PictureCodec.HeaderBytes + 3, length);
        Assert.Equal(PictureCodec.HeaderBytes, made[1]);
        Assert.Equal(old, made);
    }

    [Theory]
    [InlineData(0, 1, 1, 4)]
    [InlineData(1, 0, 1, 4)]
    [InlineData(1, 1, 0, 4)]
    [InlineData(1, 1, 1921, 4)]
    [InlineData(1, 1, 1, 1)]
    [InlineData(1, 1, 1, 9)]
    public void No_canvas_begins_with_a_header_that_no_decoder_takes(byte view, ushort number, ushort width, byte tile) =>
        Assert.Null(PictureCanvas.BeginWith(new PictureHeader(view, width, 1, 0, 0, 1, 1, number, tile)));

    [Theory]
    [InlineData(1920, 1440, 4, 30, 23)]
    [InlineData(1920, 1920, 2, 60, 60)]
    [InlineData(1, 1, 8, 1, 1)]
    [InlineData(128, 129, 8, 1, 2)]
    public void The_grid_covers_the_canvas(ushort width, ushort height, byte tile, int columns, int rows)
    {
        var canvas = PictureCanvas.BeginWith(new PictureHeader(1, width, height, 0, 0, 1, 1, 1, tile))!;

        Assert.Equal((columns, rows), (canvas.Columns, canvas.Rows));
        var all = new TilePiece(0, 0, (byte)columns, (byte)rows, 1);
        Assert.True(canvas.Takes(new TilesHeader(1, 1), [all]));
        Assert.Equal((0, 0, width, height), Tuple(canvas, all));
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Any_tiles_are_refused_or_stay_inside_their_packet_and_canvas(int seed)
    {
        var random = new Random(seed);
        var canvas = PictureCanvas.BeginWith(new PictureHeader(1, 200, 100, 0, 0, 1, 1, 1, 4))!;
        var pieces = new TilePiece[TilesCodec.MaxPieces];
        var (read, taken) = (0, 0);
        for (var i = 0; i < 60_000; i++)
        {
            var bytes = new byte[random.Next(1, 200)];
            random.NextBytes(bytes);
            bytes[0] = 4;
            if (bytes.Length >= TilesCodec.HeaderBytes && random.Next(10) != 0)
            {
                bytes[1] = (byte)random.Next(6, 10);
                bytes[2] = 1;
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(3), 1);
                bytes[5] = (byte)random.Next(5);
                bytes[6] = (byte)random.Next(8, 12);
                for (var at = 7; at < bytes.Length; at++)
                    bytes[at] = (byte)(random.Next(40) == 0 ? random.Next(256) : random.Next(3));
                // Lengths and kinds that are allowed.
                for (int at = bytes[1], n = 0; n < bytes[5] && at + 9 <= bytes.Length; n++, at += bytes[6])
                {
                    if (random.Next(20) == 0)
                        continue;
                    bytes[at] = 1;
                    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(at + 5), (uint)random.Next(30));
                }
            }

            var before = GC.GetAllocatedBytesForCurrentThread();
            var isRead = TilesCodec.TryDecode(
                bytes, pieces, out var header, out var count, out var data, out var error);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

            Assert.Equal(isRead, error == DecodeError.None);
            if (!isRead)
                continue;
            read++;
            Assert.InRange(count, 0, TilesCodec.MaxPieces);
            Assert.Equal(data.Length, pieces.Take(count).Sum(piece => (long)piece.Length));
            Assert.True(data.Length + TilesCodec.HeaderBytes + (count * TilesCodec.EntryBytes) <= bytes.Length);
            if (count == 0 || !canvas.Takes(header, pieces.AsSpan(0, count)))
                continue;
            taken++;
            // Each pixel at most once, by a model that knows no tiles.
            var pixels = new bool[200, 100];
            foreach (var piece in pieces.AsSpan(0, count))
            {
                var (left, top, width, height) = Tuple(canvas, piece);
                for (var x = left; x < left + width; x++)
                {
                    for (var y = top; y < top + height; y++)
                    {
                        Assert.False(pixels[x, y]);
                        pixels[x, y] = true;
                    }
                }
            }
        }

        Assert.True(read > 1_000 && taken > 200, $"{read} read and {taken} taken, so little was tested");
    }

    [Fact]
    public void A_client_says_that_it_takes_tiles_with_a_bit_of_its_own()
    {
        Assert.True(Hello(0x100).CanTakeTiles);
        Assert.False(Hello(0xFEFF).CanTakeTiles);
        Assert.False(Hello(0x100).HasOwnPenFeel);

        static Message.Hello Hello(ushort capabilities) => new(1, 0, 0, ClientKind.Native, capabilities, 1, 1);
    }

    private static (int Left, int Top, int Width, int Height) Tuple(PictureCanvas canvas, in TilePiece piece)
    {
        var place = canvas.PlaceOf(piece);
        return (place.Left, place.Top, place.Width, place.Height);
    }

    private static Dictionary<string, JsonObject> Named(string part) =>
        File_[part]!.AsArray().ToDictionary(v => (string)v!["name"]!, v => v!.AsObject());

    private static JsonObject Json(in PictureHeader picture, ReadOnlySpan<byte> jpeg) => new()
    {
        ["view"] = picture.View,
        ["width"] = picture.Width,
        ["height"] = picture.Height,
        ["canvas"] = picture.Canvas,
        ["tile"] = picture.Tile,
        ["jpeg"] = Convert.ToHexStringLower(jpeg),
    };

    private static JsonObject Json(in TilesHeader header, ReadOnlySpan<TilePiece> pieces, ReadOnlySpan<byte> data)
    {
        var all = new JsonArray();
        foreach (var piece in pieces)
        {
            all.Add(new JsonObject
            {
                ["column"] = piece.Column,
                ["row"] = piece.Row,
                ["columns"] = piece.Columns,
                ["rows"] = piece.Rows,
                ["data"] = Convert.ToHexStringLower(data[..piece.Length]),
            });
            data = data[piece.Length..];
        }

        return new JsonObject { ["view"] = header.View, ["canvas"] = header.Canvas, ["pieces"] = all };
    }
}
#endif
