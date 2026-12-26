using Umbrapen.Core.Protocol;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Session.Tests.Pairing;

/// <summary>
/// A paired iPad that scans a code again keeps its key (docs/find-the-pc-again.md, way 1). So the PC must take that key
/// while the code shows, and leave the code for another iPad.
/// </summary>
public sealed class PairedWhileCodeShowsTests : IDisposable
{
    private static readonly byte[] KeyId = [.. Enumerable.Repeat((byte)1, 16)];

    private readonly World _world = new();
    private readonly SessionServer _server;

    public PairedWhileCodeShowsTests()
    {
        _server = new SessionServer(_world, _world, _world, _world, _world);
        Assert.True(_world.TryAdd(KeyId, new byte[32], "iPad"));
    }

    public void Dispose() => _server.Dispose();

    [Fact]
    public void The_status_tells_a_new_session_of_the_same_iPad_from_the_old_one()
    {
        using var old = new TestClient(KeyId, new byte[32]);
        _world.Activate(_server, old);
        var before = _server.Status;

        using var again = new TestClient(KeyId, new byte[32]);
        again.Shake(_server);
        Assert.Equal(before.Sessions, _server.Status.Sessions);
        again.Send(_server, seq => new Message.Ping(seq, 1));

        Assert.Equal(before.Sessions + 1, _server.Status.Sessions);
        Assert.Equal(before.ConnectedKeyId, _server.Status.ConnectedKeyId);

        // One that is turned away has no session.
        byte[] otherId = [.. Enumerable.Repeat((byte)2, 16)];
        Assert.True(_world.TryAdd(otherId, new byte[32], "Other"));
        using var other = new TestClient(otherId, new byte[32]);
        other.Shake(_server);
        other.Send(_server, seq => new Message.Ping(seq, 1));
        Assert.Equal(before.Sessions + 1, _server.Status.Sessions);
    }

    [Fact]
    public void A_paired_iPad_draws_with_its_saved_key_and_the_code_stays_for_another()
    {
        var asked = 0;
        _world.OnAsk = () => asked++;
        var code = _server.ShowPairingCode();

        using var paired = new TestClient(KeyId, new byte[32]);
        _world.Activate(_server, paired);
        paired.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Native, 0, 100, 100));
        paired.Send(_server, _world.PenFrame);

        Assert.Equal(["Hello", "PenFrame"], _world.Input);
        Assert.Equal(KeyId, _server.Status.ConnectedKeyId);
        Assert.Equal(0, asked);
        Assert.Equal(PairingStep.Code, _server.Status.Pairing);
        Assert.Equal([KeyId], _world.Devices.Select(d => d.KeyId));

        using var second = new TestClient(code.KeyId, code.Secret);
        second.Shake(_server);
        second.Send(_server, seq => new Message.DeviceName(seq, "Second iPad"));
        Assert.Equal(1, asked);
        _server.AnswerPairing(_world.Question!, allow: true);
        var key = second.Messages().OfType<Message.PairingKey>().Single();
        second.Send(_server, seq => new Message.PairingKeyAck(seq, key.KeyId));

        Assert.Equal(["iPad", "Second iPad"], _world.Devices.Select(d => d.Name));
        Assert.Equal(key.KeyId.ToArray(), _world.Devices[1].KeyId);
    }
}
