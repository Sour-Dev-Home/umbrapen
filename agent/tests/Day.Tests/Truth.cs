using Umbrapen.Core.Protocol;
using Umbrapen.Platform;

namespace Umbrapen.Day.Tests;

/// <summary>What the PC may know about a key, as the user and the iPads were told.</summary>
internal enum KeyState
{
    /// <summary>The iPad has said that it stored the key, and nobody has told it yet that the PC did.</summary>
    Unsure,

    /// <summary>The PC said that it is paired.</summary>
    Saved,

    /// <summary>Removed, and the user was told that a restart brings it back.</summary>
    RemovedForNow,

    /// <summary>Removed or never saved.</summary>
    Gone,
}

/// <summary>
/// What is so, worked out from what the day did, and what the user may expect of it by the spec, never by asking the
/// program: the other half of each rule.
/// </summary>
internal sealed class Truth(DayClock clock)
{
    private const long SilenceUs = 3 * DayClock.Second;
    private const long UnansweredUs = 10 * DayClock.Second;
    private const long CodeUs = 2 * DayClock.Minute;
    private const long AwayUs = 2 * DayClock.Minute;
    private const long WaitUs = 10 * DayClock.Minute;
    private const long AnswerUs = 65 * DayClock.Second;

    // From the click until its 10 minutes begin, when the pen is off for as long as that ever takes.
    private const long BeginsWithinUs = 71 * DayClock.Second;

    // The connection looks once a second.
    private const long LookUs = 1_100 * DayClock.Ms;

    private const int SettleTicks = 10;
    private const int SleepTicks = 600;

    // When each iPad was there last.
    private readonly Dictionary<string, long> _seenUs = [];
    private long _codeUntilUs;
    private long _questionUntilUs;
    private long _lastTickUs = clock.NowMicros;

    // "Connect iPad", or the start of Umbrapen, that nothing has answered or ended yet.
    private long? _clickUs;
    private long _clickEndedUs = long.MinValue / 2;
    private bool _mayHaveSlept;

    // The iPad that a pause sent away, until it is back, and whether its time begins at the connection's next look.
    private string? _returning;
    private bool _isReturnDue;

    // A pause closes the port at the connection's next look, also when it is over by then. So one that connects in that
    // second is sent away again.
    private bool _isStopDue;

    public Dictionary<string, KeyState> Keys { get; } = [];

    public bool IsPaused { get; private set; }

    /// <summary>For how many more ticks with an open desktop the pen must stay away.</summary>
    public int HeldTicks { get; private set; }

    /// <summary>The pen session, also when it has ended.</summary>
    public Visit? Current { get; private set; }

    public bool IsConnected => Current is { IsOver: false };

    /// <summary>The key id of the code on the screen. Its answers are no paired key's.</summary>
    public string? CodeId { get; private set; }

    public bool IsCodeAlive => clock.NowMicros <= _codeUntilUs;

    /// <summary>
    /// Whether the user clicked "Connect iPad" and still waits for what comes of it: the window must say that it waits,
    /// or why it stopped.
    /// </summary>
    public bool IsClickOpen => _clickUs is not null;

    /// <summary>The network that the click was for, if it had one.</summary>
    public NetworkAdapter? ClickPlace { get; private set; }

    /// <summary>Whether an iPad has come since the last click, so that nothing is left to say about that click.</summary>
    public bool HasIpadComeSinceClick { get; private set; }

    /// <summary>Whether that has only just ended: the connection hears of it at its next look.</summary>
    public bool HasClickJustEnded => clock.NowMicros - _clickEndedUs <= LookUs;

    /// <summary>
    /// Whether the window may say that it stopped waiting: 10 minutes are over, or the PC may have slept since the click.
    /// A sleep or a stall that was over by then is no reason.
    /// </summary>
    public bool MayStopWaiting => _mayHaveSlept || clock.NowMicros - _clickUs >= WaitUs;

    public bool HasDevices => Keys.Values.Any(state => state is KeyState.Saved or KeyState.Unsure);

    public bool HaveTicksStopped => clock.NowMicros - _lastTickUs > DayClock.Second;

