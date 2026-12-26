using Umbrapen.Core.Pen;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App;

/// <summary>The parts of <see cref="Agent"/>'s wiring that can be tried without a pen, a port or a window.</summary>
internal static class AgentWiring
{
    public const string MayBeLost =
        "Umbrapen is closing, and the last change to the pen settings may be lost. "
        + "Please check them the next time you open Umbrapen.";

    public const string PenProblem = "The pen had a problem. If it doesn't draw, restart Umbrapen.";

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

#if DEBUG
    public const string NoMirroring =
        "Mirroring is off, because Windows wouldn't keep pictures out of its crash reports. The pen works.";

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
    /// <param name="penMonitor">The monitor that the pen was made for, when Umbrapen started.</param>
    public static Func<MirrorScope?> PenReach(Func<MonitorPlace?> monitor, PenRegion penMonitor) =>
        () => monitor() is { } now ? MirrorScope.Of(now, penMonitor) : null;

    /// <summary>Turns mirroring on, but not when Windows might put pictures into a crash report.</summary>
    public static void TurnOnMirroring(CrashReports answer, Action enable, Action<string> tell)
    {
        if (answer.IsHeapLeftOut)
            enable();
        else
            tell(NoMirroring);
    }
#endif

    /// <summary>
    /// The end of the agent. The wait for the last save comes after the pen is gone, and before the store, which also
    /// keeps a second copy from starting, is let go: that copy would read the old settings.
    /// </summary>
    /// <param name="releasePen">Lifts the pen and takes away everything that could move it.</param>
    /// <param name="finishSaving">Waits a bounded time; false when the last choice isn't in the file.</param>
    /// <param name="releaseStore">Lets go of the list of paired devices.</param>
    /// <param name="tell">Tells the user, without waiting for an answer.</param>
    public static void TakeApart(Action releasePen, Func<bool> finishSaving, Action releaseStore, Action<string> tell)
    {
        try
        {
            releasePen();
        }
        finally
        {
            var isSaved = false;
            try
            {
                isSaved = finishSaving();
            }
            finally
            {
                releaseStore();
                // Last, so that a notice that hangs holds nothing up.
                if (!isSaved)
                    tell(MayBeLost);
            }
        }
    }
}
