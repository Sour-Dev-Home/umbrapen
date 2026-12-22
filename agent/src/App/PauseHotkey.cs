using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace Umbrapen.App;

/// <summary>Ctrl+Alt+P pauses and resumes the pen from any program.</summary>
internal sealed partial class PauseHotkey : IDisposable
{
    private const int Id = 1;
    private const int HotkeyMessage = 0x0312; // WM_HOTKEY, winuser.h
    private const uint CtrlAltNoRepeat = 0x4003; // MOD_ALT | MOD_CONTROL | MOD_NOREPEAT, winuser.h
    private static readonly nint MessageOnly = -3; // HWND_MESSAGE, winuser.h

    private readonly HwndSource _receiver;

    public PauseHotkey(Action pressed)
    {
        _receiver = new HwndSource(new HwndSourceParameters("Umbrapen hotkey") { ParentWindow = MessageOnly });
        _receiver.AddHook((nint _, int message, nint _, nint _, ref bool handled) =>
        {
            if (message == HotkeyMessage)
            {
                handled = true;
                pressed();
            }

            return 0;
        });
        IsRegistered = RegisterHotKey(
            _receiver.Handle, Id, CtrlAltNoRepeat, (uint)KeyInterop.VirtualKeyFromKey(Key.P));
    }

    /// <summary>False when another program already uses the shortcut.</summary>
    public bool IsRegistered { get; }

    public void Dispose()
    {
        if (IsRegistered)
            _ = UnregisterHotKey(_receiver.Handle, Id);
        _receiver.Dispose();
    }

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint window, int id);
}
