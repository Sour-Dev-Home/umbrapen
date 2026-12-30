using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>The view that fingers move, as the server hears of it and tells it (spec-v0 §5, "The view").</summary>
public sealed class ViewTests : IDisposable
{
    private const long Ms = World.Ms;

    private static readonly PenRegion Screen = new(0, 0, 1000, 1000);
    private static readonly byte[] KeyId = [.. Enumerable.Repeat((byte)1, 16)];

    private readonly World _world = new();
    private readonly Sink _sink = new();
    private readonly PenInput _pen;
    private readonly SessionServer _server;
    private readonly TestClient _client = new(KeyId, new byte[32]);

    public ViewTests()
    {
        _pen = new PenInput(_sink, Screen, _world);
        _server = new SessionServer(_world, _pen, _world, _world, _world);
        _world.Devices.Add((KeyId, new byte[32], "iPad"));
        _world.Activate(_server, _client);
    }

    public void Dispose()
    {
        _server.Dispose();
        _client.Dispose();
    }

    [Fact]
    public void Every_hello_is_answered_with_the_view_before_anything_else()
    {
        for (var i = 0; i < 2; i++)
        {
            SayHello();

            var messages = _client.Messages();
            var shown = Assert.IsType<Message.ShownView>(messages[0]);
            Assert.Equal((World.FirstView, 0u, new PixelEdges(0, 0, 1000, 1000)), (shown.Number, shown.Answers, shown.View));
            Assert.IsType<Message.HelloAck>(messages[1]);
        }
    }

    [Fact]
    public void A_wish_moves_the_view_and_is_answered_with_its_number()
    {
        SayHello();
        _client.Messages();

        var seq = Want(0.5f, 0.25f, 0.5f);

        var shown = Assert.IsType<Message.ShownView>(Assert.Single(_client.Messages()));
        Assert.Equal((2, seq, new PixelEdges(500, 250, 1000, 750)), (shown.Number, shown.Answers, shown.View));
        Assert.Equal(new PixelEdges(0, 0, 1000, 1000), shown.Area);
    }

    [Fact]
    public void A_wish_that_changes_nothing_is_answered_too()
    {
        SayHello();
        _client.Messages();

        var seq = Want(0, 0, 1);

        var shown = Assert.IsType<Message.ShownView>(Assert.Single(_client.Messages()));
        Assert.Equal((World.FirstView, seq), (shown.Number, shown.Answers));
    }

    [Theory]
    [InlineData(-300)]
    [InlineData(300)]
    public void A_wish_that_is_too_old_or_from_the_future_does_nothing(long aheadMs)
    {
        SayHello();
        _client.Messages();

        Want(0.5f, 0.5f, 0.5f, aheadMs * Ms);

        Assert.Empty(_client.Messages());
        Assert.Equal(Screen, _pen.View!.Shown);
    }

    [Fact]
    public void An_older_wish_never_undoes_a_newer_one()
    {
        SayHello();
        var older = _client.Seal(seq => Wish(seq, 0, 0, 0.5f));
        Want(0.5f, 0.5f, 0.5f);
        _client.Messages();

        _server.Receive(older, _client);

        Assert.Empty(_client.Messages());
        Assert.Equal(new PenRegion(500, 500, 500, 500), _pen.View!.Shown);
    }

