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
        var headers = new HashSet<int>();
        for (var i = 0; i < 300; i++)
        {
            var bytes = new byte[2_000];
            random.NextBytes(bytes);
            // Short frames mostly: a random length of 64 bits swallows all that follows.
            for (var at = 1; at < bytes.Length; at += random.Next(1, 8))
                bytes[at] = (byte)random.Next(6);

            var frames = Frames(bytes, headers);
            var whole = EndsAt([bytes]);
            var pieces = EndsAt(Pieces(bytes, random));

            Assert.True(frames > 0);
            Assert.True(
                frames == whole && frames == pieces,
                $"Round {i}: {frames} frames, but {whole} counted in one piece and {pieces} in many");
        }

        // With and without a mask, and the three ways to write a length.
        Assert.Equal([2, 4, 6, 8, 10, 14], headers.Order());
    }

    /// <summary>Another reader of the same rules (RFC 6455 §5.2), which has all bytes at once.</summary>
    private static int Frames(byte[] bytes, HashSet<int> headers)
    {
        var frames = 0;
        for (var at = 0L; at + 2 <= bytes.Length;)
        {
            var (isMasked, length) = (bytes[at + 1] >= 0x80, (ulong)(bytes[at + 1] % 0x80));
            var more = length switch { 126 => 2, 127 => 8, _ => 0 };
            var header = 2 + more + (isMasked ? 4 : 0);
            if (at + header > bytes.Length)
                break;
            if (more > 0)
            {
                length = 0;
                for (var i = 0; i < more; i++)
                    length = (length << 8) | bytes[at + 2 + i];
            }

            headers.Add(header);
            frames++;
            if (length > (ulong)bytes.Length)
                break;
            at += header + (long)length;
        }

        return frames;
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
