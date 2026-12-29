using System.Net;

namespace Umbrapen.Session.Sessions;

/// <summary>Where a packet came from, and the way back there. The transport passes it along with each packet.</summary>
internal interface IPeer
{
    /// <summary>Sends without waiting and never throws: a packet that can't be sent counts as lost.</summary>
    void Send(byte[] datagram);

    /// <summary>
    /// The server has accepted a sealed packet from here: the sender holds a key. Called under the server's lock, so
    /// it must not wait, call back or throw.
    /// </summary>
    void Accepted()
    {
    }

    /// <summary>
    /// Whether a session may begin here now: only while the looks that end an access go on (spec-v0 §6). It has no
    /// default, so that no transport forgets it. Called under the server's lock, so it must not wait, call back or throw.
    /// </summary>
    bool MayBeginSession { get; }

    /// <summary>
    /// Ends the connection: what was sent before still goes out, and after a second at the latest it is cut. Called under
    /// the server's lock, so it must not wait, call back or throw, also when the connection is already over.
    /// </summary>
    void Close()
    {
    }

    /// <summary>
    /// Whether the connection is over or was told to close. It never becomes false again, and asking never waits.
    /// </summary>
    bool IsClosed => false;

    /// <summary>
    /// The IPv4 address of this PC that the transport listens on, never one that the other side named. Null when it isn't
    /// known or isn't IPv4. Asking never waits.
    /// </summary>
    IPAddress? OwnAddress => null;

    /// <summary>
    /// The address that the other side sends from, as the network shows it, never as a packet says. Only a connection from
    /// there may ask for pictures. Null when it isn't known: then none may. Asking never waits, from any thread.
    /// </summary>
    IPAddress? RemoteAddress => null;
}
