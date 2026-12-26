using System.Runtime.InteropServices;
using System.Windows.Interop;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App;

/// <summary>
/// Tells the server at once when Windows locks, switches the user or goes to sleep. A message can be missed or wait for
/// the window's thread; the server's own look at the desktop, at every tick, then finds a lock.
/// </summary>
internal sealed partial class DesktopWatch : IDisposable
{
    internal const int SessionChange = 0x02B1; // WM_WTSSESSION_CHANGE, winuser.h
    internal const int Unlock = 0x8; // WTS_SESSION_UNLOCK, winuser.h
    internal const int PowerChange = 0x0218; // WM_POWERBROADCAST, winuser.h
    internal const int Suspend = 0x4; // PBT_APMSUSPEND, winuser.h
    internal const int ResumeAutomatic = 0x12; // PBT_APMRESUMEAUTOMATIC, winuser.h
    private const uint ThisSessionOnly = 0; // NOTIFY_FOR_THIS_SESSION, wtsapi32.h
    private const uint ToWindow = 0; // DEVICE_NOTIFY_WINDOW_HANDLE, winuser.h
    private const int Popup = unchecked((int)0x8000_0000); // WS_POPUP, winuser.h, without WS_VISIBLE

    // Without its message, a lock is still found at the next tick, but a sleep only by the ticks missed, after waking.
    private const string NoLockMessage =
        "Windows won't tell Umbrapen when the PC locks. Umbrapen still checks by itself, but may notice a little later.";
    private const string NoSleepMessage =
        "Windows won't tell Umbrapen when the PC sleeps. Umbrapen only notices that after the PC wakes up.";
    private const string NoMessages =
        "Windows won't tell Umbrapen when the PC locks or sleeps. Umbrapen still notices a lock by itself, maybe a "
        + "little later, but a sleep only after the PC wakes up.";

    private readonly HwndSource _receiver;
    private readonly nint _power;

    /// <param name="server">Who stops the pen.</param>
    /// <param name="onError">Told about an error, because one here must not end the app.</param>
    /// <param name="onRefused">Told once when Windows refuses to send either kind of message.</param>
    public DesktopWatch(SessionServer server, Action<Exception> onError, Action<string> onRefused)
    {
        // Never shown. Not a message-only window: those get no broadcasts.
        _receiver = new HwndSource(new HwndSourceParameters("Umbrapen desktop watch", 0, 0) { WindowStyle = Popup });
        _receiver.AddHook((nint _, int message, nint kind, nint _, ref bool _) =>
        {
            Pass(message, kind, server, onError);
            return 0;
        });
        _power = Register(
            () => WTSRegisterSessionNotification(_receiver.Handle, ThisSessionOnly),
            () => RegisterSuspendResumeNotification(_receiver.Handle, ToWindow),
            onRefused);
    }

    /// <summary>
    /// Asks Windows for both kinds of message and says once when it refuses. The app goes on: the server's ticks remain.
    /// </summary>
    /// <returns>The power registration, or 0.</returns>
    internal static nint Register(Func<bool> session, Func<nint> power, Action<string> refused)
    {
        var sessions = session();
        var registration = power();
        if (!sessions || registration == 0)
            refused(sessions ? NoSleepMessage : registration != 0 ? NoLockMessage : NoMessages);
        return registration;
    }

    public void Dispose()
    {
        _ = WTSUnRegisterSessionNotification(_receiver.Handle);
        if (_power != 0)
            _ = UnregisterSuspendResumeNotification(_power);
        _receiver.Dispose();
    }

    /// <summary>Passes on what one message says. Every change of the session counts, also one that is new to us.</summary>
    internal static void Pass(int message, nint kind, SessionServer server, Action<Exception> onError)
    {
        try
        {
            if (message == SessionChange && kind == Unlock)
                server.Unlocked();
            else if (message == SessionChange)
                server.SessionChanged();
            else if (message == PowerChange && kind == Suspend)
                server.Suspending();
            else if (message == PowerChange && kind == ResumeAutomatic)
                server.Resumed();
        }
#pragma warning disable CA1031 // Whatever the pen threw, the server lets nothing in, and the watchdog tries the lift again.
        catch (Exception error)
#pragma warning restore CA1031
        {
            onError(error);
        }
    }

    [LibraryImport("wtsapi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSRegisterSessionNotification(nint window, uint flags);

    [LibraryImport("wtsapi32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSUnRegisterSessionNotification(nint window);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint RegisterSuspendResumeNotification(nint recipient, uint flags);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterSuspendResumeNotification(nint registration);
}
