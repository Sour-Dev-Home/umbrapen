#if DEBUG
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
