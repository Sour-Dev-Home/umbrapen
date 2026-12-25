using System.Runtime.InteropServices;
using System.Windows;

namespace Umbrapen.App;

/// <summary>
/// A message box that Windows shows for us, so that the program ends without waiting for the answer
/// (docs/raw-sources/windows-wtssendmessage.md).
/// </summary>
internal static partial class ExitNotice
{
    private const string Title = "Umbrapen";
    private const uint CurrentSession = uint.MaxValue; // WTS_CURRENT_SESSION, wtsapi32.h
    private const uint OkWithWarning = 0x30; // MB_OK | MB_ICONWARNING, winuser.h
    private const uint NoTimeout = 0;

    /// <summary>Time to read our own box. It closes with the program, and the program can't wait for ever.</summary>
    internal static readonly TimeSpan BoxLimit = TimeSpan.FromSeconds(15);

    /// <summary>Shows it, and waits only when Windows refuses. No test calls this, because it opens a real window.</summary>
    public static void Show(string text) => Show(text, TryTellWindows, ShowBox, BoxLimit);

    /// <param name="text">The text.</param>
    /// <param name="tryTell">Has Windows show it. False when Windows refuses.</param>
    /// <param name="showBox">Shows it in a box of our own, until the user answers.</param>
    /// <param name="limit">How long to wait for that answer.</param>
    internal static void Show(string text, Func<string, bool> tryTell, Action<string> showBox, TimeSpan limit)
    {
        if (!tryTell(text))
            Bounded.TryRun(() => showBox(text), limit);
    }

    // [NEEDS VERIFICATION] That the box stays once the program has ended, and what a sign-out does to it.
    private static bool TryTellWindows(string text) => WTSSendMessage(
        0, CurrentSession, Title, Bytes(Title), text, Bytes(text), OkWithWarning, NoTimeout, out _, wait: false);

    private static void ShowBox(string text) =>
        MessageBox.Show(text, Title, MessageBoxButton.OK, MessageBoxImage.Warning);

    private static uint Bytes(string text) => (uint)(text.Length * sizeof(char));

    [LibraryImport("wtsapi32.dll", EntryPoint = "WTSSendMessageW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSSendMessage(
        nint server, uint session, string title, uint titleBytes, string message, uint messageBytes, uint style,
        uint timeoutSeconds, out uint response, [MarshalAs(UnmanagedType.Bool)] bool wait);
}
