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
}
