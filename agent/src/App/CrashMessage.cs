using System.ComponentModel;
using System.Diagnostics;
using Umbrapen.Platform;

namespace Umbrapen.App;

/// <summary>The message after a crash: its words, and the start of the copy that shows it.</summary>
internal static class CrashMessage
{
    public const string Title = "Umbrapen had a problem and had to close.";
    public const string OnlyUmbrapen = "Only Umbrapen closed. Your other programs are still running.";

    /// <summary>When the pen wasn't let go, or not in time. The end of the program usually does it then.</summary>
    public const string PenMayBeDown =
        "The pen may still be pressed down. If your PC goes on drawing or clicking by itself, restart it.";

    public const string NotStarted = "Windows couldn't start Umbrapen. Please open it yourself.";
    public const string StillClosing = "Umbrapen is still closing. Wait a moment, then try again.";

    /// <summary>Everything in one text, for a plain Windows box.</summary>
    public static string PlainText(bool isPenUp) =>
        $"{Title} {OnlyUmbrapen}" + (isPenUp ? "" : $"\n\n{PenMayBeDown}") + "\n\nTo use Umbrapen again, open it again.";

    /// <summary>Starts a copy that shows the message. It throws without a folder, and then only the plain box is left.</summary>
    /// <param name="isPenUp">Whether the pen was let go.</param>
    /// <param name="folder">This copy's folder, or null while nobody knows it.</param>
    public static void Show(bool isPenUp, OwnFolder? folder) => StartUmbrapen(Options(
        isPenUp, EndingProcess.Current(), folder ?? throw new InvalidOperationException("There is no folder.")));

    /// <summary>Which process that copy has to wait for, and whose event log it shows.</summary>
    internal static string[] Options(bool isPenUp, EndingProcess crashed, OwnFolder folder) =>
        new AfterProblem(isPenUp, crashed, folder.Family).Arguments();

    /// <summary>Starts Umbrapen as usual, or throws <see cref="Win32Exception"/>.</summary>
    /// <param name="own">The folder of the copy that shows the message.</param>
    /// <param name="crashed">The folder of the one that crashed.</param>
    public static void StartAgain(OwnFolder? own, OwnFolder? crashed) => StartAgain(own, crashed, () => StartUmbrapen());

    /// <param name="own">The folder of the copy that shows the message.</param>
    /// <param name="crashed">The folder of the one that crashed.</param>
    /// <param name="start">Starts it.</param>
    internal static void StartAgain(OwnFolder? own, OwnFolder? crashed, Action start)
    {
        // Outside the package, where Windows may have started this copy, a new one would be an ordinary copy, with other
        // files and no pairings. The person opens it from the Start menu instead.
        if (own is null || own != crashed)
            throw new Win32Exception(OwnFolder.NoPackage);
        start();
    }

    // The program's own file, and never through the shell.
    private static void StartUmbrapen(params string[] arguments) => Process.Start(
        new ProcessStartInfo(
            Environment.ProcessPath ?? throw new InvalidOperationException("The program's file is unknown."), arguments)
        {
            UseShellExecute = false,
        })?.Dispose();
}
