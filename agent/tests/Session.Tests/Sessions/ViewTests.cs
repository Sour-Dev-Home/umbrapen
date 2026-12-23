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
    private readonly PenInput _pen;
    private readonly SessionServer _server;
    private readonly TestClient _client = new(KeyId, new byte[32]);

    public ViewTests()
    {
        _pen = new PenInput(new Sink(), Screen, _world);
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
    public void The_switches_on_the_PC_are_told_with_the_view_and_within_a_tick_of_a_change()
    {
        SayHello();
        Want(0.5f, 0.5f, 0.5f);
        var before = _client.Messages().OfType<Message.ShownView>().Last();
        Assert.Equal(ViewFingers.One | ViewFingers.Two, before.Fingers);

        _pen.Choose(PenSettings.Default with { ViewByOneFinger = false });
        _pen.Tick();
        _server.Tick();
        _server.Tick();

        var shown = Assert.Single(_client.Messages().OfType<Message.ShownView>());
        Assert.Equal((before.Number, before.View, ViewFingers.Two), (shown.Number, shown.View, shown.Fingers));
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
    public void A_view_that_a_frame_changed_is_told_at_once()
    {
        SayHello();
        Want(0.5f, 0.5f, 0.5f);
        _client.Messages();
        // No finger may move it any more, so it goes back to the start.
        _pen.Choose(PenSettings.Default with { ViewFromIPad = false, ViewByOneFinger = false });

        _client.Send(
            _server, seq => (Message.PenFrame)_world.PenFrame(seq, PenPhase.Down) with { View = 2 });

        var shown = Assert.IsType<Message.ShownView>(Assert.Single(_client.Messages()));
        Assert.Equal((3, new PixelEdges(0, 0, 1000, 1000)), (shown.Number, shown.View));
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

    [Fact]
    public void A_wish_does_nothing_while_the_PC_is_locked()
    {
        SayHello();
        _client.Messages();
        _world.IsOpen = false;
        _server.Tick();
        _client.Messages();

        Want(0.5f, 0.5f, 0.5f);

        Assert.Empty(_client.Messages());
        Assert.Equal(Screen, _pen.View!.Shown);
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
        public bool Apply(in PenState state) => true;

        public bool Lift() => true;

        public void Dispose()
        {
        }
    }
}
