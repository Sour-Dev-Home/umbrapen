using System.Runtime.InteropServices;
using System.Windows.Interop;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>
/// The thread for the messages about the shortcut, a lock and a sleep. The windows made here are never shown, and the
/// messages are posted to them alone: nothing is locked, and no key is pressed.
/// </summary>
public sealed partial class MessageThreadTests
{
    private const int Lock = 0x7; // WTS_SESSION_LOCK
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    [Fact]
    public void A_lock_reaches_the_server_while_the_thread_that_made_the_receiver_waits()
    {
        var world = new World();
        Assert.True(world.TryAdd(new byte[16], new byte[32], "iPad"));
        using var server = new SessionServer(world, world, world, world, world);
        using var lifted = new ManualResetEventSlim();
        using var messages = new MessageThread(CrashTests.NoCrash());
        var receiver = messages.Run(() =>
        {
            var made = new HwndSource(new HwndSourceParameters("Umbrapen test", 0, 0) { WindowStyle = 0 });
            made.AddHook((nint _, int message, nint kind, nint _, ref bool _) =>
            {
                DesktopWatch.Pass(message, kind, server, _ => { });
                if (message == DesktopWatch.SessionChange)
                    lifted.Set();
                return 0;
            });
            return made;
        });

        Assert.True(PostMessage(messages.Run(() => receiver.Handle), DesktopWatch.SessionChange, Lock, 0));

        // This thread handles no message while it waits here, as the window's own wouldn't.
        Assert.True(lifted.Wait(Patience, TestContext.Current.CancellationToken));
        Assert.Equal(1, world.Interruptions);
        messages.Run(receiver.Dispose);
    }

    [Fact]
    public void It_runs_what_it_is_given_on_a_thread_of_its_own()
    {
        using var messages = new MessageThread(CrashTests.NoCrash());

        var first = messages.Run(() => Environment.CurrentManagedThreadId);

        Assert.NotEqual(Environment.CurrentManagedThreadId, first);
        Assert.Equal(first, messages.Run(() => Environment.CurrentManagedThreadId));
        Assert.Throws<InvalidOperationException>(() => messages.Run(() => throw new InvalidOperationException()));
    }

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(nint window, uint message, nint kind, nint more);
}
