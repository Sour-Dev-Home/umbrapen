using System.Diagnostics;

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

    /// <summary>Starts a copy that shows the message, and tells it which process it has to wait for.</summary>
    public static void Show(bool isPenUp) =>
        StartUmbrapen(new AfterProblem(isPenUp, EndingProcess.Current()).Arguments());

    /// <summary>Starts Umbrapen as usual.</summary>
    public static void StartAgain() => StartUmbrapen();

    // The program's own file, and never through the shell.
    private static void StartUmbrapen(params string[] arguments) => Process.Start(
        new ProcessStartInfo(
            Environment.ProcessPath ?? throw new InvalidOperationException("The program's file is unknown."), arguments)
        {
            UseShellExecute = false,
        })?.Dispose();
}
