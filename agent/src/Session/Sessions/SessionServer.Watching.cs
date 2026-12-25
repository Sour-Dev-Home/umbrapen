using Umbrapen.Core;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// What the server tells the event log, and <see cref="StrokeWatch"/> of the frames that never get to the pen.
/// </summary>
internal sealed partial class SessionServer
{
    // Whether the log says that the pen is off. Under the lock.
    private bool _saidPenOff;

    // The PC goes to sleep, or slept while a session was open, and nothing came from that iPad since. What is found then
    // isn't said, because its time would tell when the PC woke. Written under the lock, and it begins anew with each
    // session. A stall of the ticks counts too: nobody can tell the two apart.
    private volatile bool _isAsleep;

    // Before that, a packet can still be from before the sleep. Under the lock.
    private bool _hasWoken;
    private int _saidPenFailed;

    // A loss wasn't said because of that. The next session says so at its own beginning, which tells no new time. An
    // iPad that said goodbye lost nothing, so that end stays unsaid. Under the lock.
    private bool _hidLoss;

    /// <summary>
    /// Whether the event log must hear nothing about the iPad now: the PC slept, and the iPad hasn't been heard since.
    /// From any thread, without the lock.
    /// </summary>
    public bool IsQuiet => IsQuietFor(Volatile.Read(ref _active));

    // The session is read before this, never after: End writes that the PC slept first, and then takes the session away.
    // So whoever still finds the session sees that it is over, and whoever doesn't finds that the PC slept.
    private bool IsQuietFor(Active? active) => IsOver(active) || _isAsleep;

    // Not ended yet. After a sleep that nothing told of, this is known before anything else is.
    private bool IsOver(Active? active) => active?.Link.MustEnd(clock.NowMicros) == true;

    /// <summary>What finds lost strokes, or null: the pen's own. Set before the first packet.</summary>
    public StrokeWatch? Watch { get; set; }

    /// <summary>
    /// Told what happened, or null. Set before the first packet. It is called under the server's lock too, so it must
    /// neither wait nor throw.
    /// </summary>
    public Action<LogEvent>? Happened { get; set; }

    partial void NoteHeld(Message? message, bool penWaits, long nowUs)
    {
        if (message is Message.PenFrame frame)
            Watch?.Miss(frame, penWaits ? StrokeLoss.PenWaits : StrokeLoss.MirroringWaits, nowUs);
    }

    partial void NoteNotFresh(Active active, Message.PenFrame frame, long ageUs, long nowUs)
    {
        var why = !active.Link.KnowsClock(nowUs) ? StrokeLoss.ClockUnknown
            : ageUs < 0 ? StrokeLoss.ClockWrong
            : StrokeLoss.TooOld;
        Watch?.Miss(frame, why, nowUs);
    }

    /// <summary>
    /// The pen or a timer had an error: says so once, and only while an iPad is connected. From any thread; it never
    /// waits.
    /// </summary>
    public void SayPenFailed()
    {
        if (Volatile.Read(ref _active) is { } active && !IsQuietFor(active)
            && Interlocked.Exchange(ref _saidPenFailed, 1) == 0)
        {
            Happened?.Invoke(LogEvent.PenFailed);
        }
    }

    private void FallAsleep() => (_isAsleep, _hasWoken) = (true, false);

    private void WakeUp() => (_isAsleep, _hasWoken) = (true, true);

    // A packet of the open session.
    private void HearAfterSleep()
    {
        if (_hasWoken)
            (_isAsleep, _hasWoken) = (false, false);
    }

    // Once until the pen is back, however often the wait begins again.
    private void SayPenOff(LogEvent why)
    {
        if (_active is null || _saidPenOff || IsOver(_active))
            return;
        _saidPenOff = true;
        Happened?.Invoke(why);
    }

    private void SayPenBack()
    {
        // Asked again with every tick, so it is said once the iPad goes on.
        if (!_saidPenOff || _hasWoken)
            return;
        // Without a wake, the sleep never came.
        _isAsleep = false;
        _saidPenOff = false;
        Happened?.Invoke(LogEvent.PenBack);
    }

    // A pause, a removal and the program's own end have events of their own.
    private void SayEnd(Active ended, ByeReason reason, bool isDrop)
    {
        if (!isDrop && reason is not (ByeReason.None or ByeReason.Finished))
            return;
        if (_isAsleep)
        {
            // None without a drop is the iPad's own goodbye. The port that closes says Finished.
            _hidLoss = isDrop || reason != ByeReason.None;
            return;
        }

        Happened?.Invoke(!isDrop ? LogEvent.Disconnected
            : ended.IsTouching ? LogEvent.ConnectionLostWhileDrawing
            : LogEvent.ConnectionLost);
    }

    private void SayConnected()
    {
        if (_hidLoss)
            Happened?.Invoke(LogEvent.ConnectionLostEarlier);
        _hidLoss = false;
        Happened?.Invoke(LogEvent.Connected);
    }

    // Why the pictures end when their session does.
    private static LogEvent ScreenEndOf(ByeReason reason) => reason switch
    {
        ByeReason.Paused => LogEvent.ScreenPaused,
        ByeReason.DeviceRemoved => LogEvent.ScreenRemoved,
        ByeReason.BackSoon => LogEvent.ScreenClosed,
        _ => LogEvent.ScreenDisconnected,
    };
}
