using System.Diagnostics;
using Umbrapen.Platform;

namespace Umbrapen.App;

internal static class Program
{
    // Here and not in App: WPF starts an application by itself as soon as its thread handles messages, even in a test
    // that only wants the theme.
    [STAThread]
    private static int Main(string[] arguments) =>
        // Before anything else: from the first moment on, a crash report leaves the memory out.
        Run(CrashReports.LeaveOutHeap(), arguments);

    private static int Run(CrashReports crashReports, string[] arguments)
    {
        App? app = null;
        OwnFolder? folder = null;
        var after = AfterProblem.From(arguments);
        // Before anything else, so that an error before the first window counts too.
        var crash = new CrashHandler(
            after is null ? OfTheAgent(() => app, () => folder) : OfTheMessage(after.IsPenUp, () => folder));
        crash.WatchProcess();

        // Once, and before anything is written: whatever writes is given this folder.
        var own = OwnFolder.Read();
        folder = after is null ? own : OwnFolder.OfCrashed(own, after.Family);

        app = new App();
        app.InitializeComponent();
        app.Startup += (_, _) => Begin(
            Environment.IsPrivilegedProcess, folder, after, app.Refuse, app.RefuseWithoutFolder,
            problem => app.ShowCrash(problem, own, folder), known => app.StartAgent(known, crash, crashReports));
        return app.Run();
    }

    /// <summary>
    /// Does one of the four. An administrator's copy does none of the others, whatever it was asked. The message needs no
    /// folder: without one it only can't show the log.
    /// </summary>
    internal static void Begin(
        bool isPrivileged, OwnFolder? folder, AfterProblem? after, Action refuse, Action refuseWithoutFolder,
        Action<AfterProblem> showMessage, Action<OwnFolder> startAgent)
    {
        if (isPrivileged)
            refuse();
        else if (after is not null)
            showMessage(after);
        else if (folder is null)
            refuseWithoutFolder();
        else
            startAgent(folder);
    }

    // Not Environment.Exit, which runs code of this program that may hang. Windows closes the files, the port and the
    // pen's device [NEEDS VERIFICATION: that this ends a contact that no lift ended], and makes no crash report.
    internal static void Kill() => Process.GetCurrentProcess().Kill();

    private static CrashSteps OfTheAgent(Func<App?> app, Func<OwnFolder?> folder) => new()
    {
        Lift = () => app()?.LiftPen(),
        LiftAlone = () => app()?.LiftPenAlone(),
        Clear = () => app()?.ClearScreen(),
        Record = what => App.Record(app()?.Events, folder(), what),
        Show = isPenUp => CrashMessage.Show(isPenUp, folder()),
        ShowPlainly = ShowPlainly,
        End = Kill,
    };

    // A crash of the message itself: only the plain box is left, and nothing starts again by itself.
    private static CrashSteps OfTheMessage(bool isPenUp, Func<OwnFolder?> folder) => new()
    {
        Lift = () => { },
        LiftAlone = () => { },
        Clear = () => { },
        Record = what => App.Record(null, folder(), what),
        Show = null,
        ShowPlainly = _ => ShowPlainly(isPenUp),
        End = Kill,
    };

    private static void ShowPlainly(bool isPenUp) => ExitNotice.Show(CrashMessage.PlainText(isPenUp));
}
