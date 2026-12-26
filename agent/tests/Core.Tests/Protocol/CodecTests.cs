using System.Buffers.Binary;
using System.Text.Json.Nodes;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Tests.Protocol;

public class CodecTests
{
    private const int LengthOffset = 2;
    private const int HeaderBytes = 8;

    private static readonly PenSample Sample =
        new(1_000, 0.5f, 0.5f, 0.5f, float.NaN, float.NaN, float.NaN, PenPhase.Move, SampleTraits.None, 0);

    public static TheoryData<string> ValidNames => [.. Vectors.Valid.Keys];

    public static TheoryData<string> InvalidNames => [.. Vectors.Invalid.Keys];

    [Theory]
    [MemberData(nameof(ValidNames))]
    public void Valid_bytes_decode_to_the_documented_fields(string name)
    {
        var vector = Vectors.Valid[name];

        Assert.True(Codec.TryDecode(Vectors.Bytes(vector), out var message, out var error), $"{error}");

        Assert.Equal(DecodeError.None, error);
        var actual = Vectors.ToJson(message);
        Assert.True(JsonNode.DeepEquals(vector["message"], actual), $"Decoded {actual.ToJsonString()}");
    }

    [Theory]
    [MemberData(nameof(ValidNames))]
    public void A_message_encodes_to_the_documented_bytes(string name)
    {
        var vector = Vectors.Valid[name];
        Assert.True(Codec.TryDecode(Vectors.Bytes(vector), out var message, out _));

        var encoded = Encode(message);

        if (vector["reencodes"] is null)
        {
            Assert.Equal((string)vector["hex"]!, Convert.ToHexStringLower(encoded));
            return;
        }

        // Written differently, but it must still mean the same.
        Assert.True(Codec.TryDecode(encoded, out var again, out _));
        Assert.True(JsonNode.DeepEquals(vector["message"], Vectors.ToJson(again)));
    }

    [Theory]
    [MemberData(nameof(InvalidNames))]
    public void Invalid_bytes_are_rejected_with_the_documented_error(string name)
    {
        var vector = Vectors.Invalid[name];

        Assert.False(Codec.TryDecode(Vectors.Bytes(vector), out var message, out var error));

        Assert.Null(message);
        Assert.Equal((string)vector["error"]!, error.ToString());
    }

    [Theory]
    [MemberData(nameof(ValidNames))]
    public void A_body_cut_anywhere_is_never_accepted(string name)
    {
        var vector = Vectors.Valid[name];
        if (vector["reencodes"] is not null)
            return; // May have extra bytes, which can be cut.
        var whole = Vectors.Bytes(vector);

        // A frame's view number is its last byte and may be left out, so without it the frame is still whole.
        var needed = whole.Length - (vector["message"]!["view"] is null ? 0 : 1);
        // A HelloAck may end before its curve, and with a part of one it has none.
        if (vector["message"]!["curve"] is not null)
        {
            needed = HeaderBytes + 7;
            for (var length = needed; length < whole.Length; length++)
            {
                var cut = whole[..length];
                BinaryPrimitives.WriteUInt16LittleEndian(cut.AsSpan(LengthOffset), (ushort)length);
                Assert.True(Codec.TryDecode(cut, out var message, out _));
                Assert.Null(Assert.IsType<Message.HelloAck>(message).Curve);
            }
        }

        for (var length = HeaderBytes; length < needed; length++)
        {
            var cut = whole[..length];
            BinaryPrimitives.WriteUInt16LittleEndian(cut.AsSpan(LengthOffset), (ushort)length);
            Assert.False(Codec.TryDecode(cut, out _, out var error), $"Accepted {length} of {whole.Length} bytes");
            Assert.Equal(DecodeError.Truncated, error);
        }
    }

