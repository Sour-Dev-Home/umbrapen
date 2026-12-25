using System.Buffers.Binary;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Noise;

namespace Umbrapen.Fuzz;

/// <summary>
/// The packets of the picture connection (spec-v0 §5, "Mirroring") against a simple model: each counter must be the next
/// one, and after the first packet that counted, one that doesn't ends the channel.
/// </summary>
internal static class PictureTarget
{
    private const uint Mirroring = 7;
    private const int OverheadBytes = 13 + 16;

    public static void Run(ReadOnlySpan<byte> input)
    {
        var script = new Script(input);
        using var agent = PictureChannel.ForAgent(Mirroring, EnvelopeTarget.AgentKey, EnvelopeTarget.ClientKey);
        using var clientKey = new SealingKey(EnvelopeTarget.ClientKey);
        var opened = new byte[1200 - OverheadBytes];
        var (next, hasOpened, isBroken) = (0ul, false, false);
        while (!script.IsOver)
        {
            var counter = next + (ulong)(script.U8() / 128);
            var mirroring = Mirroring + (uint)(script.U8() / 128);
            var flip = script.U8();
            var message = script.Bytes();
            var packet = Seal(clientKey, mirroring, counter, message);
            var at = script.U8() % packet.Length;
            // Half of the packets stay as they are.
            packet[at] ^= (byte)(flip / 128 * flip);

            var counts = !isBroken && flip < 128 && counter == next && mirroring == Mirroring && message.Length > 0
                && packet.Length <= 1200;
            Assert.Equal(counts, agent.TryOpen(packet, opened, out var length), $"Packet {counter} after {next}");
            Assert.Equal(counts ? message.Length : 0, length, "Length");
            if (counts)
            {
                Assert.Bytes(message, opened.AsSpan(0, length), "Opened as something else");
                hasOpened = true;
                next++;
            }
            else
            {
                isBroken = hasOpened;
            }
        }
    }

    private static byte[] Seal(SealingKey key, uint mirroring, ulong counter, byte[] message)
    {
        var packet = new byte[message.Length + OverheadBytes];
        packet[0] = 5;
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(1), mirroring);
        BinaryPrimitives.WriteUInt64LittleEndian(packet.AsSpan(5), counter);
        key.Seal(counter, packet.AsSpan(0, 13), message, packet.AsSpan(13));
        return packet;
    }
}
