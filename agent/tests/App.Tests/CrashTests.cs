using System.ComponentModel;
using System.IO;
using System.Windows.Threading;
using Umbrapen.Core;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>
/// What happens after an error that nobody caught. The steps are made up: no process ends, no program starts and no
/// window opens. The errors are caught here and given to the handler, as .NET would give them.
/// </summary>
public sealed class CrashTests : IDisposable
{
    private const string Secret = "secret detail";
    private const string Family = "UmbrapenTestOnly_0123456789abc";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private static readonly byte[] KeyId = new byte[16];

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"umbrapen-test-{Guid.NewGuid():N}");
    private readonly TestTime _time = new();
    private readonly List<string> _done = [];
    private readonly EventLog _log;
    private Action _lift = () => { };
    private Action _liftAlone = () => { };
    private Action _clear = () => { };
    private Action _show = () => { };
    private Action _record = () => { };

    public CrashTests() => _log = new EventLog(LogPath, _time, Patience);

    private string LogPath => Path.Combine(_folder, "events.log");

    public void Dispose()
    {
        _log.Dispose();
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Theory]
    [InlineData("window", LogEvent.CrashedWindow)]
    [InlineData("thread", LogEvent.CrashedOther)]
    [InlineData("timer", LogEvent.CrashedOther)]
    [InlineData("pool", LogEvent.CrashedOther)]
    [InlineData("messages", LogEvent.CrashedOther)]
    public void An_error_on_any_thread_lifts_the_pen_first_then_writes_one_entry_and_shows_the_message(
        string where, LogEvent entry)
    {
        var crash = Handler();

        ThrowOn(where, crash);

        Assert.Equal(["lift", "clear", "record", "show True", "end"], _done);
        Assert.Equal([entry], _log.Read()!.Select(line => line.What));
        Assert.DoesNotContain(Secret, File.ReadAllText(LogPath), StringComparison.Ordinal);
    }

    [Fact]
    public void The_pen_is_let_go_in_the_middle_of_a_stroke_although_the_thread_that_failed_holds_the_lock()
    {
        var world = new World();
        var events = new List<string>();
        Assert.True(world.TryAdd(KeyId, new byte[32], "iPad"));
        var sink = new SinkThatFails(events);
        var pen = new PenInput(sink, new PenRegion(0, 0, 1920, 1080), world);
        using var server = new SessionServer(world, pen, world, world, world);
        using var client = new TestClient(KeyId, new byte[32]);
        world.Activate(server, client);
        client.Send(server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, default, 1024, 768));
        for (var i = 0; i < 20; i++)
            server.Tick();
        _lift = () => AgentWiring.LetGo(server, pen);
        _show = () => events.Add("message");
        var crash = Handler();
        // .NET runs the handler before any "finally", so the locks of the server and the pen are still held then.
        sink.WhileDown = () => crash.Handle(new InvalidOperationException(Secret), isWindow: false);

        client.Send(server, _ => world.PenFrame(10, PenPhase.Down));

        Assert.Equal(["down", "up", "message"], events);
        Assert.Contains("show True", _done);
        // Nothing can put it down again.
        client.Send(server, _ => world.PenFrame(12, PenPhase.Down));
        Assert.DoesNotContain("down", events.Skip(1));
    }

    /// <summary>Another thread holds the server's lock and never gives it back, so the lift waits for it.</summary>
    [Fact]
    public void The_pen_is_let_go_although_another_thread_holds_the_servers_lock()
    {
        var world = new World();
        var events = new List<string>();
        Assert.True(world.TryAdd(KeyId, new byte[32], "iPad"));
        var pen = new PenInput(new SinkThatFails(events), new PenRegion(0, 0, 1920, 1080), world);
        var cancel = TestContext.Current.CancellationToken;
        using var holds = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var server = new SessionServer(world, pen, world, world, world);
        using var client = new TestClient(KeyId, new byte[32]);
        world.Activate(server, client);
        client.Send(server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, default, 1024, 768));
        for (var i = 0; i < 20; i++)
            server.Tick();
        client.Send(server, _ => world.PenFrame(10, PenPhase.Down));
        // Told under the server's lock, before the pause lifts the pen.
        server.Happened = _ =>
        {
            holds.Set();
            release.Wait(cancel);
        };
        var other = new Thread(server.Pause) { IsBackground = true };
        other.Start();
        Assert.True(holds.Wait(Patience, cancel));
        _lift = () => AgentWiring.LetGo(server, pen);
        _liftAlone = pen.LetGo;
        _show = () => events.Add("message");
        // The first lift hangs until its limit, so not longer than needed for the second one.
        var crash = Handler(end: release.Set, patience: 3);

        Run(() => crash.Handle(new InvalidOperationException(Secret), isWindow: false));

        Assert.True(other.Join(Patience));
        Assert.Equal(["down", "up", "message"], events);
        Assert.Contains("show True", _done);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_pen_that_may_still_be_down_is_said_with_what_to_do(bool hangs)
    {
        using var release = new ManualResetEventSlim();
        _lift = () =>
        {
            if (!hangs)
                throw new Win32Exception(5, Secret);
            release.Wait();
        };
        // Then it holds the pen's lock too.
        _liftAlone = release.Wait;
        // Both hang until their limits.
        var crash = Handler(end: release.Set, patience: 1);

        Run(() => crash.Handle(new InvalidOperationException(Secret), isWindow: false));

        Assert.Equal(hangs, _done.Contains("lift alone"));
        Assert.Contains("show False", _done);
        Assert.Equal("end", _done.Last(step => step != "clear"));
    }

    [Fact]
    public void Steps_that_fail_keep_none_of_the_others_back_and_the_plain_box_comes_instead()
    {
        _clear = _record = _show = () => throw new IOException(Secret);
        var crash = Handler();

        ThrowOn("thread", crash);

        Assert.Equal(["lift", "clear", "record", "show True", "plain True", "end"], _done);
    }

    [Fact]
    public void A_crash_of_the_message_itself_shows_one_plain_box_and_starts_nothing()
    {
        var crash = new CrashHandler(Steps() with { Show = null }, patience: 10);

        ThrowOn("window", crash);

        Assert.Equal(["lift", "clear", "record", "plain True", "end"], _done);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Our_own_box_comes_only_when_Windows_refuses_its_one_and_never_holds_up_the_end(bool takes, bool shown)
    {
        using var isShown = new ManualResetEventSlim();
        using var answer = new ManualResetEventSlim();

        // It returns although nobody answers.
        ExitNotice.Show(
            "text", _ => takes, _ =>
            {
                isShown.Set();
                answer.Wait(Patience);
            },
            TimeSpan.FromMilliseconds(200));

        Assert.Equal(shown, isShown.IsSet);
        answer.Set();
    }

    [Fact]
    public void Another_error_meanwhile_waits_for_the_end_and_shows_nothing_of_its_own()
    {
        CrashHandler crash = null!;
        Thread? other = null;
        _lift = () =>
        {
            // On the same thread, as when the lift handles the window's messages, and on another one.
            crash.Handle(new InvalidOperationException(Secret), isWindow: true);
            other = new Thread(() => ThrowInto(crash)) { IsBackground = true };
            other.Start();
            Assert.False(other.Join(TimeSpan.FromMilliseconds(100)));
        };
        crash = Handler();

        ThrowOn("window", crash);

        Assert.True(other!.Join(Patience));
        Assert.Equal(["lift", "clear", "record", "show True", "end"], _done);
        Assert.Single(_log.Read()!);
    }

    [Fact]
    public void An_error_in_a_call_to_the_thread_for_messages_is_its_callers()
    {
        var crash = Handler();
        using var messages = new MessageThread(crash);

        Assert.Throws<InvalidOperationException>(() => messages.Run(() => throw new InvalidOperationException(Secret)));

        Assert.Empty(_done);
    }

    [Theory]
    [InlineData("Umbrapen.Injection", "SyntheticPointerSink", LogEvent.CrashedPen)]
    [InlineData("Umbrapen.Session.Sessions", "PenInput", LogEvent.CrashedPen)]
    [InlineData("Umbrapen.Session.Sessions", "SessionServer", LogEvent.CrashedNetwork)]
    [InlineData("Umbrapen.Network", "PenSocket", LogEvent.CrashedNetwork)]
    [InlineData("Umbrapen.App", "Connection", LogEvent.CrashedNetwork)]
    [InlineData("Umbrapen.Network", "MirrorSocket", LogEvent.CrashedPicture)]
    [InlineData("Umbrapen.Platform.Capture", "ScreenCapture", LogEvent.CrashedPicture)]
    [InlineData("Umbrapen.App", "DeviceStore", LogEvent.CrashedOther)]
    public void The_place_of_an_error_is_one_of_five(string space, string name, LogEvent entry) =>
        Assert.Equal(entry, CrashPlace.Of(space, name));

    [Fact]
    public void The_place_comes_from_our_own_innermost_class()
    {
        // Thrown by .NET, inside a call of the pen's.
        var error = Record.Exception(() => new PenRegion(0, 0, 0, 0));

        Assert.Equal(LogEvent.CrashedPen, CrashPlace.Of(error, isWindow: false));
        Assert.Equal(LogEvent.CrashedPen, CrashPlace.Of(new AggregateException(error!), isWindow: false));
        Assert.Equal(LogEvent.CrashedOther, CrashPlace.Of(null, isWindow: false));
    }

    [Fact]
    public void Without_an_event_log_the_entry_still_gets_into_the_file()
    {
        var log = new CrashLog(LogPath, _time, Patience);

        log.Add(LogEvent.CrashedOther);

        Assert.Equal([LogEvent.CrashedOther], log.Read()!.Select(line => line.What));
        Assert.True(log.TryDelete());
        Assert.Empty(log.Read()!);
    }

    [Fact]
    public void The_entry_is_written_although_the_log_has_had_enough()
    {
        for (var i = 0; i < 100; i++)
            _log.Add(LogEvent.Paused);

        Assert.True(_log.TryAddLast(LogEvent.CrashedPen, Patience));

        Assert.Equal(LogEvent.CrashedPen, _log.Read()![^1].What);
    }

    /// <summary>Any program can start Umbrapen with these, so exactly these words and two numbers count.</summary>
    [Fact]
    public void Only_the_exact_options_ask_for_the_message()
    {
        Assert.Equal(new AfterProblem(true, null), AfterProblem.From([AfterProblem.Option]));
        Assert.Equal(new AfterProblem(false, null), AfterProblem.From([AfterProblem.PenDownOption]));
        foreach (var isPenUp in new[] { true, false })
        {
            var after = new AfterProblem(isPenUp, new EndingProcess(12, 34));
            Assert.Equal(after, AfterProblem.From(after.Arguments()));
        }

        Assert.Null(AfterProblem.From([]));
        Assert.Null(AfterProblem.From([AfterProblem.Option, "12"]));
        Assert.Null(AfterProblem.From([AfterProblem.Option, "12", "text"]));
        Assert.Null(AfterProblem.From([AfterProblem.Option, "-12", "34"]));
        Assert.Null(AfterProblem.From([AfterProblem.Option, "12", "34", "56"]));
        Assert.Null(AfterProblem.From(["anything", AfterProblem.Option]));
        Assert.Null(AfterProblem.From([AfterProblem.Option + "=text"]));
    }

    [Theory]
    [InlineData(true, false, "refuse")]
    [InlineData(true, true, "refuse")]
    [InlineData(false, true, "message")]
    [InlineData(false, false, "agent")]
    public void An_administrators_copy_does_nothing_not_even_the_message(bool isPrivileged, bool afterProblem, string does) =>
        Assert.Equal([does], Begin(isPrivileged, new OwnFolder(_folder, null), afterProblem));

    /// <summary>The agent is given the folder, so without one there is nothing that could write.</summary>
    [Theory]
    [InlineData(true, false, "refuse")]
    [InlineData(true, true, "refuse")]
    [InlineData(false, true, "message")]
    [InlineData(false, false, "refuse without folder")]
    public void Without_a_folder_the_agent_never_starts(bool isPrivileged, bool afterProblem, string does) =>
        Assert.Equal([does], Begin(isPrivileged, null, afterProblem));

    private static List<string> Begin(bool isPrivileged, OwnFolder? folder, bool afterProblem)
    {
        List<string> done = [];
        Program.Begin(
            isPrivileged, folder, afterProblem ? new AfterProblem(true, null) : null, () => done.Add("refuse"),
            () => done.Add("refuse without folder"), _ => done.Add("message"), given =>
            {
                Assert.Same(folder, given);
                done.Add("agent");
            });
        return done;
    }

    [Theory]
    [InlineData(null)]
    [InlineData(Family)]
    public void The_message_is_told_whose_log_it_shows(string? family)
    {
        var crashed = new EndingProcess(12, 34);

        var options = CrashMessage.Options(isPenUp: true, crashed, new OwnFolder(_folder, family));

        Assert.Equal(new AfterProblem(true, crashed, family), AfterProblem.From(options));
        // Never the folder itself: a path could be any.
        Assert.DoesNotContain(options, option => option.Contains(_folder, StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("")]
    [InlineData("..\\Umbrapen_0123456789abc")]
    [InlineData("X:\\somewhere")]
    [InlineData("Umbrapen")]
    [InlineData(Family, "more")]
    public void Nothing_but_a_family_name_counts_as_one(params string[] more)
    {
        // The control.
        Assert.NotNull(AfterProblem.From([AfterProblem.Option, "12", "34", Family]));

        Assert.Null(AfterProblem.From([AfterProblem.Option, "12", "34", .. more]));
        Assert.Null(AfterProblem.From([AfterProblem.PenDownOption, "12", "34", .. more]));
        Assert.Null(AfterProblem.From([AfterProblem.Option, .. more]));
    }

    [Fact]
    public void The_entry_of_a_crash_goes_to_the_folder_where_the_message_looks()
    {
        var crashed = new OwnFolder(Path.Combine(_folder, "package"), Family);

        App.Record(null, crashed, LogEvent.CrashedOther);

        Assert.True(File.Exists(Path.Combine(crashed.Place, "events.log")));
        Assert.False(File.Exists(LogPath));
        Assert.Equal([LogEvent.CrashedOther], App.LogIn(crashed)!.Read()!.Select(line => line.What));
    }

    [Fact]
    public void Without_a_folder_a_crash_writes_nothing_and_has_no_log()
    {
        App.Record(null, null, LogEvent.CrashedOther);

        Assert.Null(App.LogIn(null));
        // And no second copy, which would have to guess. The plain box is shown instead.
        Assert.Throws<InvalidOperationException>(() => CrashMessage.Show(isPenUp: true, null));
    }

    /// <summary>Outside the package the program would take the usual folder, and pair and write there.</summary>
    [Fact]
    public void A_message_outside_the_package_doesnt_start_the_program_there()
    {
        var starts = 0;
        var ordinary = new OwnFolder(_folder, null);
        var packaged = new OwnFolder(Path.Combine(_folder, "package"), Family);

        CrashMessage.StartAgain(ordinary, ordinary, () => starts++);
        CrashMessage.StartAgain(packaged, packaged with { }, () => starts++);
        Assert.Equal(2, starts);

        Assert.Throws<Win32Exception>(() => CrashMessage.StartAgain(ordinary, packaged, () => starts++));
        Assert.Throws<Win32Exception>(() => CrashMessage.StartAgain(null, null, () => starts++));
        Assert.Equal(2, starts);
    }

    [Fact]
    public void The_plain_box_says_the_same_and_what_to_do()
    {
        Assert.Equal(
            "Umbrapen had a problem and had to close. Only Umbrapen closed. Your other programs are still running.\n\n"
            + "To use Umbrapen again, open it again.",
            CrashMessage.PlainText(isPenUp: true));
        Assert.Contains(CrashMessage.PenMayBeDown, CrashMessage.PlainText(isPenUp: false), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_again_waits_for_the_process_that_crashed_without_holding_up_the_window()
    {
        var starts = 0;
        var end = new TaskCompletionSource<bool>();
        var model = new CrashModel(isPenUp: true, () => end.Task, () => starts++, Report());

        var first = model.StartAgainAsync();
        // Back already, and a second click does nothing.
        Assert.False(first.IsCompleted);
        Assert.False(model.CanStart);
        await model.StartAgainAsync();
        Assert.Equal(0, starts);

        // It still runs: a new copy would find the list of iPads in use and end without a word.
        end.SetResult(false);
        await first;
        Assert.Equal((0, "Umbrapen is still closing. Wait a moment, then try again.", true), (starts, model.StartProblem, model.CanStart));

        end = new TaskCompletionSource<bool>();
        end.SetResult(true);
        await model.StartAgainAsync();
        Assert.Equal(1, starts);
    }

    [Fact]
    public async Task Start_again_starts_one_copy_and_a_refusal_keeps_the_message()
    {
        var starts = 0;
        var refuses = true;
        var closed = 0;
        var model = new CrashModel(
            isPenUp: true,
            () => Task.FromResult(true),
            () =>
            {
                starts++;
                if (refuses)
                    throw new Win32Exception(5, Secret);
            },
            Report());
        model.Started += () => closed++;

        await model.StartAgainAsync();
        Assert.Equal((1, 0, CrashMessage.NotStarted), (starts, closed, model.StartProblem));

        refuses = false;
        await model.StartAgainAsync();
        Assert.Equal((2, 1), (starts, closed));
    }

    internal static ReportModel Report() => new(
        () => [new EventLine(new DateTime(2026, 12, 24, 11, 58, 0, DateTimeKind.Utc), LogEvent.CrashedPen, StrokeLoss.None)],
        () => true, () => [new MonitorSize(1920, 1080, 100)], _ => { }, () => "", new TestTime(),
        refused: null);

    /// <summary>For a test in which nothing crashes.</summary>
    internal static CrashHandler NoCrash() => new(new CrashSteps
    {
        Lift = Unexpected,
        LiftAlone = Unexpected,
        Clear = Unexpected,
        Record = _ => Unexpected(),
        Show = _ => Unexpected(),
        ShowPlainly = _ => Unexpected(),
        End = Unexpected,
    });

    private static void Unexpected() => Assert.Fail("Nothing should have crashed.");

    private CrashHandler Handler(Action? end = null, int patience = 10) => new(Steps(end), patience);

    private CrashSteps Steps(Action? end = null) => new()
    {
        Lift = () => Do("lift", _lift),
        LiftAlone = () => Do("lift alone", _liftAlone),
        Clear = () => Do("clear", _clear),
        Record = what => Do("record", () =>
        {
            _record();
            Assert.True(_log.TryAddLast(what, Patience));
        }),
        Show = isPenUp => Do($"show {isPenUp}", _show),
        ShowPlainly = isPenUp => Do($"plain {isPenUp}", () => { }),
        End = () => Do("end", end ?? (() => { })),
    };

    private void Do(string step, Action action)
    {
        lock (_done)
            _done.Add(step);
        action();
    }

    private static void ThrowOn(string where, CrashHandler crash)
    {
        switch (where)
        {
            case "window":
                Run(() =>
                {
                    var dispatcher = Dispatcher.CurrentDispatcher;
                    crash.Watch(dispatcher, isWindow: true);
                    dispatcher.BeginInvoke(() => throw new InvalidOperationException(Secret));
                    dispatcher.BeginInvoke(DispatcherPriority.Background, dispatcher.InvokeShutdown);
                    Dispatcher.Run();
                });
                break;
            case "thread":
                Run(() => ThrowInto(crash));
                break;
            case "timer":
                // A timer's own errors are reported and it goes on. This is one in that report.
                using (var done = new ManualResetEventSlim())
                using (new RepeatingTimer(
                    "test", 1, () => throw new InvalidOperationException(Secret), _ =>
                    {
                        if (done.IsSet)
                            return;
                        ThrowInto(crash);
                        done.Set();
                    }))
                {
                    Assert.True(done.Wait(Patience));
                }

                break;
            case "pool":
                using (var done = new ManualResetEventSlim())
                {
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        ThrowInto(crash);
                        done.Set();
                    });
                    Assert.True(done.Wait(Patience));
                }

                break;
            default:
                using (var messages = new MessageThread(crash))
                {
                    messages.Run(() =>
                    {
                        Dispatcher.CurrentDispatcher.BeginInvoke(() => throw new InvalidOperationException(Secret));
                    });
                    // After it, because the thread takes one at a time.
                    messages.Run(() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background));
                }

                break;
        }
    }

    // As .NET does it for a thread without a dispatcher.
    private static void ThrowInto(CrashHandler crash)
    {
        try
        {
            throw new InvalidOperationException(Secret);
        }
        catch (InvalidOperationException error)
        {
            crash.Handle(error, isWindow: false);
        }
    }

    private static void Run(Action action)
    {
        var thread = new Thread(() => action()) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(Patience));
    }

    /// <summary>A made-up pen that fails, once, just after it touched.</summary>
    private sealed class SinkThatFails(List<string> events) : IPenSink
    {
        private bool _isDown;

        public Action? WhileDown { get; set; }

        public bool Apply(in PenState state)
        {
            var isDown = state.Contact == PenContact.Contact;
            if (isDown == _isDown)
                return true;
            _isDown = isDown;
            events.Add(isDown ? "down" : "up");
            var fail = WhileDown;
            WhileDown = null;
            fail?.Invoke();
            return true;
        }

        public bool Lift() => Apply(default);

        public void Follow(PenRegion monitor) => throw new NotSupportedException("No monitor changes here.");

        // As the real one, whose device ends its contact when it goes.
        public void Dispose() => Lift();
    }
}
