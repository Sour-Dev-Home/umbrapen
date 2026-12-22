using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>What the messages from Windows do. No window is made, and no message is sent.</summary>
public sealed class DesktopWatchTests : IDisposable
{
    private const int Lock = 0x7; // WTS_SESSION_LOCK
    private const int PowerStatusChange = 0xA; // PBT_APMPOWERSTATUSCHANGE
    private const int SettleTurns = 10;

    private readonly World _world = new();
    private readonly List<Exception> _errors = [];
    private readonly SessionServer _server;
    private readonly TestClient _client = new(new byte[16], new byte[32]);

    public DesktopWatchTests()
    {
        Assert.True(_world.TryAdd(new byte[16], new byte[32], "iPad"));
        _server = new SessionServer(_world, _world, _world, _world, _world);
        _world.Activate(_server, _client);
    }

    public void Dispose()
    {
        _world.PenFails = false;
        _server.Dispose();
        _client.Dispose();
    }

    [Theory]
    [InlineData(DesktopWatch.SessionChange, Lock)]
    [InlineData(DesktopWatch.PowerChange, DesktopWatch.Suspend)]
    public void A_lock_or_sleep_takes_the_pen_away(int message, int kind)
    {
        Pass(message, kind);

        Assert.Equal(1, _world.Interruptions);
        _client.Send(_server, _world.PenFrame);
        Assert.Empty(_world.Input);
    }

    [Fact]
    public void Waking_up_ends_the_long_wait_of_a_sleep()
    {
        Pass(DesktopWatch.PowerChange, DesktopWatch.Suspend);
        Pass(DesktopWatch.PowerChange, DesktopWatch.ResumeAutomatic);

        for (var turn = 0; turn < SettleTurns; turn++)
            _server.Tick();
        _client.Send(_server, _world.PenFrame);

        Assert.Equal(["PenFrame"], _world.Input);
    }

    [Theory]
    // A battery's change, and a message that isn't about the desktop.
    [InlineData(DesktopWatch.PowerChange, PowerStatusChange)]
    [InlineData(0x0312, Lock)]
    public void Other_messages_leave_the_pen_alone(int message, int kind)
    {
        Pass(message, kind);

        _client.Send(_server, _world.PenFrame);
        Assert.Equal((0, "PenFrame"), (_world.Interruptions, Assert.Single(_world.Input)));
    }

    [Fact]
    public void A_pen_that_fails_is_reported_and_does_not_end_the_app()
    {
        _world.PenFails = true;

        Pass(DesktopWatch.SessionChange, Lock);

        Assert.IsType<InvalidOperationException>(Assert.Single(_errors));
        _client.Send(_server, _world.PenFrame);
        Assert.Empty(_world.Input);
    }

    [Theory]
    [InlineData(true, 1, 0)]
    [InlineData(false, 1, 1)]
    [InlineData(true, 0, 1)]
    [InlineData(false, 0, 2)]
    public void A_registration_that_Windows_refuses_is_reported(bool session, int power, int reported)
    {
        var registration = DesktopWatch.Register(() => session, () => power, _errors.Add);

        Assert.Equal((power, reported), ((int)registration, _errors.Count));
    }

    private void Pass(int message, int kind) => DesktopWatch.Pass(message, kind, _server, _errors.Add);
}