    [Fact]
    public void Damaged_bytes_never_throw_and_what_is_accepted_survives_a_round_trip()
    {
        var random = new Random(20261221);
        var sources = Vectors.Valid.Values.Concat(Vectors.Invalid.Values).Select(Vectors.Bytes).ToArray();
        var accepted = 0;

        for (var i = 0; i < 100_000; i++)
        {
            var bytes = Damage(sources[random.Next(sources.Length)], random);
            if (!Codec.TryDecode(bytes, out var message, out var error))
            {
                Assert.NotEqual(DecodeError.None, error);
                continue;
            }

            accepted++;
            AssertInRange(message);
            var encoded = Encode(message);
            Assert.Equal(AsAnEncoderWritesIt(bytes, message, encoded.Length), encoded);
        }

        Assert.True(accepted > 1_000, $"Only {accepted} inputs were accepted, so the round trip was hardly tested");
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 1)]
    [InlineData(32, 1)]
    public void Encoding_a_pen_frame_with_a_forbidden_number_of_samples_throws(int real, int predicted)
    {
        var frame = new Message.PenFrame(
            1, 1, 1_000, Enumerable.Repeat(Sample, real).ToArray(), Enumerable.Repeat(Sample, predicted).ToArray());

        Assert.Throws<ArgumentException>(() => Encode(frame));
    }

    [Theory]
    [InlineData(1ul + int.MaxValue, 0ul)]
    [InlineData(0ul, 2ul + int.MaxValue)]
    [InlineData(ulong.MaxValue, 0ul)]
    public void Encoding_a_sample_too_far_from_its_frame_throws(ulong sampleUs, ulong sentUs)
    {
        var frame = new Message.PenFrame(1, 1, sentUs, new[] { Sample with { TimeUs = sampleUs } }, default);

        Assert.Throws<ArgumentException>(() => Encode(frame));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a name whose UTF-8 form is over the 64 bytes that the format allows")]
    public void Encoding_a_device_name_of_a_forbidden_length_throws(string name) =>
        Assert.Throws<ArgumentException>(() => Encode(new Message.DeviceName(1, name)));

    [Fact]
    public void Encoding_a_curve_with_seven_points_throws()
    {
        var curve = PressureCurve.Normal.WithPoints(
            [.. Enumerable.Range(1, 7).Select(i => new CurvePoint(i / 8f, i / 8f))]);

        Assert.Throws<ArgumentException>(() => Encode(new Message.HelloAck(1, 0, 240, 100, 250, curve)));
    }

    [Fact]
    public void Encoding_a_key_of_the_wrong_size_throws()
    {
        Assert.Throws<ArgumentException>(() => Encode(new Message.PairingKey(1, new byte[16], new byte[31])));
        Assert.Throws<ArgumentException>(() => Encode(new Message.PairingKeyAck(1, new byte[17])));
    }

    [Fact]
    public void Encoding_into_too_small_a_buffer_throws() =>
        Assert.Throws<ArgumentException>(() => Codec.Encode(new Message.Ping(1, 1), new byte[15]));

    [Fact]
    public void A_pairing_key_does_not_show_its_bytes_as_text()
    {
        var text = new Message.PairingKey(1, new byte[16], Enumerable.Repeat((byte)0xAB, 32).ToArray()).ToString();

        Assert.DoesNotContain("AB", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("171", text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_mirror_offer_does_not_show_its_keys_as_text()
    {
        var text = new Message.MirrorOffer(
            1, 7, Enumerable.Repeat((byte)0xAB, 32).ToArray(), Enumerable.Repeat((byte)0xCD, 32).ToArray()).ToString();

        Assert.DoesNotContain("AB", text, StringComparison.Ordinal);
        Assert.DoesNotContain("171", text, StringComparison.Ordinal);
        Assert.DoesNotContain("205", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)] // Refused, with an exception that has a text of its own.
    public void An_own_address_does_not_show_its_bytes_as_text(int bytes)
    {
        var message = new Message.OwnAddress(1, Enumerable.Repeat((byte)0xAB, bytes).ToArray());
        var text = message.ToString() + Record.Exception(() => Encode(message))?.Message;

        Assert.DoesNotContain("AB", text, StringComparison.Ordinal);
        Assert.DoesNotContain("171", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void Encoding_an_own_address_of_the_wrong_size_throws(int bytes) =>
        Assert.Throws<ArgumentException>(() => Encode(new Message.OwnAddress(1, new byte[bytes])));

    [Theory]
    [InlineData(31, 32)]
    [InlineData(32, 33)]
    public void Encoding_a_mirror_offer_with_a_key_of_the_wrong_size_throws(int agent, int client) =>
        Assert.Throws<ArgumentException>(() => Encode(new Message.MirrorOffer(1, 7, new byte[agent], new byte[client])));

    [Fact]
    public void The_largest_pen_frame_with_a_view_fits_in_the_largest_message()
    {
        var frame = new Message.PenFrame(
            1, 1, 1_000, Enumerable.Repeat(Sample, Codec.MaxSamples).ToArray(), default, View: 9);

        Assert.Equal(Codec.MaxMessageBytes, Encode(frame).Length);
    }

    private static byte[] Encode(Message message)
    {
        var buffer = new byte[Codec.MaxMessageBytes];
        return buffer[..Codec.Encode(message, buffer)];
    }

    private static void AssertInRange(Message message)
    {
        if (message is Message.EstimateUpdate update)
        {
            AssertUpTo(1, update.Pressure01, optional: true);
            AssertUpTo(MathF.PI / 2, update.AltitudeRad, optional: true);
            AssertUpTo(MathF.Tau, update.AzimuthRad, optional: true);
        }

        if (message is not Message.PenFrame frame)
            return;
        Assert.InRange(frame.Real.Length, 1, Codec.MaxSamples - frame.Predicted.Length);
        foreach (var sample in frame.Real.ToArray().Concat(frame.Predicted.ToArray()))
        {
            AssertUpTo(1, sample.X);
            AssertUpTo(1, sample.Y);
            AssertUpTo(1, sample.Pressure01);
            AssertUpTo(MathF.PI / 2, sample.AltitudeRad, optional: true);
            AssertUpTo(MathF.Tau, sample.AzimuthRad, optional: true);
            AssertUpTo(1, sample.HoverZ01, optional: true);
            Assert.InRange(sample.Phase, PenPhase.Hover, PenPhase.Leave);
        }
    }

    private static void AssertUpTo(float max, float value, bool optional = false) =>
        Assert.True((optional && float.IsNaN(value)) || (value >= 0 && value <= max), $"{value} is not in 0..{max}");

    /// <summary>The accepted bytes without what an encoder writes differently: appended bytes and other NaNs.</summary>
    private static byte[] AsAnEncoderWritesIt(byte[] accepted, Message message, int length)
    {
        var bytes = accepted[..length];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(LengthOffset), (ushort)length);
        var floats = message switch
        {
            // Offsets from spec-v0 §3: a sample's six floats follow its dt_us.
            Message.PenFrame m => Enumerable.Range(0, m.Real.Length + m.Predicted.Length)
                .SelectMany(sample => Enumerable.Range(0, 6).Select(field => 20 + (sample * 34) + 4 + (field * 4))),
            Message.EstimateUpdate => [12, 16, 20],
            _ => [],
        };
        foreach (var offset in floats)
        {
            var field = bytes.AsSpan(offset, sizeof(float));
            if (float.IsNaN(BinaryPrimitives.ReadSingleLittleEndian(field)))
                BinaryPrimitives.WriteUInt32LittleEndian(field, 0x7FC0_0000);
        }

        return bytes;
    }

    /// <summary>Changes a few bytes, sometimes the size, and usually repairs the length so that the body is read.</summary>
    private static byte[] Damage(byte[] source, Random random)
    {
        var bytes = source.ToArray();
        if (random.Next(4) == 0)
            Array.Resize(ref bytes, random.Next(bytes.Length + 20));
        for (var changes = random.Next(4); changes > 0 && bytes.Length > 0; changes--)
            bytes[random.Next(bytes.Length)] = (byte)random.Next(256);
        if (bytes.Length >= HeaderBytes && random.Next(8) != 0)
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(LengthOffset), (ushort)bytes.Length);
        return bytes;
    }
}
