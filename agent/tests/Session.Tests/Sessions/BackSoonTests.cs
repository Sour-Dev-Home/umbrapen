using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>What a device hears when the program quits (ADR 0018). Only then may it keep its key and wait.</summary>
public sealed class BackSoonTests : IDisposable
{
    private static readonly byte[] Id = [.. Enumerable.Repeat((byte)0xA, 16)];
    private static readonly byte[] Key = new byte[32];

    private readonly World _world = new();
    private readonly SessionServer _server;
    private readonly List<TestClient> _clients = [];

    public BackSoonTests()
    {
        Assert.True(_world.TryAdd(Id, Key, "iPad"));
        _server = new SessionServer(_world, _world, _world, _world, _world);
    }

    public void Dispose()
    {
        _world.PenFails = false;
        _server.Dispose();
        _clients.ForEach(c => c.Dispose());
    }

    [Fact]
    public void Quitting_tells_the_connected_device_that_the_PC_is_back_soon()
    {
        var client = Client(Id, Key);
        _world.Activate(_server, client);

        _server.Dispose();

        Assert.Equal([ByeReason.BackSoon], Goodbyes(client));
        Assert.Equal(1, _world.Ends);
        // Closing the port afterwards says nothing more.
        _server.Disconnect(ByeReason.Finished);
        Assert.Empty(Goodbyes(client));
    }

    [Fact]
    public void Quitting_says_so_also_when_the_pen_cannot_be_lifted()
    {
        var client = Client(Id, Key);
        _world.Activate(_server, client);
        _world.PenFails = true;

        Assert.Throws<InvalidOperationException>(_server.Dispose);

        Assert.Equal([ByeReason.BackSoon], Goodbyes(client));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Quitting_refuses_a_pairing_that_is_not_finished(bool isAllowed)
    {
        var secret = _server.ShowPairingCode();
        var client = Client(secret.KeyId.ToArray(), secret.Secret.ToArray());
        client.Shake(_server);
        client.Send(_server, seq => new Message.DeviceName(seq, "iPad"));
        if (isAllowed)
            _server.AnswerPairing(_world.Question!, allow: true);

        _server.Dispose();

        Assert.Equal([ByeReason.PairingDenied], Goodbyes(client));
    }

    [Fact]
    public void Quitting_tells_nobody_whose_session_never_began()
    {
        var client = Client(Id, Key);
        client.Shake(_server);
        client.Received.Clear();

        _server.Dispose();

        Assert.Empty(client.Received);
    }

    [Theory]
    [InlineData("pause", nameof(ByeReason.Paused))]
    [InlineData("remove", nameof(ByeReason.DeviceRemoved))]
    [InlineData("close the port", nameof(ByeReason.Finished))]
    [InlineData("replace", null)]
    public void Quitting_after_another_end_adds_nothing(string how, string? reason)
    {
        var client = Client(Id, Key);
        _world.Activate(_server, client);
        switch (how)
        {
            case "pause":
                _server.Pause();
                break;
            case "remove":
                _server.Remove(Id);
                break;
            case "replace":
                _world.Activate(_server, Client(Id, Key));
                break;
            default:
                _server.Disconnect(ByeReason.Finished);
                break;
        }

        _server.Dispose();

        Assert.Equal(reason is null ? [] : [reason], Goodbyes(client).Select(r => r.ToString()));
    }

    private static List<ByeReason> Goodbyes(TestClient client)
    {
        var reasons = client.Messages().OfType<Message.Bye>().Select(b => (ByeReason)b.Reason).ToList();
        client.Received.Clear();
        return reasons;
    }

    private TestClient Client(byte[] keyId, byte[] key)
    {
        var client = new TestClient(keyId, key);
        _clients.Add(client);
        return client;
    }
}