    /// <summary>Whether the pen may move, as far as the PC itself goes.</summary>
    public bool IsPenFree => HeldTicks == 0 && !HaveTicksStopped;

    /// <summary>
    /// Whether anything can need the port. At the edges of a time it says yes for longer. Not a click while the pen is
    /// off: the port must not open for it, nor stay open.
    /// </summary>
    public bool MayNeedPort => !IsPaused && (IsCodeAlive || clock.NowMicros <= _questionUntilUs
        || (HeldTicks == 0 && clock.NowMicros - _clickUs <= WaitUs + BeginsWithinUs)
        || _seenUs.Any(seen => IsPaired(seen.Key) && clock.NowMicros - seen.Value <= AwayUs));

    /// <summary>
    /// Whether something surely needs it. Not an iPad that has only just gone: App.Tests hold its 2 minutes exactly.
    /// </summary>
    public bool NeedsPort => !IsPaused && !_isStopDue
        && (IsCodeAlive || IsConnected || (IsClickOpen && !MayStopWaiting && IsPenFree));

    /// <summary>What can need the port, for a broken rule's text. Without any key id.</summary>
    public string Needs => $"code {IsCodeAlive}, connected {IsConnected}, clicked {IsClickOpen}, pen off for {HeldTicks}, "
        + "seconds since each iPad: " + string.Join(" ", _seenUs.Where(seen => IsPaired(seen.Key))
            .Select(seen => (clock.NowMicros - seen.Value) / DayClock.Second));

    public bool IsPaired(string id) => Keys.GetValueOrDefault(id, KeyState.Gone) is KeyState.Saved or KeyState.Unsure;

    /// <summary>A new Umbrapen runs, and nothing but the files is left of the one before.</summary>
    public void Started(bool isOpen)
    {
        EndCurrent();
        PortClosed();
        (IsPaused, _isStopDue, _returning, _lastTickUs) = (false, false, null, clock.NowMicros);
        HeldTicks = isOpen ? 0 : SettleTicks;
        ClickEnded();
        // It waits as if the user had clicked, but without a look at the network.
        if (HasDevices)
            Clicked(place: null);
    }

    /// <summary>The server is about to look at the desktop and the clock.</summary>
    public void Tick(bool isOpen)
    {
        if (HaveTicksStopped)
        {
            // A click in the last second of it came when the PC was as good as back.
            _mayHaveSlept |= clock.NowMicros - _clickUs > DayClock.Second;
            Hold(SettleTicks);
        }

        _lastTickUs = clock.NowMicros;
        if (!isOpen)
            Locked();
        else if (HeldTicks > 0)
            HeldTicks--;
        EndSilent();
        if (IsConnected)
            _seenUs[Current!.Id] = clock.NowMicros;
    }

    public void Locked()
    {
        ClickEnded();
        Hold(Math.Max(HeldTicks, SettleTicks));
    }

    /// <summary>The message can come late, and then the user may have clicked already. Nobody leaves with it.</summary>
    public void Unlocked()
    {
        // The click has 70 s, and what is left of them may be too short for the pen to come back.
        _mayHaveSlept |= clock.NowMicros - _clickUs > DayClock.Minute;
        Hold(Math.Max(HeldTicks, SettleTicks));
    }

    public void FallsAsleep()
    {
        _mayHaveSlept = true;
        Hold(SleepTicks);
    }

    /// <summary>The message can come late. If the PC slept after a click, the ticks were missing too.</summary>
    public void WokeUp() => Hold(SettleTicks);

    public void Paused()
    {
        if (IsConnected)
            _returning = Current!.Id;
        (IsPaused, _isStopDue, _isReturnDue) = (true, true, false);
        EndCurrent();
        ClickEnded();
        PortClosed();
    }

    public void Resumed() => (IsPaused, _isReturnDue) = (false, true);

