using System.Text.Json.Nodes;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Tests.Protocol;

/// <summary>The contents of the agent's mirroring packets, with docs/protocol/vectors/pictures.json.</summary>
public class PictureCodecTests
{
    private static readonly IReadOnlyDictionary<string, JsonObject> All = JsonNode
        .Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "vectors", "pictures.json")))!
        .AsArray().ToDictionary(v => (string)v!["name"]!, v => v!.AsObject());

    public static TheoryData<string> ValidNames => [.. All.Keys.Where(k => All[k]["error"] is null)];

    public static TheoryData<string> InvalidNames => [.. All.Keys.Where(k => All[k]["error"] is not null)];

    [Theory]
    [MemberData(nameof(ValidNames))]
    public void Valid_bytes_decode_and_encode_as_documented(string name)
    {
        var bytes = Vectors.Bytes(All[name]);

        Assert.True(PictureCodec.TryDecode(bytes, out var picture, out var jpeg, out var error), $"{error}");

        var expected = All[name]["picture"];
        var reencodes = (bool?)All[name]["reencodes"] ?? true;
        var made = new byte[bytes.Length];
        if (picture is not { } header)
        {
            Assert.Null(expected);
            Assert.True(jpeg.IsEmpty);
            var isPaused = (bool?)All[name]["paused"] ?? false;
            Assert.Equal(isPaused, PictureCodec.IsPaused(bytes));
            if (!reencodes)
                return;
#if DEBUG
            Assert.Equal(!isPaused, PictureCodec.IsKeepAlive(bytes));
#endif
            Assert.Equal(
                bytes.Length, isPaused ? PictureCodec.EncodePaused(made) : PictureCodec.EncodeKeepAlive(made));
        }
        else
        {
            var actual = new JsonObject
            {
                ["view"] = header.View,
                ["width"] = header.Width,
                ["height"] = header.Height,
                ["left"] = (double)header.Left,
                ["top"] = (double)header.Top,
                ["right"] = (double)header.Right,
                ["bottom"] = (double)header.Bottom,
                ["jpeg"] = Convert.ToHexStringLower(jpeg),
            };
            Assert.True(JsonNode.DeepEquals(expected, actual), $"Decoded {actual.ToJsonString()}");
            if (!reencodes)
                return;
            Assert.Equal(bytes.Length, PictureCodec.Encode(header, jpeg, made));
        }

        Assert.Equal(bytes, made);
    }

    [Theory]
    [MemberData(nameof(InvalidNames))]
    public void Invalid_bytes_are_rejected_with_the_documented_error(string name)
    {
        var vector = All[name];

        Assert.False(PictureCodec.TryDecode(Vectors.Bytes(vector), out var picture, out var jpeg, out var error));

        Assert.Null(picture);
        Assert.True(jpeg.IsEmpty);
        Assert.Equal((string)vector["error"]!, error.ToString());
    }

    [Fact]
    public void Content_above_the_largest_size_is_rejected_and_never_written()
    {
        var header = new PictureHeader(1, 4, 2, 0, 0, 1, 1);
        var most = PictureCodec.MaxBytes - PictureCodec.HeaderBytes;
        var buffer = new byte[PictureCodec.MaxBytes + 1];

        Assert.Equal(PictureCodec.MaxBytes, PictureCodec.Encode(header, new byte[most], buffer));
        Assert.True(PictureCodec.TryDecode(buffer.AsSpan(0, PictureCodec.MaxBytes), out _, out _, out _));
        Assert.False(PictureCodec.TryDecode(buffer, out _, out _, out var error));
        Assert.Equal(DecodeError.OutOfRange, error);
        Assert.Throws<ArgumentException>(() => PictureCodec.Encode(header, new byte[most + 1], buffer));
        Assert.Throws<ArgumentException>(() => PictureCodec.Encode(header, [], buffer));
        Assert.Throws<ArgumentException>(() => PictureCodec.Encode(header, new byte[4], new byte[25]));
    }
}
