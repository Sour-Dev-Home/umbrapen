using System.Net;
using Umbrapen.Core;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>The PC says inside the session which address it listens on (spec-v0 §5, "The PC's address").</summary>
public sealed class OwnAddressTests : IDisposable
{
    private static readonly IPAddress Home = IPAddress.Parse("192.168.1.20");
    private static readonly byte[] KeyId = [.. Enumerable.Repeat((byte)1, 16)];

    private readonly World _world = new();
    private readonly Sink _sink = new();
    private readonly List<LogEvent> _told = [];
    private readonly SessionServer _server;
    private readonly TestClient _client = new(KeyId, new byte[32]) { OwnAddress = Home };

    public OwnAddressTests()
    {
        // With a view, because that is told before the acknowledgement too.
        var pen = new PenInput(_sink, new PenRegion(0, 0, 1000, 1000), _world);
        _server = new SessionServer(_world, pen, _world, _world, _world) { Happened = _told.Add };
        Assert.True(_world.TryAdd(KeyId, new byte[32], "iPad"));
    }

    public void Dispose()
    {
        _server.Dispose();
        _client.Dispose();
    }

    [Fact]
    public void The_app_is_told_right_before_every_acknowledgement()
    {
        _world.Activate(_server, _client);
        for (var i = 0; i < 3; i++)
        {
            SayHello(_client, ClientKind.Native);

            var messages = _client.Messages();
            Assert.Equal(["ShownView", "OwnAddress", "HelloAck"], messages.Select(m => m.GetType().Name));
            Assert.Equal([192, 168, 1, 20], ((Message.OwnAddress)messages[1]).Address.ToArray());
            Assert.Equal(messages[1].Seq + 1, messages[2].Seq);
        }

        // No event has a place for it.
        Assert.Equal([LogEvent.Connected], _told);
    }

    [Fact]
    public void The_address_is_that_of_the_connection_in_use()
    {
        _world.Activate(_server, _client);
        SayHello(_client, ClientKind.Native);
        _client.Messages();

        _client.OwnAddress = IPAddress.Parse("10.0.0.5");
        SayHello(_client, ClientKind.Native);

        var told = Assert.Single(_client.Messages().OfType<Message.OwnAddress>());
        Assert.Equal([10, 0, 0, 5], told.Address.ToArray());
    }

    [Fact]
    public void The_Safari_page_is_not_told()
    {
        _world.Activate(_server, _client);

        SayHello(_client, ClientKind.Web);

        Assert.Equal(["ShownView", "HelloAck"], _client.Messages().Select(m => m.GetType().Name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("::1")]
    public void Without_an_IPv4_address_nothing_is_told_and_the_pen_works(string? address)
    {
        _client.OwnAddress = address is null ? null : IPAddress.Parse(address);
        _world.Activate(_server, _client);

        SayHello(_client, ClientKind.Native);

        Assert.Equal(["ShownView", "HelloAck"], _client.Messages().Select(m => m.GetType().Name));
        _client.Send(_server, seq => _world.PenFrame(seq, PenPhase.Down));
        Assert.Equal(1, _sink.Contacts);
    }

    [Fact]
    public void A_pairing_session_is_never_told()
    {
        var code = _server.ShowPairingCode();
        using var device = new TestClient(code.KeyId, code.Secret) { OwnAddress = Home };
        device.Shake(_server);
        SayHello(device, ClientKind.Native);
        device.Send(_server, seq => new Message.DeviceName(seq, "new"));
        SayHello(device, ClientKind.Native);
        _server.AnswerPairing(_world.Question!, allow: true);
        SayHello(device, ClientKind.Native);

        var messages = device.Messages();
        Assert.Contains(messages, m => m is Message.PairingKey);
        Assert.All(messages, m => Assert.True(m is Message.Ping or Message.PairingKey, m.GetType().Name));
    }

    private void SayHello(TestClient client, ClientKind kind) =>
        client.Send(_server, seq => new Message.Hello(seq, 0, 0, kind, 0, 100, 100));

    private sealed class Sink : IPenSink
    {
        public int Contacts { get; private set; }

        public bool Apply(in PenState state)
        {
            Contacts += state.Contact == PenContact.Contact ? 1 : 0;
            return true;
        }

        public bool Lift() => true;

        public void Follow(PenRegion monitor) => throw new NotSupportedException("No monitor changes here.");

        public void Dispose()
        {
        }
    }
}
