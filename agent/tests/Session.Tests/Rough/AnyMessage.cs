using System.Buffers.Binary;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Session.Tests.Rough;

/// <summary>Messages as nobody's iPad sends them: right, damaged, or a right type with a random body.</summary>
internal static class AnyMessage
{
    private const int HeaderBytes = 8;
    private const int MostBytes = 1200 - 13 - 16; // What fits in one sealed packet (spec-v0 §5).

    // Every type of spec-v0 §3, the ones that only the agent sends too, and four that nobody knows.
    private static readonly byte[] Types =
    [
        0x01, 0x02, 0x03, 0x04, 0x05, 0x10, 0x10, 0x10, 0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x20, 0x21, 0x30,
        0x40, 0x41, 0x42, 0x43, 0x00, 0x06, 0x7F, 0xFF,
    ];

    /// <summary>At least a header, and never more than one packet holds.</summary>
    public static byte[] Bytes(Random random, uint seq, long nowUs, byte view)
    {
        switch (random.Next(4))
        {
            case 0:
                return WithRandomBody(random, seq);
            case 1:
                return Damaged(Valid(random, seq, nowUs, view), random);
            default:
                return Valid(random, seq, nowUs, view);
        }
    }

    public static byte[] Valid(Random random, uint seq, long nowUs, byte view)
    {
        var bytes = new byte[Codec.MaxMessageBytes];
        return bytes[..Codec.Encode(Message(random, seq, nowUs, view), bytes)];
    }

    private static byte[] WithRandomBody(Random random, uint seq)
    {
        var bytes = new byte[HeaderBytes + random.Next(random.Next(3) == 0 ? MostBytes - HeaderBytes : 90)];
        random.NextBytes(bytes);
        bytes[0] = 0;
        bytes[1] = Types[random.Next(Types.Length)];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), seq);
        return WithItsLength(bytes);
    }

    private static byte[] Damaged(byte[] bytes, Random random)
    {
        if (random.Next(3) == 0)
            Array.Resize(ref bytes, random.Next(HeaderBytes, Math.Min(bytes.Length + 40, MostBytes)));
        for (var changes = random.Next(1, 5); changes > 0; changes--)
            bytes[random.Next(bytes.Length)] ^= (byte)(1 << random.Next(8));
        return random.Next(8) == 0 ? bytes : WithItsLength(bytes);
    }

    private static byte[] WithItsLength(byte[] bytes)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), (ushort)bytes.Length);
        return bytes;
    }

    private static Message Message(Random random, uint seq, long nowUs, byte view) => random.Next(20) switch
    {
        0 => new Message.Hello(seq, 0, 0, ClientKind.Web, (ushort)random.Next(65_536), Side(random), Side(random)),
        1 => new Message.EstimateUpdate(seq, 1, random.NextSingle(), float.NaN, float.NaN),
        2 or 3 => new Message.ButtonEvent(
            seq, Time(random, nowUs), (ButtonKind)random.Next(1, 5), ButtonPhase.Ended),
        4 => new Message.ToolEvent(seq, Time(random, nowUs), (ToolId)random.Next(1, 3), ButtonPhase.Ended),
        5 or 6 => new Message.WantedView(seq, Time(random, nowUs), Place(random), Place(random), Place(random)),
        7 => new Message.Ping(seq, Time(random, nowUs)),
        8 => new Message.Pong(seq, Time(random, nowUs), Time(random, nowUs), Time(random, nowUs)),
        9 => new Message.MirrorSignal(seq, Time(random, nowUs), (MirrorSignalKind)random.Next(1, 3)),
        10 => new Message.HelloAck(seq, 0, 1, 1, 1),
        11 => new Message.PictureShown(seq, (ulong)random.NextInt64()),
        12 when random.Next(20) == 0 => new Message.Bye(seq, (byte)random.Next(256)),
        13 => new Message.ScreenFrames(seq, Time(random, nowUs), (uint)random.Next(4_000, 50_001)),
        _ => Frame(random, seq, nowUs, view),
    };

    private static Message.PenFrame Frame(Random random, uint seq, long nowUs, byte view)
    {
        var sentUs = Time(random, nowUs);
        var samples = new PenSample[random.Next(8) == 0 ? random.Next(1, Codec.MaxSamples + 1) : random.Next(1, 4)];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = new PenSample(
                sentUs, Unit(random), Unit(random), Unit(random),
                random.Next(2) == 0 ? float.NaN : random.NextSingle() * 1.5f,
                random.Next(2) == 0 ? float.NaN : random.NextSingle() * 6, float.NaN,
                random.Next(3) == 0 ? (PenPhase)random.Next(6) : PenPhase.Move, (SampleTraits)random.Next(256), 0);
        }

        var real = random.Next(1, samples.Length + 1);
        return new Message.PenFrame(
            seq, (ushort)(nowUs / 200_000), sentUs, samples.AsMemory(0, real), samples.AsMemory(real),
            random.Next(20) == 0 ? (byte)random.Next(256) : view);
    }

    private static ulong Time(Random random, long nowUs) => random.Next(20) switch
    {
        0 => (ulong)random.NextInt64() * 2,
        1 => ulong.MaxValue,
        2 => (ulong)(nowUs + random.Next(-600_000, 600_000)),
        _ => (ulong)(nowUs - random.Next(20_000)),
    };

    private static float Unit(Random random) => random.Next(6) switch
    {
        0 => 0,
        1 => 1,
        _ => random.NextSingle(),
    };

    private static float Side(Random random) => random.Next(5) switch
    {
        0 => float.Epsilon,
        1 => float.MaxValue,
        _ => 1 + (random.NextSingle() * 2_000),
    };

    private static float Place(Random random) => random.Next(6) switch
    {
        0 => float.MaxValue,
        1 => float.MinValue,
        _ => (random.NextSingle() * 3) - 1,
    };
}
