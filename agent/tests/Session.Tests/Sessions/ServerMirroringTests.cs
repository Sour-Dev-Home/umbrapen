#if DEBUG
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>When the server offers a mirroring, and what ends it.</summary>
public sealed class ServerMirroringTests : IDisposable
{
    private const long Ms = World.Ms;
    private static readonly byte[] Id = [.. Enumerable.Repeat((byte)0xA, 16)];
    private static readonly byte[] Key = [.. Enumerable.Repeat((byte)1, 32)];

    private readonly World _world = new();
    private readonly SessionServer _server;
    private readonly List<TestClient> _clients = [];

    public ServerMirroringTests()
    {
        Assert.True(_world.TryAdd(Id, Key, "iPad"));
        _server = new SessionServer(_world, _world, _world, _world, _world);
        for (var i = 0; i < 20; i++)
            _server.Tick();
    }

    public void Dispose()
    {
        _server.Dispose();
        foreach (var client in _clients)
            client.Dispose();
    }

    [Fact]
    public void With_the_option_on_the_first_hello_is_answered_with_one_offer()
    {
        Enable();
        var client = Activate();

        Hello(client);

        var messages = client.Messages();
        var offer = Assert.Single(messages.OfType<Message.MirrorOffer>());
        Assert.IsType<Message.HelloAck>(messages[0]);
        Assert.False(offer.AgentKey.Span.SequenceEqual(offer.ClientKey.Span));
        Assert.Equal(offer.Mirroring, _server.CurrentMirroring!.Number);
        Hello(client);
        Assert.Empty(client.Messages().OfType<Message.MirrorOffer>());
    }

    [Fact]
    public void With_the_option_off_nothing_is_offered()
    {
        var client = Activate();

        Hello(client);

        Assert.Empty(client.Messages().OfType<Message.MirrorOffer>());
        Assert.Null(_server.CurrentMirroring);
        Assert.Null(_server.Pictures);
    }

    [Fact]
    public void A_withheld_pen_is_offered_nothing()
    {
        Enable();
        var client = Activate();
        _server.SessionChanged();

        Hello(client);

        Assert.Empty(client.Messages().OfType<Message.MirrorOffer>());
    }

    public static TheoryData<string> Ends =>
    [
        "pause", "remove", "disconnect", "dispose", "session changed", "suspending", "resumed", "desktop closed",
        "silent session", "new session", "bye", "new code", "stale offer",
    ];

    [Theory]
    [MemberData(nameof(Ends))]
    public void Every_end_of_the_pen_ends_the_mirroring_for_good(string end)
    {
        Enable();
        var client = Activate();
        Hello(client);
        var mirroring = _server.CurrentMirroring!;
        Assert.False(mirroring.IsEnded);

        End(end, client);

        Assert.True(mirroring.IsEnded);
        Assert.Null(_server.CurrentMirroring);

        // It never starts again by itself, not even for a new session.
        _server.Resume();
        _world.IsOpen = true;
        for (var i = 0; i < 700; i++)
        {
            _world.NowMicros += 100 * Ms;
            _server.Tick();
        }

        if (end is "dispose" or "remove")
            return;
        var again = Activate();
        Hello(again);
        Assert.Empty(again.Messages().OfType<Message.MirrorOffer>());
        Assert.Null(_server.CurrentMirroring);
    }

    [Fact]
    public void The_mirroring_is_marked_before_the_pen_is_lifted_and_ends_when_the_lift_throws()
    {
        Enable();
        var client = Activate();
        Hello(client);
        var mirroring = _server.CurrentMirroring!;
        _world.PenFails = true;

        Assert.Throws<InvalidOperationException>(_server.Pause);

        Assert.True(mirroring.IsEnded);
        Assert.Null(_server.CurrentMirroring);
        _world.PenFails = false;
    }

