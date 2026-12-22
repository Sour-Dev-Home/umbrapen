using System.Runtime.InteropServices;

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

    // [NEEDS VERIFICATION] That the box stays once the program has ended, and what a sign-out does to it. No test
    // calls this, because it opens a real window.
    public static void Show(string text) =>
        // Nothing is left to do when Windows refuses: the program is ending.
        _ = WTSSendMessage(
            0, CurrentSession, Title, Bytes(Title), text, Bytes(text), OkWithWarning, NoTimeout, out _, wait: false);

    private static uint Bytes(string text) => (uint)(text.Length * sizeof(char));

    [LibraryImport("wtsapi32.dll", EntryPoint = "WTSSendMessageW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSSendMessage(
        nint server, uint session, string title, uint titleBytes, string message, uint messageBytes, uint style,
        uint timeoutSeconds, out uint response, [MarshalAs(UnmanagedType.Bool)] bool wait);
}
