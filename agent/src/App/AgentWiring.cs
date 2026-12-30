using Umbrapen.Core.Pen;
using Umbrapen.Platform;
using Umbrapen.Platform.Capture;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App;

/// <summary>The parts of <see cref="Agent"/>'s wiring that can be tried without a pen, a port or a window.</summary>
internal static class AgentWiring
{
    public const string PenProblem = "The pen had a problem. If it doesn't draw, restart Umbrapen.";

    /// <summary>
    /// Lets the server's ticks follow the main monitor (ADR 0014, "The view"), and starts the look at it.
    /// </summary>
    /// <param name="server">Before its first tick.</param>
    /// <param name="monitor">Not started yet. The caller disposes it.</param>
    public static void FollowTheMonitor(SessionServer server, MonitorWatch monitor)
    {
        server.Monitor = penMonitor => MonitorLook.Of(monitor.Newest, penMonitor);
        monitor.Start();
    }

    /// <summary>Lets go of the pen after a crash: the session ends, and then the pen's device goes, whatever it did.</summary>
    public static void LetGo(SessionServer server, PenInput pen)
    {
        try
        {
            server.Dispose();
        }
        finally
        {
            pen.LetGo();
        }
    }

    /// <summary>Shows a notice from the window's thread, later: the window may not be there yet.</summary>
    public static Action<string> Notices(Action<Action> post, Func<WindowModel> window) =>
        notice => post(() => window().Report(notice));

    /// <summary>What the start of Umbrapen does for an iPad that is already paired (ADR 0018).</summary>
    public static void WaitFromTheStart(SessionServer server, Connection connection)
    {
        // First, so that a start that took over a second doesn't count as a sleep, which would end the wait.
        server.Tick();
        connection.StartWaitingSoon();
    }

    /// <summary>
    /// What the pause shortcut does, on the thread for messages: ends the pictures there, also when that means nothing
    /// more than "resume", and leaves the rest to the window's thread, which may be waiting for something.
    /// </summary>
    /// <param name="endPictures">Must not wait.</param>
    /// <param name="post">Runs an action on the window's thread later.</param>
    /// <param name="toggle">Pauses or resumes.</param>
    public static Action PauseKey(Action endPictures, Action<Action> post, Action toggle) => () =>
    {
        endPictures();
        post(toggle);
    };

    /// <summary>
    /// Where lost strokes go for the event log: nowhere while one that ends only when the PC wakes would tell when that
    /// was.
    /// </summary>
    public static Action<StrokeLoss, LostPart> LostStrokes(SessionServer server, Action<StrokeLoss, LostPart> add) =>
        (loss, part) =>
        {
            if (!server.IsQuiet)
                add(loss, part);
        };

    public const string NoMirroring =
        "Mirroring is off, because Windows wouldn't keep pictures out of its crash reports. The pen works.";

    /// <summary>
    /// Offers to show the real screen. A release does so at every start, whatever its start options say: nothing is
    /// captured before somebody at the PC has said yes. The only place that makes pictures of a monitor
    /// (<c>NobodyCapturesTests</c>).
    /// </summary>
    /// <param name="answer">Whether crash reports leave the memory out. Without that, no mirroring.</param>
    /// <param name="server">Asks and offers.</param>
    /// <param name="open">
    /// Opens the agreed monitor. Handed in, so that no test gets the real one by calling this: only <see cref="Agent"/> has it.
    /// </param>
    /// <param name="view">What the iPad covers now, or null when nobody knows. It must not wait.</param>
    /// <param name="penMonitor">The monitor that the pen has now. It must not wait.</param>
    /// <param name="post">Runs an action on the window's thread later.</param>
    /// <param name="window">The window, which may not be there yet.</param>
    public static void OfferTheScreen(
        CrashReports answer, SessionServer server, Func<MonitorPlace, IDesktopFrames?> open, Func<PenView?> view,
        Func<PenRegion> penMonitor, Action<Action> post, Func<WindowModel> window) =>
        TurnOnMirroring(
            answer, server, agreed => new ScreenPictures(agreed, open, view), PenReach(MainMonitor.Read, penMonitor), post,
            window);

    /// <summary>
    /// Turns mirroring on, with its sign, the pen's reach and the reports of what ends it, but not when Windows might put
    /// pictures into a crash report. The only call of <see cref="SessionServer.EnableMirroring"/>.
    /// </summary>
    /// <param name="answer">Whether crash reports leave the memory out.</param>
    /// <param name="server">Asks and offers.</param>
    /// <param name="pictures">Makes a source for the agreed monitor, on the thread that sends the pictures.</param>
    /// <param name="look">Looks at the monitor that the pen can reach now. From any thread.</param>
    /// <param name="post">Runs an action on the window's thread later.</param>
    /// <param name="window">The window, which may not be there yet.</param>
    public static void TurnOnMirroring<TSource>(
        CrashReports answer, SessionServer server, Func<MirrorScope, TSource> pictures, Func<MonitorLook> look,
        Action<Action> post, Func<WindowModel> window)
        where TSource : class, INamedPictureSource
    {
        var tell = Notices(post, window);
        if (!answer.IsHeapLeftOut)
        {
            tell(NoMirroring);
            return;
        }

        // 1 ms turns: a picture is due every 16.7 ms.
        server.EnableMirroring(
            pictures, look, () => window().SignSaysSeen(post), MirrorFailures(tell), () => new WaitableTimer(1),
            MirrorLosses(tell), hasShown => post(() => window().MonitorEndedPictures(hasShown)));
    }

    /// <summary>
    /// A notice for a failure of mirroring, which leaves the pen working: apart from the one report of the pen's own.
    /// </summary>
    public static Action<Exception> MirrorFailures(Action<string> tell) => _ => tell(
        "Mirroring stopped because of a problem. The pen still works. To try again, choose it here again.");

    /// <summary>A notice for a source of pictures that lost its access to the screen.</summary>
    public static Action<PictureLoss> MirrorLosses(Action<string> tell) => loss => tell(
        $"Mirroring stopped, because {Cause(loss)}. The pen still works. To try again, choose it here again.");

    private static string Cause(PictureLoss loss) => loss switch
    {
        PictureLoss.ModeChanged => "the screen's resolution or mode changed",
        PictureLoss.FullScreenProgram => "a program took over the whole screen",
        PictureLoss.AdministratorPrompt => "Windows asked for an administrator's permission",
        PictureLoss.NotStarted => "Windows didn't let Umbrapen read the main monitor",
        _ => "Windows took the picture away without saying why",
    };

    /// <summary>
    /// What the pen can reach now, for mirroring's agreement (ADR 0016): the whole of its monitor, or null when that
    /// can't be shown. Any thread may ask.
    /// </summary>
    /// <param name="monitor">The main monitor as Windows has it now, or null when it doesn't say.</param>
    /// <param name="penMonitor">
    /// The monitor that the pen has now. Until it has followed a change, nothing can be shown.
    /// </param>
    public static Func<MonitorLook> PenReach(Func<MonitorPlace?> monitor, Func<PenRegion> penMonitor) =>
        () => MonitorLook.Of(monitor(), penMonitor());

    /// <summary>
    /// The end of the agent. The store, which also keeps a second copy from starting, is let go last and whatever happens
    /// to the pen: that copy would make a pen of its own.
    /// </summary>
    /// <param name="releasePen">Lifts the pen and takes away everything that could move it.</param>
    /// <param name="releaseStore">Lets go of the list of paired devices.</param>
    public static void TakeApart(Action releasePen, Action releaseStore)
    {
        try
        {
            releasePen();
        }
        finally
        {
            releaseStore();
        }
    }
}
