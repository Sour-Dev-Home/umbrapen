using Umbrapen.Core;
using Umbrapen.Core.Pen;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// The pen's monitor can change while Umbrapen runs: another resolution, or another monitor to the left. Every tick looks,
/// also without an iPad and with mirroring off (ADR 0014, "The view").
/// </summary>
internal sealed partial class SessionServer
{
    // Longer than a change of the monitors takes, during which no reading need come [NEEDS VERIFICATION].
    private const long UnreadSaidAfterUs = 5_000_000;

    // The first tick in a row that got no reading, or null, and whether the log has said so. Under the lock.
    private long? _unreadSinceUs;
    private bool _isUnreadSaid;

    /// <summary>
    /// The main monitor as Windows had it a moment ago, given the one that the pen has. It must not wait for Windows: over
    /// a second without a tick turns the pen off. Without it, in tests, the pen keeps its monitor. Set before the first tick.
    /// </summary>
    public Func<PenRegion, MonitorLook>? Monitor { get; set; }

    /// <summary>
    /// Whether Windows shows another monitor than the agreed one, or a change of it. No when it doesn't say. It asks Windows
    /// and may wait for it, so call it only after the pictures have ended.
    /// </summary>
    public bool IsAnother(MirrorScope agreed) => _look().ShowsAnother(agreed);

    /// <summary>
    /// Ends the pictures at once, and only then looks for the reason: when the monitor changed, that is the one. It may
    /// wait for Windows, never for the server's lock.
    /// </summary>
    /// <param name="why">The reason otherwise.</param>
    /// <returns>Whether <paramref name="why"/> is the reason: not the monitor, and nothing else had ended them before.</returns>
    public bool StopPicturesThenLook(LogEvent why)
    {
        var agreement = _agreement;
        var isFirst = agreement?.TryEnd() == true;
        EndPicturesNow(why);
        if (!isFirst)
            return false;
        var isAnother = false;
        try
        {
            isAnother = IsAnother(agreement!.Agreed);
        }
        finally
        {
            agreement!.Say(isAnother ? LogEvent.ScreenMonitorChanged : why);
        }

        return !isAnother;
    }

    /// <summary>Before the lock: what the newest reading means for the user's agreement.</summary>
    /// <returns>The monitor's edges, or null when nobody knows.</returns>
    private PenRegion? ReadMonitor()
    {
        if (Monitor is not { } read)
        {
            LookAtScreen();
            return null;
        }

        MonitorLook now = default;
        try
        {
            now = read(pen.Monitor);
        }
        finally
        {
            // Not by the server's own look, which asks Windows.
            EndUnlessCovered(now);
        }

        return now.Edges;
    }

    /// <summary>
    /// Under the lock. The pictures end first, and with them an open question and a yes to it: none of them may come to
    /// speak of a monitor that nobody agreed to. When the pen can't be lifted, all else stays, and the next tick tries again.
    /// </summary>
    private void FollowMonitor(PenRegion? now)
    {
        if (_disposed)
            return;
        NoteReading(now is not null);
        if (now is not { } edges || edges == pen.Monitor)
            return;
        EndPicturesNow(LogEvent.ScreenMonitorChanged);
        pen.Follow(edges);
    }

    /// <summary>
    /// Says once when there was no reading for a while. The pen goes on with what it has: one that is dead without a word
    /// would be worse on a PC whose Windows just doesn't answer (threat 23).
    /// </summary>
    private void NoteReading(bool isRead)
    {
        if (Monitor is null)
            return;
        if (isRead)
        {
            (_unreadSinceUs, _isUnreadSaid) = (null, false);
            return;
        }

        var nowUs = clock.NowMicros;
        // Nobody read anything during a sleep or a stall, so the time begins anew.
        if (_unreadSinceUs is null || HasMissedTicks(nowUs))
            _unreadSinceUs = nowUs;
        // As for all that the PC does: only while an iPad could draw. Otherwise the line would tell when the PC was locked.
        if (_isUnreadSaid || nowUs - _unreadSinceUs < UnreadSaidAfterUs || _active is null || IsQuiet || _withheldTurns > 0)
            return;
        _isUnreadSaid = true;
        Happened?.Invoke(LogEvent.MonitorUnread);
    }

    private void EndUnlessCovered(MonitorLook now)
    {
        if ((_agreement?.Agreed ?? _mirrorQuestion?.Agreed) is not { } agreed || agreed.Covers(now.Reach))
            return;
        if (now.ShowsAnother(agreed))
            EndPicturesNow(LogEvent.ScreenMonitorChanged);
        else
            EndUnread();
    }

    /// <summary>
    /// Nobody knows how the monitor is, so the pictures end at once. Only then the reason is looked for: a sleep or a stall,
    /// whose first tick finds no reading that is new enough, or a lock or a prompt, or else just that.
    /// </summary>
    private void EndUnread()
    {
        var agreement = _agreement;
        var isFirst = agreement?.TryEnd() == true;
        EndPicturesNow(LogEvent.ScreenTaken);
        if (!isFirst)
            return;
        // A desktop that can't be looked at may be locked (FollowDesktop).
        var why = LogEvent.ScreenLocked;
        try
        {
            why = HasMissedTicks(clock.NowMicros) ? LogEvent.ScreenSleep
                : desktop.IsOpen ? LogEvent.ScreenTaken
                : LogEvent.ScreenLocked;
        }
        finally
        {
            // While the iPad is away, what the PC does isn't said. The others are held back by SayScreenEnd.
            var isTold = why != LogEvent.ScreenTaken || (Volatile.Read(ref _active) is { } active && !IsOver(active));
            if (isTold)
                agreement!.Say(why);
            if (isTold && why == LogEvent.ScreenTaken)
                PicturesLost?.Invoke(PictureLoss.Unknown);
        }
    }
}
