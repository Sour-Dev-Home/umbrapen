using System.Net;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>
/// Whose address may ask for the offer that waits: the one that the pen session's last valid packet came from
/// (docs/release-listener-plan.md, "The second path, /mirror").
/// </summary>
public sealed class OfferAddressTests : IDisposable
{
    private static readonly IPAddress _here = IPAddress.Parse("192.0.2.1");
    private static readonly IPAddress _there = IPAddress.Parse("192.0.2.2");

    private readonly MirroredIPad _iPad = new();

    public OfferAddressTests()
    {
        // A lost connection and a new session: an offer waits, and nothing takes it.
        _iPad.Drop();
        _iPad.Return();
        Assert.True(_iPad.Mirroring.CanBind);
    }

    public void Dispose() => _iPad.Dispose();

    [Fact]
    public void It_follows_the_sessions_valid_packets_and_nothing_else()
    {
        var client = _iPad.Client!;
        client.RemoteAddress = _here;
        Assert.Same(_iPad.Mirroring, _iPad.Server.OfferFor(_here));
        Assert.Null(_iPad.Server.OfferFor(_there));

        using var elsewhere = new TestClient(MirroredIPad.Id, new byte[32]) { RemoteAddress = _there };
        var packet = client.Seal(seq => new Message.Ping(seq, 1));
        _iPad.Server.Receive([.. packet[..^1], (byte)(packet[^1] ^ 1)], elsewhere);
        _iPad.Server.Receive(elsewhere.Init, elsewhere);
        Assert.Null(_iPad.Server.OfferFor(_there));

        _iPad.Server.Receive(packet, elsewhere);
        Assert.Same(_iPad.Mirroring, _iPad.Server.OfferFor(_there));
        Assert.Null(_iPad.Server.OfferFor(_here));
        // The same one again counts for nobody.
        _iPad.Server.Receive(packet, client);
        Assert.Null(_iPad.Server.OfferFor(_here));
    }

    [Fact]
    public void A_transport_that_does_not_know_the_address_gets_no_pictures()
    {
        Assert.Null(_iPad.Client!.RemoteAddress);

        Assert.Null(_iPad.Server.OfferFor(_here));
        Assert.Null(_iPad.Server.OfferFor(IPAddress.Any));
    }

    [Fact]
    public void Another_paired_iPad_that_is_turned_away_does_not_change_it()
    {
        _iPad.Client!.RemoteAddress = _here;
        using var other = new TestClient(MirroredIPad.OtherId, [.. Enumerable.Repeat((byte)1, 32)]) { RemoteAddress = _there };
        other.Shake(_iPad.Server);

        other.Send(_iPad.Server, seq => new Message.Ping(seq, 1));

        Assert.Equal((byte)ByeReason.Busy, Assert.IsType<Message.Bye>(Assert.Single(other.Messages())).Reason);
        Assert.Null(_iPad.Server.OfferFor(_there));
        Assert.Same(_iPad.Mirroring, _iPad.Server.OfferFor(_here));
    }

    [Fact]
    public void A_session_that_a_newer_one_replaced_does_not_change_it()
    {
        var replaced = _iPad.Client!;
        replaced.RemoteAddress = _here;
        _iPad.TakeOffer();
        _iPad.Show();
        _iPad.Return();
        _iPad.Client!.RemoteAddress = _there;
        // On its way since before. An answer to the last ping would end the mirroring.
        replaced.Send(_iPad.Server, seq => new Message.Pong(seq, 1, 1, 1));
        Assert.Null(_iPad.Server.OfferFor(_there));

        _iPad.Pass(1_000);

        Assert.True(_iPad.Mirroring.CanBind);
        Assert.Same(_iPad.Mirroring, _iPad.Server.OfferFor(_there));
        Assert.Null(_iPad.Server.OfferFor(_here));
    }

    [Fact]
    public void Nobody_gets_one_that_is_taken_or_over()
    {
        _iPad.Client!.RemoteAddress = _here;
        _iPad.World.NowMicros += 1_001 * World.Ms;
        // No tick has noticed yet.
        Assert.False(_iPad.Mirroring.IsEnded);
        Assert.Null(_iPad.Server.OfferFor(_here));
        _iPad.World.NowMicros -= 1_001 * World.Ms;
        Assert.NotNull(_iPad.Server.OfferFor(_here));

        _iPad.TakeOffer();

        Assert.Null(_iPad.Server.OfferFor(_here));
    }
}
