#if DEBUG
using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Leak.Tests;

/// <summary>The real port on the loopback address: what each connection opens must be closed again.</summary>
public sealed class PortLeakTests
{
    private static readonly PenRegion Monitor = new(0, 0, 1920, 1080);

    [Fact]
    public void Sockets_that_come_and_go_leave_nothing_behind()
    {
        // Five connections each time. A connection of Kestrel takes far more than this.
        using var growth = new Growth(bytesEach: 1_000, nativeBytesEach: 40_000);
        using var port = new LoopbackPort(Monitor, growth.Deadline);

        // Windows keeps the port of a closed connection for minutes and has 16,384: never use most of them.
        growth.AssertNone(few: 20, _ =>
        {
            Assert.Contains("the page", port.Page(), StringComparison.Ordinal);
            Assert.Null(port.Upgrade("/pen", origin: "http://other.example"));
            Draw(port, growth);
            using (var noise = port.Socket("/pen"))
                port.Send(noise, RandomNumberGenerator.GetBytes(100));
            using (var stranger = growth.Watch(new TestClient(LoopbackPort.Id, new byte[32])))
            using (var socket = port.Socket("/pen"))
                port.Send(socket, stranger.Init);
            // The lost session ends.
            port.Later(4_000);
            Assert.Null(port.Server.Status.ConnectedKeyId);
        }, mostTimes: 4);
    }

    [Fact]
    public void Senders_that_are_refused_leave_nothing_behind()
    {
        // A refused socket is a handle, and an object of some hundred bytes.
        using var growth = new Growth(bytesEach: 100, nativeBytesEach: 4_000);
        using var port = new LoopbackPort(Monitor, growth.Deadline);

        growth.AssertNone(few: 200, _ =>
        {
            port.Refused(LoopbackPort.Outsider);
            port.Refused(IPAddress.Loopback);
        }, mostTimes: 4);

        Assert.Equal(0, port.Listener.Remotes.Remotes);
        Assert.Contains("the page", port.Page(), StringComparison.Ordinal);
        // A reset leaves no closed connection behind that Windows keeps for minutes, on neither side. Of this port alone: the
        // list is the whole PC's, and other tests run at the same time.
        var here = new IPEndPoint(IPAddress.Loopback, port.Listener.Port);
        Assert.DoesNotContain(
            IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections(),
            one => (one.RemoteEndPoint.Equals(here) && one.LocalEndPoint.Address.Equals(LoopbackPort.Outsider))
                || (one.LocalEndPoint.Equals(here) && one.RemoteEndPoint.Address.Equals(LoopbackPort.Outsider)));
    }

    [Fact]
    public void A_port_that_opens_and_closes_leaves_nothing_behind()
    {
        // A listener with its server, sockets and files is many times this.
        using var growth = new Growth(bytesEach: 4_000, nativeBytesEach: 200_000);
        using var port = new LoopbackPort(Monitor, growth.Deadline);

        growth.AssertNone(few: 5, _ =>
        {
            growth.Watch(port.Listener);
            Draw(port, growth);
            port.OpenAgain();
            port.Later(4_000);
        });
    }

    /// <summary>A whole session: the handshake, one frame, and then the Wi-Fi is gone.</summary>
    private static void Draw(LoopbackPort port, Growth growth)
    {
        using var client = growth.Watch(new TestClient(LoopbackPort.Id, LoopbackPort.Key));
        using var socket = port.Socket("/pen");
        port.Send(socket, client.Init);
        client.Finish(port.Receive(socket)!);
        port.Send(socket, client.Seal(seq => new Message.Ping(seq, 1)));
        // The answer to that, and the PC's own ping.
        client.Send(port.Receive(socket)!);
        client.Send(port.Receive(socket)!);
        Assert.Contains(client.Messages(), message => message is Message.Pong);
        Assert.NotNull(port.Server.Status.ConnectedKeyId);
        port.Send(socket, client.Seal(seq => port.World.PenFrame(seq)));
    }
}
#endif
