using System.Text.Json.Nodes;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Fuzz;

/// <summary>The starting inputs, made from the shared vectors (docs/protocol/vectors) in each target's layout.</summary>
internal static class Seeds
{
    public static void Write(string folder)
    {
        var messages = Hex("valid.json").Concat(Hex("invalid.json")).ToArray();
        var noise = JsonNode.Parse(Read("session.json"))!;
        var packets = noise["sealed"]!.AsArray().Concat(noise["rejected_by_agent"]!.AsArray())
            .Select(packet => Convert.FromHexString((string)packet!["datagram"]!))
            .Append(Convert.FromHexString((string)noise["handshake_init"]!))
            .ToArray();

        Save(folder, "message", messages);
        Save(folder, "envelope", [.. packets.Select(OneStranger), .. messages.Select(OneSealed), ManySealed()]);
        Save(folder, "picture", [.. messages.Select(message => Pictures(message))]);
#if DEBUG
        Save(folder, "tiles", Tiles());
#endif
        Save(folder, "handshake", [.. packets.Select(OneStranger), .. Handshakes(noise)]);
        Save(folder, "pairing", [.. messages.Select(Paired), WholePairing()]);
        Save(folder, "session", [.. messages.Select(InSession), .. packets.Select(StrangerInSession), OrdinaryUse()]);
    }

    private static byte[] OneStranger(byte[] packet) =>
        new ScriptWriter().Raw(EnvelopeTarget.Stranger).Bytes(packet).ToArray();

    // The next counter, and the right session.
    private static byte[] OneSealed(byte[] message) =>
        new ScriptWriter().Raw(EnvelopeTarget.Sealed, 129, 0).Bytes(message)
            .Raw(EnvelopeTarget.FromAgent).Bytes(message).ToArray();

    private static byte[] ManySealed()
    {
        var ping = Wire.Encoded(new Message.Ping(1, 1));
        var script = new ScriptWriter();
        // Forward, back to the edge of the window, past it, and far ahead.
        foreach (var way in (ReadOnlySpan<byte>)[129, 200, 65, 64, 127, 255])
            script.Raw(EnvelopeTarget.Sealed, way, 0).Bytes(ping);
        script.Raw(EnvelopeTarget.Changed, 129, 0).Bytes(ping).Raw(20, 0, 0, 0, 0, 0, 0, 0, 1);
        return script.Raw(EnvelopeTarget.Reflected, 129, 0).Bytes(ping).ToArray();
    }

    private static byte[] Pictures(byte[] message) =>
        new ScriptWriter().Raw(0, 0, 0).Bytes(message).Raw(0).Raw(0, 0, 0).Bytes(message).Raw(0).ToArray();

#if DEBUG
    /// <summary>Each packet alone, and the sequences whose tiles lie on a canvas.</summary>
    private static byte[][] Tiles()
    {
        var vectors = JsonNode.Parse(Read("tiles.json"))!;
        return
        [
            .. vectors["packets"]!.AsArray().Select(packet => InOrder([packet!])),
            .. vectors["sequences"]!.AsArray().Select(sequence => InOrder(sequence!["packets"]!.AsArray())),
        ];

        static byte[] InOrder(IEnumerable<JsonNode?> packets)
        {
            var script = new ScriptWriter();
            foreach (var packet in packets)
                script.Bytes(Convert.FromHexString((string)packet!["hex"]!));
            return script.ToArray();
        }
    }
#endif

    private static IEnumerable<byte[]> Handshakes(JsonNode noise)
    {
        var keyId = Convert.FromHexString((string)noise["key_id"]!);
        var key = Convert.FromHexString((string)noise["client_ephemeral"]!);
        foreach (var way in (byte[])[HandshakeTarget.Client, HandshakeTarget.ChosenKey, HandshakeTarget.Changed])
        {
            yield return new ScriptWriter().Raw(way, 1).Raw(keyId).Raw(key).Bytes([]).ToArray();
            yield return new ScriptWriter().Raw(way, 1).Raw(keyId).Raw(key).Bytes([1, 2, 3]).ToArray();
        }
    }

