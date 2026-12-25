#if DEBUG
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;
using Umbrapen.Tests.Shared;

namespace Umbrapen.Session.Tests.Rough;

/// <summary>
/// Random and damaged packets on the picture connection (spec-v0 §5, "Mirroring"): a stranger changes nothing, and the
/// first wrong packet of the iPad's own connection ends it for good.
/// </summary>
public sealed class RandomMirrorPacketTests
{
    private readonly World _world = new();

    public static TheoryData<int> Seeds => LongRun.Seeds(5);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Strangers_change_nothing_and_the_first_wrong_answer_ends_it(int seed)
    {
        var random = new Random(seed);
        for (var round = 0; round < 300; round++)
        {
            var agreement = new MirrorAgreement(new byte[16], _world.Reach!.Value, stops: 0, _world.NowMicros);
            var mirroring = Mirroring.Create(_world, null, agreement, out var agentKey, out var clientKey);
            using var iPad = PictureChannel.ForClient(mirroring.Number, agentKey, clientKey);
            object connection = new();
            var first = Answer(iPad, 0);

            for (var i = 0; i < 20; i++)
                Assert.False(mirroring.TryReceive(Damage(first, random), new object()));
            Assert.True(mirroring.CanBind);
            Assert.True(mirroring.TryReceive(first, connection));

            var answered = 0ul;
            for (var i = random.Next(4); i > 0; i--)
            {
                Assert.True(mirroring.TrySeal([2], new byte[64], null, out _));
                var answer = Answer(iPad, ++answered);
                // Another connection can't answer for the iPad's, not even with its own packet.
                Assert.False(mirroring.TryReceive(random.Next(2) == 0 ? answer : Damage(answer, random), new object()));
                Assert.True(mirroring.TryReceive(answer, connection));
            }

            Assert.True(mirroring.TrySeal([2], new byte[64], null, out _));
            var wrong = random.Next(3) switch
            {
                0 => first, // Once more.
                1 => Damage(Answer(iPad, answered + 1), random),
                _ => Seal(iPad, WrongMessage(random, answered)),
            };
            Assert.False(mirroring.TryReceive(wrong, connection));
            Assert.True(mirroring.IsEnded);
            Assert.True(agreement.IsEnded);
            Assert.False(mirroring.TryReceive(Answer(iPad, answered + 1), connection));
            Assert.False(mirroring.TrySeal([2], new byte[64], null, out _));
        }
    }

    // Anything but the one answer that is right now.
    private static byte[] WrongMessage(Random random, ulong answered)
    {
        while (true)
        {
            var bytes = AnyMessage.Bytes(random, 1, 1_000_000_000, 1);
            if (!Codec.TryDecode(bytes, out var message, out _)
                || message is not Message.PictureShown shown || shown.Shown != answered + 1)
            {
                return bytes;
            }
        }
    }

    private static byte[] Damage(byte[] packet, Random random)
    {
        var bad = packet.ToArray();
        if (random.Next(3) == 0)
            Array.Resize(ref bad, random.Next(2) == 0 ? random.Next(bad.Length) : bad.Length + random.Next(1, 2_000));
        else
            bad[random.Next(bad.Length)] ^= (byte)(1 << random.Next(8));
        return bad;
    }

    private static byte[] Answer(PictureChannel iPad, ulong shown)
    {
        var bytes = new byte[Codec.MaxMessageBytes];
        return Seal(iPad, bytes.AsSpan(0, Codec.Encode(new Message.PictureShown((uint)shown, shown), bytes)));
    }

    private static byte[] Seal(PictureChannel iPad, ReadOnlySpan<byte> message)
    {
        var packet = new byte[message.Length + PictureChannel.OverheadBytes];
        Assert.True(iPad.TrySeal(message, packet, out var length));
        return packet[..length];
    }
}
#endif
