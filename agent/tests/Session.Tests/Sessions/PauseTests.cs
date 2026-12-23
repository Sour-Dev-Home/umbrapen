using Umbrapen.Core.Protocol;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>Pausing, and what the server tells the window.</summary>
public sealed class PauseTests : IDisposable
{
    private static readonly byte[] Id = [.. Enumerable.Repeat((byte)0xA, 16)];
    private static readonly byte[] Key = new byte[32];

    private readonly World _world = new();
    private readonly SessionServer _server;
    private readonly TestClient _client = new(Id, Key);
    private readonly List<TestClient> _others = [];

    public PauseTests()
    {
        Assert.True(_world.TryAdd(Id, Key, "iPad"));
        _server = new SessionServer(_world, _world, _world, _world, _world);
    }

    public void Dispose()
    {
        _world.PenFails = false;
        _server.Dispose();
        _client.Dispose();
        _others.ForEach(c => c.Dispose());
    }

    [Fact]
    public void Pause_lifts_the_pen_tells_the_device_and_ignores_it()
    {
        _world.Activate(_server, _client);

        _server.Pause();

        Assert.Equal(1, _world.Ends);
        Assert.Equal((byte)ByeReason.Paused, Assert.IsType<Message.Bye>(Assert.Single(_client.Messages())).Reason);
        _client.Received.Clear();
        _client.Send(_server, _world.PenFrame);
        var again = Client(Id, Key);
        _server.Receive(again.Init, again);
        Assert.Empty(_world.Input);
        Assert.Empty(again.Received);
    }

    [Fact]
    public void A_handshake_that_was_answered_before_the_pause_opens_no_session_during_it()
    {
        _client.Shake(_server);

        _server.Pause();
        _client.Send(_server, seq => new Message.Ping(seq, 1));

        Assert.Null(_server.Status.ConnectedKeyId);
    }

    [Fact]
    public void After_resuming_the_device_can_draw_again()
    {
        _server.Pause();
        Assert.True(_server.Status.IsPaused);

        _server.Resume();
        Assert.False(_server.Status.IsPaused);
        _world.Activate(_server, _client);
        _client.Send(_server, _world.PenFrame);

        Assert.Equal(["PenFrame"], _world.Input);
    }

    [Fact]
    public void Pause_ends_a_pairing_and_its_code()
    {
        var device = AskedClient();

        _server.Pause();

        Assert.Null(_world.Question);
        Assert.Equal(PairingStep.None, _server.Status.Pairing);
        Assert.Equal((byte)ByeReason.PairingDenied, Assert.IsType<Message.Bye>(Assert.Single(device.Messages())).Reason);
        Assert.Throws<InvalidOperationException>(_server.ShowPairingCode);
    }

    [Fact]
    public void A_pen_that_fails_does_not_prevent_the_pause()
    {
        _world.Activate(_server, _client);
        _server.ShowPairingCode();
        _world.PenFails = true;

        Assert.ThrowsAny<Exception>(_server.Pause);

        Assert.Equal(new ServerStatus(true, null, PairingStep.None), _server.Status);
    }

    [Fact]
    public void The_status_names_the_device_that_has_the_pen()
    {
        Assert.Null(_server.Status.ConnectedKeyId);

        _world.Activate(_server, _client);
        Assert.Equal(Id, _server.Status.ConnectedKeyId);

        _server.Disconnect(ByeReason.Finished);
        Assert.Null(_server.Status.ConnectedKeyId);
    }

    [Fact]
    public void The_status_has_the_surface_that_the_device_with_the_pen_said_last()
    {
        _world.Activate(_server, _client);
        Assert.Null(_server.Status.ConnectedSurface);

        _client.Send(_server, _ => Hello(5, 1024, 768));
        Assert.Equal((1024f, 768f), _server.Status.ConnectedSurface);
        _client.Send(_server, _ => Hello(7, 768, 1024));
        Assert.Equal((768f, 1024f), _server.Status.ConnectedSurface);
        // An older one that comes late doesn't count, as for the pen.
        _client.Send(_server, _ => Hello(6, 1024, 768));
        Assert.Equal((768f, 1024f), _server.Status.ConnectedSurface);

        _server.Disconnect(ByeReason.Finished);
        Assert.Null(_server.Status.ConnectedSurface);

        // The next session starts without one, whatever its number was before.
        _world.Activate(_server, Client(Id, Key));
        Assert.Null(_server.Status.ConnectedSurface);
    }

    [Fact]
    public void A_device_that_does_not_have_the_pen_says_no_surface()
    {
        byte[] otherId = [.. Enumerable.Repeat((byte)0xB, 16)];
        Assert.True(_world.TryAdd(otherId, Key, "Other iPad"));
        _world.Activate(_server, _client);
        _client.Send(_server, _ => Hello(1, 1024, 768));
        var other = Client(otherId, Key);
        other.Shake(_server);

        other.Send(_server, _ => Hello(2, 100, 900));

        Assert.Equal((1024f, 768f), _server.Status.ConnectedSurface);
    }

    private static Message.Hello Hello(uint seq, float width, float height) =>
        new(seq, 0, 0, ClientKind.Web, 0, width, height);

    [Fact]
    public void The_status_follows_a_pairing()
    {
        Assert.Equal(PairingStep.None, _server.Status.Pairing);
        _server.ShowPairingCode();
        Assert.Equal(PairingStep.Code, _server.Status.Pairing);

        var device = AskedClient();
        Assert.Equal(PairingStep.Question, _server.Status.Pairing);
        _server.AnswerPairing(_world.Question!, allow: true);
        Assert.Equal(PairingStep.Saving, _server.Status.Pairing);
        var key = device.Messages().OfType<Message.PairingKey>().Single();
        device.Send(_server, seq => new Message.PairingKeyAck(seq, key.KeyId));

        Assert.Equal(PairingStep.None, _server.Status.Pairing);
    }

    [Fact]
    public void An_expired_code_is_no_longer_shown_as_working()
    {
        _server.ShowPairingCode();

        _world.NowMicros += 120_000 * World.Ms;
        Assert.Equal(PairingStep.Code, _server.Status.Pairing);
        _world.NowMicros++;

        Assert.Equal(PairingStep.None, _server.Status.Pairing);
    }

    private TestClient AskedClient()
    {
        var secret = _server.ShowPairingCode();
        var client = Client(secret.KeyId, secret.Secret);
        client.Shake(_server);
        client.Send(_server, seq => new Message.DeviceName(seq, "new iPad"));
        client.Received.Clear();
        return client;
    }

    private TestClient Client(byte[] keyId, byte[] key)
    {
        var client = new TestClient(keyId, key);
        _others.Add(client);
        return client;
    }
}