    [Fact]
    public void A_flood_of_wishes_is_cut_to_a_rate_that_new_sessions_dont_raise()
    {
        SayHello();
        _client.Messages();

        for (var i = 0; i < 100; i++)
            Want(0, 0, 0.5f + (i * 0.001f));
        Assert.Equal(10, _client.Messages().Count);

        using var again = new TestClient(KeyId, new byte[32]);
        _world.Activate(_server, again);
        again.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, 0, 100, 100));
        again.Messages();
        again.Send(_server, seq => Wish(seq, 0, 0, 0.5f));
        Assert.Empty(again.Messages());

        _world.NowMicros += 25 * Ms;
        again.Send(_server, seq => Wish(seq, 0, 0, 0.5f));
        Assert.Single(again.Messages());
    }

    [Fact]
    public void Every_view_says_that_one_finger_and_two_may_move_it()
    {
        SayHello();
        Want(0.5f, 0.5f, 0.5f);

        var shown = _client.Messages().OfType<Message.ShownView>().ToList();
        Assert.Equal(2, shown.Count);
        Assert.All(shown, view => Assert.Equal(ViewFingers.One | ViewFingers.Two, view.Fingers));
    }

    [Fact]
    public void An_iPad_of_another_shape_starts_in_the_middle_and_again_when_it_is_turned()
    {
        _client.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, 0, 50, 100));
        Assert.Equal(
            new PixelEdges(250, 0, 750, 1000), _client.Messages().OfType<Message.ShownView>().Single().View);

        _client.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, 0, 100, 50));
        Assert.Equal(
            new PixelEdges(0, 250, 1000, 750), _client.Messages().OfType<Message.ShownView>().Single().View);
    }

    [Fact]
    public void A_view_that_changed_while_the_pen_failed_is_told_at_the_next_tick()
    {
        SayHello();
        _client.Send(_server, seq => _world.PenFrame(seq, PenPhase.Down));
        _client.Messages();
        _sink.Fails = true;
        Assert.Throws<InvalidOperationException>(() => _client.Send(
            _server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, 0, 100, 50)));
        _sink.Fails = false;
        Assert.Empty(_client.Messages());

        _server.Tick();

        var shown = Assert.Single(_client.Messages().OfType<Message.ShownView>());
        Assert.Equal((2, new PixelEdges(0, 250, 1000, 750)), (shown.Number, shown.View));
    }

    // The page draws on the old view for ever when the message that told it of the new one got lost.
    [Fact]
    public void A_page_that_draws_on_another_view_is_told_again_ten_times_a_second_at_most()
    {
        SayHello();
        Want(0.5f, 0.5f, 0.5f);
        _client.Messages();

        DrawOn(World.FirstView);
        Assert.Empty(_client.Messages());

        _world.NowMicros += 100 * Ms;
        for (var i = 0; i < 5; i++)
            DrawOn(World.FirstView);
        Assert.Equal(2, Assert.IsType<Message.ShownView>(Assert.Single(_client.Messages())).Number);

        _world.NowMicros += 100 * Ms;
        DrawOn(2);
        Assert.Empty(_client.Messages());
    }

    [Theory]
    [InlineData("locked")]
    [InlineData("paused")]
    [InlineData("pairing")]
    public void A_wish_does_nothing_while_nothing_from_the_iPad_counts(string why)
    {
        SayHello();
        TestClient? another = null;
        switch (why)
        {
            case "locked":
                _world.IsOpen = false;
                _server.Tick();
                break;
            case "paused":
                _server.Pause();
                break;
            default:
                var code = _server.ShowPairingCode();
                another = new TestClient(code.KeyId, code.Secret);
                another.Shake(_server);
                another.Send(_server, seq => new Message.DeviceName(seq, "new"));
                Assert.NotNull(_world.Question);
                break;
        }
        _client.Messages();

        Want(0.5f, 0.5f, 0.5f);
        another?.Dispose();

        Assert.Empty(_client.Messages());
        // A pause ends the session, and its view with it.
        Assert.Equal(why == "paused" ? null : Screen, _pen.View?.Shown);
    }

    [Fact]
    public void The_next_session_starts_with_the_whole_area()
    {
        SayHello();
        Want(0.5f, 0.5f, 0.5f);

        using var again = new TestClient(KeyId, new byte[32]);
        _world.Activate(_server, again);
        again.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, 0, 100, 100));

        var shown = again.Messages().OfType<Message.ShownView>().Single();
        Assert.Equal((3, new PixelEdges(0, 0, 1000, 1000)), (shown.Number, shown.View));
    }

    private void SayHello() =>
        _client.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, 0, 100, 100));

    private void DrawOn(byte view) =>
        _client.Send(_server, seq => (Message.PenFrame)_world.PenFrame(seq, PenPhase.Hover) with { View = view });

    private uint Want(float left, float top, float size, long aheadUs = 0)
    {
        var sent = 0u;
        _client.Send(_server, seq => Wish(sent = seq, left, top, size, aheadUs));
        return sent;
    }

    private Message.WantedView Wish(uint seq, float left, float top, float size, long aheadUs = 0) =>
        new(seq, (ulong)(_world.NowMicros + aheadUs), left, top, size);

    private sealed class Sink : IPenSink
    {
        public bool Fails { get; set; }

        public bool Apply(in PenState state) => Fails ? throw new InvalidOperationException("The pen broke") : true;

        public bool Lift() => true;

        public void Follow(PenRegion monitor) => throw new NotSupportedException("No monitor changes here.");

        public void Dispose()
        {
        }
    }
}
