#if DEBUG
using System.Windows.Threading;

namespace Umbrapen.App;

/// <summary>
/// WPF gives every thread on which it makes a picture a dispatcher with a hidden window, and keeps both after the
/// thread's end: 7 handles for each picture connection, as MirrorLeakTests measured.
/// </summary>
internal static class WpfThread
{
    /// <summary>
    /// Lets go of that. Only as the last thing on a thread: a picture that is made there afterwards leaves as much
    /// behind again. Never on the window's thread, which it would end.
    /// </summary>
    public static void End() => Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown();
}
#endif
