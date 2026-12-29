using System.Collections.Concurrent;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Session.Tests.Rough;

/// <summary>What the server sent to one connection, from any of its threads.</summary>
internal sealed class Mailbox : IPeer
{
    private readonly ConcurrentQueue<byte[]> _packets = new();

    /// <summary>Why the server ended the session, once that was read.</summary>
    public ByeReason? Ended { get; private set; }

    public bool MayBeginSession => true;

    public void Send(byte[] datagram) => _packets.Enqueue(datagram);

    public byte[]? TakeReply() =>
        _packets.TryDequeue(out var packet) && packet[0] == (byte)PacketKind.HandshakeReply ? packet : null;

    public IEnumerable<Message> Take(TestClient client)
    {
        while (_packets.TryDequeue(out var packet))
        {
            var message = client.Open(packet);
            Assert.NotNull(message);
            if (message is Message.Bye bye)
                Ended = (ByeReason)bye.Reason;
            yield return message;
        }
    }
}
