using Umbrapen.Session.Sessions;

namespace Umbrapen.Fuzz;

/// <summary>Someone on the network without a key, and what the agent sent to them.</summary>
internal sealed class Mailbox : IPeer
{
    public List<byte[]> Packets { get; } = [];

    public bool MayBeginSession => true;

    public void Send(byte[] datagram) => Packets.Add(datagram);
}
