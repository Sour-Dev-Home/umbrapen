using System.Net;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Noise;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>A client in memory: it does the handshake, seals messages, and reads what the server sent to it.</summary>
internal sealed class TestClient : IPeer, IDisposable
{
    private readonly NoiseInitiator _noise;
    private readonly byte[] _init;
    private SecureChannel? _channel;
    private uint _seq;

    public TestClient(byte[] keyId, byte[] key, byte suite = Datagram.Suite1)
    {
        _noise = new NoiseInitiator(Datagram.Prologue(suite, keyId), key);
        _init = [(byte)PacketKind.HandshakeInit, suite, .. keyId, .. _noise.Init([])];
    }

    /// <summary>Every packet the server sent here, oldest first.</summary>
    public List<byte[]> Received { get; } = [];

    /// <summary>The first handshake packet; a resend is the same bytes.</summary>
    public byte[] Init => _init;

    /// <summary>Where the listener would be. Null by default, as on a transport that doesn't know.</summary>
    public IPAddress? OwnAddress { get; set; }

    /// <summary>Where it sends from. Null by default, as on a transport that doesn't know.</summary>
    public IPAddress? RemoteAddress { get; set; }

    /// <summary>Whether somebody still looks after the port. Yes by default.</summary>
    public Func<bool> IsWatched { get; set; } = () => true;

    public bool MayBeginSession => IsWatched();

    /// <summary>Runs when the server hands over a packet.</summary>
    public Action? OnSend { get; set; }

    public void Send(byte[] datagram)
    {
        OnSend?.Invoke();
        Received.Add(datagram);
    }

    /// <summary>Does the handshake. The session isn't active until the first message.</summary>
    public void Shake(SessionServer server)
    {
        server.Receive(_init, this);
        Finish(Received[^1]);
        Received.Clear();
    }

    /// <summary>Finishes the handshake with a reply that arrived some other way.</summary>
    public void Finish(byte[] reply)
    {
        Assert.Equal((byte)PacketKind.HandshakeReply, reply[0]);
        Assert.True(_noise.TryFinish(reply.AsSpan(1 + Datagram.KeyIdBytes), out var payload, out var keys));
        _channel = SecureChannel.ForClient(BitConverter.ToUInt32(payload), keys);
    }

    public byte[] Seal(Func<uint, Message> create)
    {
        var bytes = new byte[Codec.MaxMessageBytes];
        Assert.True(_channel!.TrySeal(bytes.AsSpan(0, Codec.Encode(create(_seq++), bytes)), out var datagram));
        return datagram;
    }

    /// <summary>Seals bytes that need not be a message: what a client with a valid key and bad intentions can send.</summary>
    public byte[] SealBytes(ReadOnlySpan<byte> bytes)
    {
        Assert.True(_channel!.TrySeal(bytes, out var datagram));
        return datagram;
    }

    public void Send(SessionServer server, Func<uint, Message> create) => server.Receive(Seal(create), this);

    /// <summary>Takes the messages the server sent since the last call.</summary>
    public List<Message> Messages()
    {
        var messages = new List<Message>();
        foreach (var datagram in Received)
        {
            Assert.True(_channel!.TryOpen(datagram, out var bytes), "A packet for another session");
            Assert.True(Codec.TryDecode(bytes, out var message, out _));
            messages.Add(message);
        }

        Received.Clear();
        return messages;
    }

    /// <summary>Reads one packet, or gives null when it came twice or belongs to another session.</summary>
    public Message? Open(byte[] datagram)
    {
        if (_channel is null || !_channel.TryOpen(datagram, out var bytes))
            return null;
        Assert.True(Codec.TryDecode(bytes, out var message, out _));
        return message;
    }

    public void Dispose()
    {
        _noise.Dispose();
        _channel?.Dispose();
    }
}
