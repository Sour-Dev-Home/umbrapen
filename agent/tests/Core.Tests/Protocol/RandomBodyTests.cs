using System.Buffers.Binary;
using Umbrapen.Core.Protocol;
using Umbrapen.Tests.Shared;

namespace Umbrapen.Core.Tests.Protocol;

/// <summary>
/// Every type of message with a random body of any length, and pictures with a random header. Damaged copies of right
/// messages are in <see cref="CodecTests"/>.
/// </summary>
public sealed class RandomBodyTests
{
    private const int HeaderBytes = 8;
    private const byte ScreenFrames = 0x43;

    // Those of spec-v0 §3.
    private static readonly byte[] Types =
    [
        0x01, 0x02, 0x03, 0x04, 0x05, 0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x20, 0x21, 0x30, 0x40, 0x41, 0x42,
        ScreenFrames,
    ];

    public static TheoryData<int> Seeds => LongRun.Seeds(3);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Any_body_is_read_or_refused_by_the_first_rule_that_it_breaks(int seed)
    {
        var random = new Random(seed);
        var read = new Dictionary<Type, int>();
        for (var i = 0; i < 60_000; i++)
        {
            var bytes = new byte[random.Next(random.Next(4) == 0 ? 1_300 : 100)];
            random.NextBytes(bytes);
            if (bytes.Length > 1 && random.Next(4) != 0)
                bytes[1] = Types[random.Next(Types.Length)];
            // Mostly a right beginning, so that the body is looked at.
            if (bytes.Length > 0 && random.Next(10) != 0)
                bytes[0] = 0;
            if (bytes.Length >= HeaderBytes && random.Next(10) != 0)
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), (ushort)bytes.Length);
            // Small fields: a random byte is seldom a kind, a count or a length that is allowed.
            if (random.Next(2) == 0)
            {
                for (var at = HeaderBytes; at < bytes.Length; at++)
                    bytes[at] = (byte)(random.Next(3) == 0 ? random.Next(4) : 0);
            }

            // Its range is too narrow for four random bytes.
            if (bytes.Length >= HeaderBytes + 12 && bytes[1] == ScreenFrames)
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(HeaderBytes + 8), random.Next(60_000));

            var before = GC.GetAllocatedBytesForCurrentThread();
            var isRead = Codec.TryDecode(bytes, out var message, out var error);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            // A sample is a little larger in memory than on the wire. Nothing else grows.
            Assert.True(allocated <= 8_192 + (3 * bytes.Length), $"{bytes.Length} bytes reserved {allocated}");
            Assert.Equal(isRead, message is not null);
            Assert.Equal(isRead, error == DecodeError.None);
            if (message is not null)
                read[message.GetType()] = read.GetValueOrDefault(message.GetType()) + 1;
            var expected = bytes.Length < HeaderBytes ? DecodeError.TooShort
                : bytes[0] != 0 ? DecodeError.BadVersion
                : BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2)) != bytes.Length ? DecodeError.LengthMismatch
                : (DecodeError?)null;
            if (expected is not null)
                Assert.Equal(expected, error);
            else
                Assert.False(error is DecodeError.TooShort or DecodeError.BadVersion or DecodeError.LengthMismatch);
        }

        // Every kind of message that there is, so none is always refused. Only the edges of a ShownView, which the agent
        // sends and never gets, are too many to be right by chance: CodecTests has right ones.
        var kinds = typeof(Message).GetNestedTypes()
            .Where(type => type.IsSubclassOf(typeof(Message)) && type != typeof(Message.ShownView));
        Assert.All(kinds, kind => Assert.Contains(kind, read.Keys));
        Assert.True(read.Values.Sum() > 1_000, $"Only {read.Values.Sum()} bodies were read");
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void A_picture_is_only_read_when_it_lies_on_the_monitor(int seed)
    {
        var random = new Random(seed);
        var read = 0;
        for (var i = 0; i < 60_000; i++)
        {
            var bytes = new byte[random.Next(1, 120)];
            random.NextBytes(bytes);
            bytes[0] = (byte)random.Next(5);
            if (bytes.Length >= PictureCodec.HeaderBytes && random.Next(4) != 0)
            {
                bytes[1] = (byte)random.Next(PictureCodec.HeaderBytes - 1, PictureCodec.HeaderBytes + 4);
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(3), (ushort)random.Next(2_000));
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(5), (ushort)random.Next(2_000));
                for (var field = 0; field < 4; field++)
                    BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(7 + (4 * field)), Fraction(random));
            }

            var isRead = PictureCodec.TryDecode(bytes, out var picture, out var jpeg, out var error);

            Assert.Equal(isRead, error == DecodeError.None);
            if (picture is not { } header)
            {
                Assert.True(jpeg.IsEmpty);
                continue;
            }

            read++;
            Assert.True(isRead && !jpeg.IsEmpty && jpeg.Length <= bytes.Length - PictureCodec.HeaderBytes);
            Assert.InRange(header.Width, 1, PictureCodec.MaxSidePixels);
            Assert.InRange(header.Height, 1, PictureCodec.MaxSidePixels);
            Assert.True(header is { Left: >= 0, Top: >= 0, Right: <= 1, Bottom: <= 1 });
            Assert.True(header.Left < header.Right && header.Top < header.Bottom);
        }

        Assert.True(read > 100, $"Only {read} pictures were read, so little was tested");
    }

    private static float Fraction(Random random) => random.Next(12) switch
    {
        0 => float.NaN,
        1 => float.PositiveInfinity,
        2 => -random.NextSingle(),
        3 => 1 + random.NextSingle(),
        _ => random.NextSingle(),
    };
}
