using Umbrapen.Session.Sessions;

namespace Umbrapen.Platform.Tests;

/// <summary>What counts as an open desktop, by simulated answers from Windows (wtsapi32.h).</summary>
public class DesktopTests
{
    private const int Active = 0; // WTSActive
    private const int Connected = 1; // WTSConnected
    private const int Disconnected = 4; // WTSDisconnected
    private const int Locked = 0; // WTS_SESSIONSTATE_LOCK
    private const int Unlocked = 1; // WTS_SESSIONSTATE_UNLOCK
    private const int Unknown = -1; // WTS_SESSIONSTATE_UNKNOWN

    [Theory]
    [InlineData(Active, Unlocked, true, true)]
    [InlineData(Active, Locked, true, false)]
    [InlineData(Active, Unknown, true, false)]
    [InlineData(Connected, Unlocked, true, false)]
    // Another user, or a remote connection that ended.
    [InlineData(Disconnected, Unlocked, true, false)]
    // An administrator prompt: no lock, but another desktop.
    [InlineData(Active, Unlocked, false, false)]
    public void Only_an_unlocked_session_on_a_screen_with_the_input_is_open(
        int state, int flags, bool takesInput, bool isOpen)
    {
        IDesktop desktop = new Desktop(() => (state, flags), () => takesInput);

        Assert.Equal(isOpen, desktop.IsOpen);
    }

    [Fact]
    public void When_Windows_does_not_answer_it_counts_as_closed()
    {
        IDesktop desktop = new Desktop(() => null, () => true);

        Assert.False(desktop.IsOpen);
    }

    /// <summary>By hand, on an unlocked PC: a CI machine may have no screen. It only reads.</summary>
    [Fact(Explicit = true)]
    public void This_unlocked_PC_is_open()
    {
        IDesktop desktop = new Desktop();
        const int Rounds = 1000;
        var clock = new SystemClock();

        var beforeUs = clock.NowMicros;
        var open = 0;
        for (var round = 0; round < Rounds; round++)
            open += desktop.IsOpen ? 1 : 0;
        var eachUs = (clock.NowMicros - beforeUs) / Rounds;

        TestContext.Current.TestOutputHelper!.WriteLine($"{eachUs} us each");
        Assert.Equal(Rounds, open);
        // Asked every 100 ms under the server's lock.
        Assert.InRange(eachUs, 0, 1_000);
    }
}
