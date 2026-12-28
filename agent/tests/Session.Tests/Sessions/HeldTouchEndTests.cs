using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;
using static Umbrapen.Session.Tests.Sessions.HeldTouchDesk;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>Whatever takes the pen away while a touch or its lift waits: nothing touches later, and nothing stays down.</summary>
public sealed class HeldTouchEndTests : IDisposable
{
    private const string UntoldLock = "a lock that nobody told of yet";

    private static readonly Dictionary<string, Action<HeldTouchDesk>> EndsByName = new()
    {
        ["interrupted"] = d => d.Input.Interrupt(),
        ["a lock"] = d => d.Server.SessionChanged(),
        ["a lock that a tick finds"] = d =>
        {
            d.World.IsOpen = false;
            d.Server.Tick();
        },
        [UntoldLock] = d => d.World.IsOpen = false,
        ["a sleep"] = d => d.Server.Suspending(),
        ["waking"] = d => d.Server.Resumed(),
        ["paused"] = d => d.Server.Pause(),
        ["a pairing question"] = d => d.AskToPair(),
        ["disconnected"] = d => d.Server.Disconnect(ByeReason.DeviceRemoved),
        ["the same iPad connects anew"] = d => d.ConnectAnew(),
        ["the client says bye"] = d => d.Client.Send(d.Server, seq => new Message.Bye(seq, 0)),
        ["the server's end"] = d => d.Server.Dispose(),
        ["the session ends"] = d => d.Input.End(),
        ["let go after a crash"] = d => d.Input.LetGo(),
    };

    private readonly HeldTouchDesk _desk = new();

    public static TheoryData<string> Ends => [.. EndsByName.Keys];

    public void Dispose() => _desk.Dispose();

    [Theory]
    [MemberData(nameof(Ends))]
    public void A_touch_that_waits_never_goes_out_after(string end)
    {
        _desk.TouchTheCanvas();
        _desk.PassTo(5);

        EndsByName[end](_desk);
        _desk.Pass(20);
        // The stroke doesn't go on from halfway either.
        if (end is not ("the session ends" or "let go after a crash"))
            _desk.Send(PenPhase.Move, Canvas, stroke: 2);
        _desk.Pass(300);

        Assert.Equal("0 hover 500", _desk.Log[0]);
        Assert.Equal(0, _desk.Touches);
        AssertAway();
    }

    [Theory]
    [MemberData(nameof(Ends))]
    public void A_lift_that_waits_comes_at_once_and_nothing_touches_after(string end)
    {
        _desk.TapOnTheCanvas();
        Assert.Equal("16 touch 500 512", _desk.Log[^1]);

        EndsByName[end](_desk);
        // Nobody has told the pen of this one: it lifts when it is due.
        if (end == UntoldLock)
            _desk.PassTo(21);

        Assert.DoesNotContain("touch", _desk.Log[^1], StringComparison.Ordinal);
        _desk.Pass(300);
        Assert.Equal(1, _desk.Touches);
        AssertAway();
    }

    public static TheoryData<string> DirectEnds => ["interrupted", "the session ends", "let go after a crash"];

    [Theory]
    [MemberData(nameof(DirectEnds))]
    public void A_record_that_fails_stops_nothing(string end)
    {
        _desk.TouchTheCanvas();
        _desk.PassTo(5);
        // With its end, so that the record hears of the lost stroke at once.
        _desk.Send(PenPhase.Up, Canvas, stroke: 2);
        _desk.OnLost = () => throw new InvalidOperationException("The record broke");

        Assert.Throws<InvalidOperationException>(() => EndsByName[end](_desk));

        Assert.Equal("5 away", _desk.Log[^1]);
        Assert.Equal(end == "let go after a crash", _desk.Pen.IsDisposed);
        _desk.OnLost = null;
        _desk.Pass(300);
        Assert.Equal(0, _desk.Touches);
        AssertAway();
    }

    [Fact]
    public void A_touch_that_no_tick_came_for_is_too_old_and_the_stroke_begins_again()
    {
        _desk.TouchTheCanvas();

        // The PC slept, or had no time.
        _desk.World.NowMicros += 100 * Ms;
        _desk.Input.Tick();
        Assert.Equal(0, _desk.Touches);

        _desk.Send(PenPhase.Move, Canvas, stroke: 2);
        _desk.Pass(20);
        Assert.EndsWith("touch 500 512", _desk.Log[^1], StringComparison.Ordinal);
        _desk.Send(PenPhase.Up, Canvas, stroke: 2);
        _desk.Pass(20);
        Assert.Equal(["TooOld Start"], _desk.Lost);
    }

    [Fact]
    public void A_lift_that_no_tick_came_for_still_comes()
    {
        _desk.TapOnTheCanvas();

        _desk.World.NowMicros += 5_000 * Ms;
        _desk.Input.Tick();

        Assert.DoesNotContain("touch", _desk.Log[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void A_new_surface_during_the_wait_drops_the_touch()
    {
        _desk.TouchTheCanvas();

        // The iPad was turned: the same place is another pixel now.
        _desk.SayHello(width: 50);
        _desk.PassTo(30);
        Assert.Equal(["0 hover 500"], _desk.Log);

        _desk.Send(PenPhase.Move, Canvas, stroke: 2);
        _desk.Pass(20);
        Assert.Contains("touch", _desk.Log[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void A_pen_that_fails_after_the_wait_does_not_stay_down()
    {
        _desk.TouchTheCanvas();
        _desk.Send(PenPhase.Move, 0.51f, stroke: 2);
        _desk.Send(PenPhase.Up, 0.51f, stroke: 2);
        _desk.Pen.Broken = state => state is { Contact: PenContact.Contact, X: 509 };

        _desk.World.NowMicros += 16 * Ms;
        Assert.Throws<InvalidOperationException>(_desk.Input.Tick);
        _desk.Input.Tick();
        Assert.Equal(["0 hover 500", "16 touch 500 512", "16 hover 500"], _desk.Log);

        // The end was among what was lost.
        _desk.Pen.Broken = null;
        _desk.Send(PenPhase.Move, 0.5f, stroke: 2);
        Assert.Equal(3, _desk.Log.Count);
    }

    private void AssertAway()
    {
        Assert.EndsWith("away", _desk.Log[^1], StringComparison.Ordinal);
        Assert.Null(_desk.Input.Pressing01);
        Assert.False(_desk.Input.IsStrokeOpen);
    }
}
