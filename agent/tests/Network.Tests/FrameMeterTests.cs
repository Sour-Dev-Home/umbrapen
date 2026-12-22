using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Network.Tests;

public sealed class FrameMeterTests
{
    private readonly World _world = new();

    private FrameMeter Meter(int burst) => new(Stream.Null, _world, new ListenerLimits { FrameBurst = burst });

    /// <summary>A masked binary frame, as a client sends it (RFC 6455 §5.2).</summary>
    private static byte[] Frame(int length)
    {
        byte[] extended = length < 126 ? [] : length <= ushort.MaxValue
            ? [(byte)(length >> 8), (byte)length]
            : [0, 0, 0, 0, (byte)(length >> 24), (byte)(length >> 16), (byte)(length >> 8), (byte)length];
        var short7 = length < 126 ? length : length <= ushort.MaxValue ? 126 : 127;
        return [0x82, (byte)(0x80 | short7), .. extended, 1, 2, 3, 4, .. new byte[length]];
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(100_000)]
    public void Frames_are_counted_however_the_bytes_are_cut(int piece)
    {
        byte[] bytes = [.. Frame(0), .. Frame(125), .. Frame(126), .. Frame(1200), .. Frame(70_000)];
        using var meter = Meter(burst: 5);

        foreach (var part in bytes.Chunk(piece))
            meter.Count(part);

        Assert.Throws<IOException>(() => meter.Count(Frame(0)));
    }
}
