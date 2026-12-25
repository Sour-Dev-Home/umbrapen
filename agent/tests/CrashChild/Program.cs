using System.Reflection;
using System.Windows.Threading;
using Umbrapen.App;

namespace Umbrapen.CrashChild;

/// <summary>
/// Crashes where it is told to, with the real handler and the real end, and writes the steps instead of doing them. It
/// has no window, pen, port or file, and it makes no <see cref="App.App"/>.
/// </summary>
internal static class Program
{
    private const string Secret = "secret detail";

    [STAThread]
    private static void Main(string[] arguments)
    {
        if (arguments is ["wait"])
        {
            // Until the test ends it, or is gone itself.
            _ = Console.In.Read();
            return;
        }

        new CrashHandler(new CrashSteps
        {
            Lift = () => Console.WriteLine("lift"),
            LiftAlone = () => Console.WriteLine("lift alone"),
            Clear = () => Console.WriteLine("clear"),
            Record = what => Console.WriteLine($"record {what}"),
            Show = isPenUp => Console.WriteLine($"show {isPenUp}"),
            ShowPlainly = isPenUp => Console.WriteLine($"plain {isPenUp}"),
            End = App.Program.Kill,
        }).WatchProcess();

        switch (arguments)
        {
            case ["thread"]:
                var thread = new Thread(Fail);
                thread.Start();
                thread.Join();
                break;
            case ["pool"]:
                ThreadPool.QueueUserWorkItem(_ => Fail());
                Thread.Sleep(Timeout.Infinite);
                break;
            case ["window"]:
                Dispatcher.CurrentDispatcher.BeginInvoke(Fail);
                Dispatcher.Run();
                break;
            case ["tray"] when HasFormsHandler():
                System.Windows.Forms.Application.OnThreadException(new InvalidOperationException(Secret));
                break;
            default:
                break;
        }

        Console.WriteLine("went on");
    }

    private static void Fail() => throw new InvalidOperationException(Secret);

    // Without a handler Windows Forms would open its window with the stack trace on the desktop, so this looks first.
    private static bool HasFormsHandler()
    {
        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        var type = typeof(System.Windows.Forms.Application).GetNestedType("ThreadContext", Hidden);
        var context = type?.GetMethod("FromCurrent", Hidden)?.Invoke(null, null);
        return type?.GetField("_threadExceptionHandler", Hidden)?.GetValue(context) is not null;
    }
}
