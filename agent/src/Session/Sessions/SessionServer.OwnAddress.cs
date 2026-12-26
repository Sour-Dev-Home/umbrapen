using System.Net.Sockets;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Session.Sessions;

/// <summary>The PC says which address it listens on (spec-v0 §5, "The PC's address").</summary>
internal sealed partial class SessionServer
{
    /// <summary>
    /// For the app alone, which compares it with the address that it is using: a device in between, which passes
    /// everything on, can't change it. Without a known address nothing is said.
    /// </summary>
    private static void TellOwnAddress(Active active, Message.Hello hello)
    {
        if (hello.ClientKind != ClientKind.Native
            || active.Peer.OwnAddress is not { AddressFamily: AddressFamily.InterNetwork } address)
        {
            return;
        }

        if (active.Link.Send(seq => new Message.OwnAddress(seq, address.GetAddressBytes())) is { } told)
            active.Peer.Send(told);
    }
}
