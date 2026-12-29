using System.IO;
using System.Reflection;
using System.Windows.Threading;
using Umbrapen.App;

namespace Umbrapen.CrashChild;

/// <summary>
/// Crashes where it is told to, with the real handler and the real end, and writes the steps instead of doing them. It
/// has no window, pen or port, and it makes no <see cref="App.App"/>. With "picture" and a folder it writes the real entry
/// into the event log there, and then the report that the message after a crash offers. It has no other file.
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

        // Read before the crash: a picture is in memory then too.
        var picture = arguments is ["picture", _] ? Console.In.ReadLine() : null;
        var log = arguments is ["picture", var folder]
            ? new CrashLog(Path.Combine(folder, EventLog.FileName), TimeProvider.System)
            : null;
        new CrashHandler(new CrashSteps
        {
            Lift = () => Console.WriteLine("lift"),
            LiftAlone = () => Console.WriteLine("lift alone"),
            Clear = () => Console.WriteLine("clear"),
            Record = what =>
            {
                log?.Add(what);
                Console.WriteLine($"record {what}");
            },
            Show = isPenUp =>
            {
                Console.WriteLine($"show {isPenUp}");
                if (log is not null)
                    Console.WriteLine(Report(log));
            },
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
            case ["picture", _]:
                // As a fault in making a picture would, if its text held one.
                var error = new InvalidOperationException(picture, new FormatException(picture));
                error.Data["picture"] = picture;
                var pictures = new Thread(() => throw error);
                pictures.Start();
                pictures.Join();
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

    // As App.ShowCrash gives it to the message's window.
    private static string Report(CrashLog log)
    {
        var report = new ReportModel(
            log.Read, log.TryDelete, () => [new MonitorSize(1920, 1080, 100)], _ => { }, () => "", TimeProvider.System,
            refused: null);
        report.Read();
        return report.Text;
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