    private static byte[] Paired(byte[] message) =>
        new ScriptWriter().Raw(PairingTarget.Any).Bytes(message).Raw(PairingTarget.Wait, 10).ToArray();

    /// <summary>Two devices, a name, input that must not reach the pen, the user's yes and the answer.</summary>
    private static byte[] WholePairing()
    {
        var hello = Wire.Encoded(new Message.Hello(5, 0, 0, ClientKind.Native, 0, 1024, 768));
        var sample = new PenSample(0, 0.5f, 0.5f, 0.5f, 1, 1, float.NaN, PenPhase.Down, default, 0);
        var frame = Wire.Encoded(new Message.PenFrame(6, 1, 0, new[] { sample }, default, 1));
        return new ScriptWriter().Raw(PairingTarget.OtherDevice).Raw(PairingTarget.OtherDevice)
            .Raw(PairingTarget.Name).Bytes("iPad"u8).Raw(PairingTarget.Any).Bytes(hello)
            .Raw(PairingTarget.Any).Bytes(frame).Raw(PairingTarget.Answer, 0).Raw(PairingTarget.Wait, 30)
            .Raw(PairingTarget.Any).Bytes(frame).Raw(PairingTarget.Acknowledge, 0).ToArray();
    }

    private static byte[] InSession(byte[] message) =>
        new ScriptWriter().Raw(SessionTarget.Fresh).Bytes(message).Raw(SessionTarget.AsItIs).Bytes(message).ToArray();

    private static byte[] StrangerInSession(byte[] packet) =>
        new ScriptWriter().Raw(SessionTarget.Stranger).Bytes(packet).ToArray();

    /// <summary>One of everything that happens in ordinary use, for the fuzzer to repeat, leave out and mix.</summary>
    private static byte[] OrdinaryUse()
    {
        var script = new ScriptWriter();
        Stroke(script, 1);
        script.Raw(SessionTarget.Fresh).Bytes(Wire.Encoded(new Message.ToolEvent(20, 0, ToolId.Undo, ButtonPhase.Ended)));
        script.Raw(SessionTarget.Fresh).Bytes(Wire.Encoded(new Message.WantedView(21, 0, 0.2f, 0.2f, 0.5f)));
        Stroke(script, 2);
        // Locked, and open again for more than a second.
        script.Raw(SessionTarget.Desktop, 3).Raw(SessionTarget.Wait, 255).Raw(SessionTarget.Wait, 50);
        Stroke(script, 3);
        script.Raw(SessionTarget.OtherDevice).Raw(SessionTarget.Again, 1);
        // Paused and resumed, which ends the session.
        script.Raw(SessionTarget.Desktop, 1).Raw(SessionTarget.Desktop, 2).Raw(SessionTarget.Reconnect);
        Stroke(script, 4);
        return script.ToArray();
    }

    private static void Stroke(ScriptWriter script, ushort number)
    {
        foreach (var phase in (ReadOnlySpan<PenPhase>)[PenPhase.Down, PenPhase.Move, PenPhase.Up])
        {
            var sample = new PenSample(0, 0.5f, 0.5f, 0.5f, 1, 1, float.NaN, phase, default, 0);
            var seq = (number * 10u) + (uint)phase;
            script.Raw(SessionTarget.Fresh)
                .Bytes(Wire.Encoded(new Message.PenFrame(seq, number, 0, new[] { sample }, default, 1)))
                .Raw(SessionTarget.Wait, 2);
        }
    }

    private static IEnumerable<byte[]> Hex(string file) =>
        JsonNode.Parse(Read(file))!.AsArray().Select(vector => Convert.FromHexString((string)vector!["hex"]!));

    private static string Read(string file) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "vectors", file));

    private static void Save(string folder, string target, byte[][] inputs)
    {
        var own = Directory.CreateDirectory(Path.Combine(folder, target)).FullName;
        for (var i = 0; i < inputs.Length; i++)
            File.WriteAllBytes(Path.Combine(own, $"vector-{i:D3}"), inputs[i]);
        Console.WriteLine($"{target}: {inputs.Length} starting inputs");
    }
}
