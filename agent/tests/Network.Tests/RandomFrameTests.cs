using Umbrapen.Session.Tests.Sessions;
using Umbrapen.Tests.Shared;

namespace Umbrapen.Network.Tests;

/// <summary>Random bytes in the place of WebSocket frames, without a connection.</summary>
public sealed class RandomFrameTests
{
    public static TheoryData<int> Seeds => LongRun.Seeds(3);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Any_bytes_end_at_the_same_frame_however_they_are_cut(int seed)
    {
        var random = new Random(seed);
        for (var i = 0; i < 300; i++)
        {
            var bytes = new byte[2_000];
            random.NextBytes(bytes);
            // Short frames mostly: a random length of 64 bits swallows all that follows.
            for (var at = 1; at < bytes.Length; at += random.Next(1, 8))
                bytes[at] = (byte)random.Next(6);

            var whole = EndsAt([bytes]);
            var pieces = EndsAt(Pieces(bytes, random));

            Assert.True(whole == pieces, $"Round {i}: {whole} frames in one piece, {pieces} in many");
        }
    }

    /// <summary>How many frames were allowed in the smallest budget that takes all of these bytes.</summary>
    private static int EndsAt(IReadOnlyList<byte[]> pieces)
    {
        var (low, high) = (0, 2_000);
        while (low < high)
        {
            var burst = (low + high) / 2;
            if (Takes(pieces, burst))
                high = burst;
            else
                low = burst + 1;
        }

        return low;
    }

    private static bool Takes(IReadOnlyList<byte[]> pieces, int burst)
    {
        using var meter = new FrameMeter(Stream.Null, new World(), new ListenerLimits { FrameBurst = burst });
        try
        {
            foreach (var piece in pieces)
                meter.Count(piece);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static List<byte[]> Pieces(byte[] bytes, Random random)
    {
        var pieces = new List<byte[]>();
        for (var at = 0; at < bytes.Length;)
        {
            var length = Math.Min(random.Next(1, 30), bytes.Length - at);
            pieces.Add(bytes[at..(at + length)]);
            at += length;
        }

        return pieces;
    }
}