    [Theory]
    [InlineData("pause")]
    [InlineData("session changed")]
    [InlineData("disconnect")]
    [InlineData("suspending")]
    [InlineData("resumed")]
    [InlineData("dispose")]
    [InlineData("remove")]
    public void An_end_stops_the_pictures_while_the_pen_holds_the_lock(string end)
    {
        Enable();
        var client = Activate();
        Hello(client);
        var mirroring = _server.CurrentMirroring!;
        var offer = client.Messages().OfType<Message.MirrorOffer>().Single();
        using var iPad = PictureChannel.ForClient(offer.Mirroring, offer.AgentKey.Span, offer.ClientKey.Span);
        Span<byte> shown = stackalloc byte[Codec.MaxMessageBytes];
        var packet = new byte[2_000];
        Assert.True(iPad.TrySeal(shown[..Codec.Encode(new Message.PictureShown(0, 0), shown)], packet, out var length));
        Assert.True(mirroring.TryReceive(packet.AsSpan(0, length), this));
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        _world.OnHandle = message =>
        {
            if (message is not Message.PenFrame)
                return;
            held.Set();
            release.Wait(Patience);
        };
        var injection = Start(() => client.Send(_server, _world.PenFrame));
        Assert.True(held.Wait(Patience, TestContext.Current.CancellationToken));
        Assert.True(mirroring.TrySeal([2], new byte[64], pictureFromUs: null, out _));

        var ending = Start(() => End(end, client));
        var stopped = SpinWait.SpinUntil(() => mirroring.IsEnded, Patience);
        var isSealed = mirroring.TrySeal([2], new byte[64], pictureFromUs: null, out _);
        release.Set();

        Assert.True(injection.Join(Patience));
        Assert.True(ending.Join(Patience));
        Assert.True(stopped);
        Assert.False(isSealed);
    }

    [Theory]
    [InlineData("pause", true)]
    [InlineData("remove", true)]
    [InlineData("remove another", false)]
    public void An_offer_made_while_an_end_waits_for_the_lock_is_marked_from_the_start(string end, bool isMarked)
    {
        Enable();
        var client = Activate();
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        _world.OnHandle = message =>
        {
            if (message is not Message.Hello)
                return;
            held.Set();
            release.Wait(Patience);
        };
        bool? endedWhenSent = null;
        client.OnSend = () => endedWhenSent ??= _server.CurrentMirroring?.IsEnded;
        var hello = Start(() => Hello(client));
        Assert.True(held.Wait(Patience, TestContext.Current.CancellationToken));
        var ending = Start(() => End(end, client));
        Assert.True(SpinWait.SpinUntil(() => ending.ThreadState.HasFlag(ThreadState.WaitSleepJoin), Patience));

        release.Set();

        Assert.True(hello.Join(Patience));
        Assert.True(ending.Join(Patience));
        Assert.Equal(isMarked, endedWhenSent);
    }

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private static Thread Start(Action action)
    {
        var thread = new Thread(() => action()) { IsBackground = true };
        thread.Start();
        return thread;
    }

    private void End(string end, TestClient client)
    {
        switch (end)
        {
            case "pause":
                _server.Pause();
                break;
            case "remove":
                _world.Devices.Clear();
                _server.Remove(Id);
                break;
            case "remove another":
                _server.Remove(new byte[16]);
                break;
            case "disconnect":
                _server.Disconnect(ByeReason.Finished);
                break;
            case "dispose":
                _server.Dispose();
                break;
            case "session changed":
                _server.SessionChanged();
                break;
            case "suspending":
                _server.Suspending();
                break;
            case "resumed":
                _server.Resumed();
                break;
            case "desktop closed":
                _world.IsOpen = false;
                _server.Tick();
                break;
            case "silent session":
                _world.NowMicros += 3_001 * Ms;
                _server.Tick();
                break;
            case "new session":
                Activate();
                break;
            case "bye":
                client.Send(_server, seq => new Message.Bye(seq, 1));
                break;
            case "new code":
                _server.ShowPairingCode();
                _server.HidePairingCode();
                break;
            default:
                // The pen's session stays alive while nobody takes the offer.
                for (var i = 0; i < 11; i++)
                {
                    _world.NowMicros += 1_000 * Ms;
                    var now = (ulong)_world.NowMicros;
                    client.Send(_server, seq => new Message.Pong(seq, now, now, now));
                    _server.Tick();
                }

                break;
        }
    }

    private void Enable() => _server.EnableMirroring(() => throw new InvalidOperationException("No pictures here."));

    private TestClient Activate()
    {
        var client = new TestClient(Id, Key);
        _clients.Add(client);
        _world.Activate(_server, client);
        return client;
    }

    private void Hello(TestClient client) =>
        client.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, default, 1024, 768));
}
#endif