    /// <summary>The connection has looked at what was asked of it.</summary>
    public void Looked()
    {
        // Its 2 minutes begin only now.
        if (_isReturnDue && _returning is { } returning)
            _seenUs[returning] = clock.NowMicros;
        (_isStopDue, _isReturnDue) = (false, false);
        if (!IsConnected)
            return;
        ClickEnded();
        _returning = null;
        // Also while the server has no time to find that it went silent.
        _seenUs[Current!.Id] = clock.NowMicros;
    }

    public void CodeShown(string id)
    {
        ClickEnded();
        (CodeId, _codeUntilUs) = (id, clock.NowMicros + CodeUs);
    }

    /// <summary>The code, and a pairing that is under way.</summary>
    public void CodeGone() => (CodeId, _codeUntilUs, _questionUntilUs) = (null, 0, 0);

    /// <summary>An iPad has used the code, and the PC asks the user. The code's other answers stay until it is over.</summary>
    public void CodeUsed() => (_codeUntilUs, _questionUntilUs) = (0, clock.NowMicros + AnswerUs);

    /// <summary>"Connect iPad".</summary>
    /// <param name="place">Where the port may open for it, or null where there was nothing to listen on.</param>
    public void Clicked(NetworkAdapter? place)
    {
        CodeGone();
        (_clickUs, _mayHaveSlept, ClickPlace, HasIpadComeSinceClick) = (clock.NowMicros, false, place, false);
    }

    /// <summary>An iPad came, the user ended it, or the window said why it is over.</summary>
    public void ClickEnded()
    {
        if (IsClickOpen)
            (_clickUs, _clickEndedUs) = (null, clock.NowMicros);
    }

    /// <summary>The listener is gone, and with it everybody who was connected.</summary>
    public void PortClosed()
    {
        CodeGone();
        _seenUs.Clear();
        // A port that closes while paused is what an iPad comes back to.
        if (!IsPaused)
            _returning = null;
    }

    /// <summary>The iPad's first packet made its session the one that has the pen.</summary>
    public void Connected(Visit visit)
    {
        EndCurrent();
        Current = visit;
        // Also when it is gone again before the connection looks.
        HasIpadComeSinceClick = true;
        _seenUs[visit.Id] = clock.NowMicros;
    }

    public void EndCurrent()
    {
        if (Current is { } current)
            current.IsOver = true;
    }

    /// <summary>A packet was taken by the PC. Not one that came after a limit: it never revives a session.</summary>
    public void Heard(Packet packet)
    {
        var visit = packet.Visit;
        visit.HeardUs = clock.NowMicros;
        if (packet.What is Message.Pong pong && clock.NowMicros - (long)pong.PingUs <= DayClock.Second / 2)
            visit.AnsweredUs = clock.NowMicros;
        if (packet.What is Message.Bye)
            visit.IsOver = true;
    }

    public void EndSilent()
    {
        if (Current is { } visit && IsSilent(visit, 0))
            visit.IsOver = true;
    }

    /// <summary>Whether the session's limits are over, by more than this.</summary>
    public bool IsSilent(Visit visit, long marginUs) => clock.NowMicros - visit.HeardUs > SilenceUs + marginUs
        || clock.NowMicros - visit.AnsweredUs > UnansweredUs + marginUs;

    public void Acknowledged(string id)
    {
        Keys[id] = KeyState.Unsure;
        // The connection finds a new key only when it looks.
        _seenUs[id] = clock.NowMicros + LookUs;
    }

    /// <summary>The iPad heard that the PC has saved its key. It may be removed since.</summary>
    public void Saved(string id)
    {
        _questionUntilUs = 0;
        if (Keys[id] == KeyState.Unsure)
            Keys[id] = KeyState.Saved;
    }

    public void Removed(string id, bool isForGood)
    {
        Keys[id] = isForGood ? KeyState.Gone : KeyState.RemovedForNow;
        _seenUs.Remove(id);
        if (Current?.Id == id)
            EndCurrent();
        if (!HasDevices)
            ClickEnded();
    }

    // It ends the code and the question too (threat 30). The two minutes of an iPad go on.
    private void Hold(int ticks)
    {
        HeldTicks = ticks;
        if (Current is { } current)
            current.TakenStroke = null;
        CodeGone();
    }
}
