using System.Buffers.Binary;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Noise;

namespace Umbrapen.Fuzz;

/// <summary>
/// Sealed packets (spec-v0 §5) against a second, simple model of which ones count. The target seals them with the
/// client's made-up key, because no fuzzer guesses a tag.
/// </summary>
internal static class EnvelopeTarget
{
    public const byte Stranger = 0;
    public const byte Sealed = 1;
    public const byte Changed = 2;
    public const byte Reflected = 3;
    public const byte FromAgent = 4;
    private const int Steps = 5;

    private const uint SessionId = 0x0A0B_0C0D;
    private const int OverheadBytes = 13 + 16;
    private const ulong Reserved = ulong.MaxValue;

    public static byte[] ClientKey { get; } = [.. Enumerable.Repeat((byte)0x11, 32)];

    public static byte[] AgentKey { get; } = [.. Enumerable.Repeat((byte)0x22, 32)];

    public static void Run(ReadOnlySpan<byte> input)
    {
        var script = new Script(input);
        using var agent = SecureChannel.ForAgent(SessionId, Keys());
        using var client = SecureChannel.ForClient(SessionId, Keys());
        using var clientKey = new SealingKey(ClientKey);
        using var agentKey = new SealingKey(AgentKey);
        var window = new Window();
        while (!script.IsOver)
        {
            var step = script.U8() % Steps;
            if (step == Stranger)
            {
                var packet = script.Bytes();
                CheckReader(packet);
                Assert.False(agent.TryOpen(packet, out var nothing), "Opened a packet that nobody sealed");
                Assert.Null(nothing);
            }
            else if (step == FromAgent)
            {
                SendFromAgent(agent, client, script.Bytes());
            }
            else
            {
                ReceiveSealed(agent, window, step, step == Reflected ? agentKey : clientKey, ref script);
            }
        }
    }

    private static NoiseKeys Keys() => new(new SealingKey(ClientKey), new SealingKey(AgentKey), []);

    private static void ReceiveSealed(
        SecureChannel agent, Window window, int step, SealingKey key, ref Script script)
    {
        var counter = Counter(window, ref script);
        var sessionId = script.U8() == 0 ? SessionId : SessionId + 1;
        var message = script.Bytes();
        var packet = Seal(key, sessionId, counter, message);
        if (step == Changed)
        {
            // Never 0, which would change nothing.
            packet[(int)(script.U64() % (ulong)packet.Length)] ^= (byte)Math.Max(script.U8(), (byte)1);
        }

        CheckReader(packet);
        var counts = step == Sealed && sessionId == SessionId && message.Length >= Wire.HeaderBytes
            && packet.Length <= 1200 && window.IsNew(counter);
        Assert.Equal(counts, agent.TryOpen(packet, out var opened), $"Counter {counter}, {packet.Length} bytes");
        if (!counts)
        {
            Assert.Null(opened);
            return;
        }

        window.Accept(counter);
        Assert.Bytes(message, opened, "Opened as something else");
        Assert.False(agent.TryOpen(packet, out _), "Opened twice");
    }

    /// <summary>Mostly near the newest one, where the window's edges are.</summary>
    private static ulong Counter(Window window, ref Script script)
    {
        var way = script.U8();
        return way == 0 ? script.U64() : unchecked((window.Highest ?? 0) + (ulong)(way - 128));
    }

    private static byte[] Seal(SealingKey key, uint sessionId, ulong counter, byte[] message)
    {
        var packet = new byte[message.Length + OverheadBytes];
        packet[0] = 3;
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(1), sessionId);
        BinaryPrimitives.WriteUInt64LittleEndian(packet.AsSpan(5), counter);
        // Noise reserves the last counter, so nothing can be sealed with it.
        if (counter != Reserved)
            key.Seal(counter, packet.AsSpan(0, 13), message, packet.AsSpan(13));
        return packet;
    }

    private static void SendFromAgent(SecureChannel agent, SecureChannel client, byte[] content)
    {
        var message = Wire.Mended(content);
        Assert.True(agent.TrySeal(message, out var packet), "Can't seal");
        Assert.True(packet.Length == message.Length + OverheadBytes && packet.Length <= 1200, "Packet size");
        Assert.False(agent.TryOpen(packet, out _), "The agent opened its own packet");
        Assert.True(client.TryOpen(packet, out var opened), "The client can't open it");
        Assert.Bytes(message, opened, "The client reads something else");
    }

    /// <summary>What is read before anything is proven: spec-v0 §5, "Sizes".</summary>
    private static void CheckReader(ReadOnlySpan<byte> packet)
    {
        var isInit = Datagram.TryReadInit(packet, out var init);
        Assert.Equal(packet.Length == 66 && packet[0] == 1, isInit, "HandshakeInit");
        if (isInit)
        {
            Assert.Equal(packet[1], init.Suite);
            Assert.Bytes(packet[2..18], init.KeyId, "Key id");
            Assert.Bytes(packet[18..], init.NoiseMessage, "Noise message");
        }

        var isSealed = Datagram.TryReadSealed(packet, out var read);
        Assert.Equal(packet.Length is >= 37 and <= 1200 && packet[0] == 3, isSealed, "Sealed");
        if (isSealed)
        {
            Assert.Equal(BinaryPrimitives.ReadUInt32LittleEndian(packet[1..]), read.SessionId);
            Assert.Equal(BinaryPrimitives.ReadUInt64LittleEndian(packet[5..]), read.Counter);
        }
    }

    /// <summary>The replay window as the spec says it, without the bits.</summary>
    private sealed class Window
    {
        private readonly HashSet<ulong> _accepted = [];

        public ulong? Highest { get; private set; }

        public bool IsNew(ulong counter) =>
            counter != Reserved && !_accepted.Contains(counter)
            && (Highest is not { } highest || counter > highest || highest - counter <= 63);

        public void Accept(ulong counter)
        {
            _accepted.Add(counter);
            Highest = Math.Max(Highest ?? 0, counter);
        }
    }
}
