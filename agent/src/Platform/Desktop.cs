using System.Runtime.InteropServices;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Platform;

/// <summary>
/// Asks Windows whether this program's desktop is unlocked and takes the input
/// (raw-sources/ms-session-lock-and-suspend.md). Two questions, because no page says that a lock changes the desktop,
/// and an administrator prompt changes the desktop without a lock.
/// </summary>
public sealed class Desktop : IDesktop
{
    private readonly Func<(int State, int Flags)?> _readSession;
    private readonly Func<bool> _takesInput;

    public Desktop()
        : this(ReadSession, TakesInput)
    {
    }

    /// <param name="readSession">The session's connection state and lock flags, or null when Windows didn't say.</param>
    /// <param name="takesInput">Whether this program's desktop is the one that receives input.</param>
    internal Desktop(Func<(int State, int Flags)?> readSession, Func<bool> takesInput) =>
        (_readSession, _takesInput) = (readSession, takesInput);

    // A list of what is open, so that a state that nobody thought of is closed.
    bool IDesktop.IsOpen =>
        _readSession() is (NativeMethods.SessionActive, NativeMethods.SessionUnlocked) && _takesInput();

    private static (int State, int Flags)? ReadSession()
    {
        if (!NativeMethods.QuerySession(0, NativeMethods.ThisSession, NativeMethods.SessionInfoEx, out var info, out var bytes))
            return null;
        try
        {
            if (bytes < Marshal.SizeOf<NativeMethods.SessionInfo>())
                return null;
            var read = Marshal.PtrToStructure<NativeMethods.SessionInfo>(info);
            return read.Level == 1 ? (read.State, read.Flags) : null;
        }
        finally
        {
            NativeMethods.FreeSession(info);
        }
    }

    private static bool TakesInput() =>
        NativeMethods.GetDesktopInfo(
            NativeMethods.GetThreadDesktop(NativeMethods.GetCurrentThreadId()),
            NativeMethods.DesktopTakesInput,
            out var takesInput,
            sizeof(int),
            out _)
        && takesInput != 0;
}
