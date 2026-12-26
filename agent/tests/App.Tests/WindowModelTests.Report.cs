using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>"Report a problem" after a whole session with the real server, and its page.</summary>
public sealed partial class WindowModelTests
{
    private const string TheirName = "Zebra Studio";
    private const float TheirX = 0.4321f;
    private const float TheirY = 0.8765f;
    private const float TheirPressure = 0.2468f;

    private readonly TestTime _logTime = new();
    private readonly List<string> _copied = [];
    private readonly EventLog _log;
    // While the clipboard is used, for a copy or a paste.
    private Action _whileCopying = () => { };
    private string _toPaste = "";
    private uint _frame = 100;

    private string LogPath => Path.Combine(_folder, "events.log");

    [Fact]
    public void After_a_whole_session_neither_the_file_nor_the_report_holds_a_key_a_name_an_address_or_a_stroke()
    {
        var secrets = AWholeSession();

        _window.OpenReport();
        _window.CopyReport();

        var file = File.ReadAllBytes(LogPath);
        var report = Assert.Single(_copied);
        TestContext.Current.TestOutputHelper?.WriteLine(report);
        Assert.Empty(FoundIn(file, secrets));
        Assert.Empty(FoundIn(Encoding.UTF8.GetBytes(report), secrets));
        // The control: the same search finds each of them when it is there.
        foreach (var (name, secret) in secrets)
            Assert.Contains(name, FoundIn([.. file, .. secret], secrets));

        // And the session is really in it.
        string[] events =
        [
            "iPad paired", "Connected", "A stroke wasn't drawn (pen wasn't ready)", "Connection lost while drawing",
            "Paused", "Resumed", "No connection possible: the network is public", "iPad removed",
            "Pairing ended without a new iPad",
        ];
        Assert.All(events, text => Assert.Contains($"14:00:00  {text}", report, StringComparison.Ordinal));
    }

    [Fact]
    public void The_report_is_shown_before_anything_is_copied_and_copying_is_all_it_does()
    {
        Connect();
        Refresh();
        Assert.Equal("", _window.ProblemReport!.Text);

        _window.OpenReport();

        Assert.Equal(WindowPage.Report, _window.Page);
        Assert.Contains("14:00:00  Connected", _window.ProblemReport.Text, StringComparison.Ordinal);
        Assert.Empty(_copied);
        Assert.Empty(_opened);
        _window.GoHome();
        Assert.Equal(WindowPage.Home, _window.Page);
    }

    [Fact]
    public void The_pen_cannot_delete_the_log_and_the_mouse_can()
    {
        Connect();
        _window.OpenReport();
        _world.LastInputUs = _world.NowMicros;

        _window.DeleteLog();

        Assert.Equal((PenGuard.PutItDown, null), (_window.PenHint, _window.ProblemReport!.Result));
        Assert.True(File.Exists(LogPath));

        _world.NowMicros += 2_000 * World.Ms;
        _window.DeleteLog();

        Assert.Equal((null, ReportModel.Deleted), (_window.PenHint, _window.ProblemReport.Result));
        Assert.False(File.Exists(LogPath));
        Assert.EndsWith("No events to show", _window.ProblemReport.Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_click_of_the_pen_while_the_clipboard_kept_the_window_waiting_deletes_nothing(bool works)
    {
        Connect();
        _window.OpenReport();
        _whileCopying = () =>
        {
            // The pen clicks on "Delete log" at the beginning, and the click is handled after the wait.
            _world.LastInputUs = _world.NowMicros;
            _world.NowMicros += 2_500 * World.Ms;
            if (!works)
                throw new InvalidOperationException("Not what the clipboard throws.");
        };

        if (works)
            Assert.True(_window.CopyReport());
        else
            Assert.Throws<InvalidOperationException>(() => _window.CopyReport());
        _window.DeleteLog();

        Assert.Equal(PenGuard.PutItDown, _window.PenHint);
        Assert.True(File.Exists(LogPath));
    }

    [Fact]
    public void A_stroke_that_ends_only_when_the_PC_wakes_is_not_in_the_log()
    {
        var added = new List<StrokeLoss>();
        var watch = _server.Watch = new StrokeWatch(
            AgentWiring.LostStrokes(_server, (loss, _) => added.Add(loss)), _ => { });
        var client = Connect();
        _world.IsOpen = false;
        _server.Tick();
        Draw(client, 1, PenPhase.Down);
        // Hours of sleep that no message told of. The pen's timer is the first to run.
        _world.NowMicros += 28_800_000 * World.Ms;
        watch.Tick(_world.NowMicros);
        Assert.Empty(added);

        client = new TestClient([.. Enumerable.Repeat((byte)7, 16)], new byte[32]);
        _clients.Add(client);
        _world.Activate(_server, client);
        Draw(client, 2, PenPhase.Down, PenPhase.Up);
        Assert.Equal([StrokeLoss.PenWaits], added);
    }

    [Fact]
    public void Nor_is_one_that_the_end_of_its_session_finishes()
    {
        // With the real pen: it ends its stroke when the server has already let go of the session.
        byte[] keyId = [.. Enumerable.Repeat((byte)7, 16)];
        Assert.True(_world.TryAdd(keyId, new byte[32], "iPad"));
        var pen = new PenInput(new NoSink(), new PenRegion(0, 0, 1920, 1080), _world);
        using var server = new SessionServer(_world, pen, _world, _world, _world);
        var added = new List<StrokeLoss>();
        pen.Watch = server.Watch = new StrokeWatch(
            AgentWiring.LostStrokes(server, (loss, _) => added.Add(loss)), _ => { });

        LoseAStroke(sleepMs: 28_800_000);
        Assert.Empty(added);
        // The control: without a sleep the same end says it.
        LoseAStroke(sleepMs: 0);
        Assert.Equal([StrokeLoss.PenWaits], added);

        void LoseAStroke(long sleepMs)
        {
            using var client = new TestClient(keyId, new byte[32]);
            _world.Activate(server, client);
            _world.IsOpen = false;
            server.Tick();
            var now = (ulong)_world.NowMicros;
            var down = new PenSample(now, 0.5f, 0.5f, 0.5f, float.NaN, float.NaN, float.NaN, PenPhase.Down, default, 0);
            client.Send(server, _ => new Message.PenFrame(
                1, 1, now, new[] { down }, ReadOnlyMemory<PenSample>.Empty, World.FirstView));
            _world.NowMicros += sleepMs * World.Ms;
            server.Tick();
            server.Disconnect(ByeReason.Finished);
        }
    }

    [Fact]
    public void A_log_that_cannot_be_read_is_not_shown_as_an_empty_one()
    {
        Connect();
        Assert.NotEmpty(_log.Read()!);
        using (AloneWith(LogPath))
            _window.OpenReport();

        // And nothing of the exception, whose text has the path.
        Assert.EndsWith(
            "100 %\n\nThe log couldn't be read", _window.ProblemReport!.Text, StringComparison.Ordinal);
    }

    // On a busy PC the log's first trim, on its own thread, may still have the file.
    private static FileStream AloneWith(string path)
    {
        FileStream? file = null;
        Assert.True(SpinWait.SpinUntil(TryOpen, TimeSpan.FromSeconds(10)));
        return file!;

        bool TryOpen()
        {
            try
            {
                file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
                return true;
            }
            catch (IOException)
            {
                return false;
            }
        }
    }

    /// <summary>On the one thread that has a WPF application (RenderPages).</summary>
    private void ShowsTheReport(Action<string, string[]> shows)
    {
        // Every line that there can be, so that the page has to scroll.
        foreach (var line in EventLogTests.AllEvents())
            _log.Add(line.What == Core.LogEvent.StrokeNotDrawn ? Core.LogEvent.Connected : line.What);
        _window.OpenReport();
        _window.ProblemReport!.Words = "The line began too late.";
        shows(
            "report",
            [
                "Report a problem", "This is everything that gets sent. Nothing you drew is in it.", "What happened?",
                "Copy", "Delete log", "Back",
            ]);
        TheClipboardGoesThroughTheWindow();
        shows("report-copied", [ReportModel.Copied]);

        var renderer = new PageRenderer(_window, width: 344, height: 480);
        _ = renderer.Render("report-small");
        var boxes = renderer.All<TextBox>().ToList();
        Assert.Equal(2, boxes.Count);
        // The whole text, and the person's own words: with the names that a screen reader says.
        Assert.Equal((_window.ProblemReport.Text, true), (boxes.Single(b => b.IsReadOnly).Text, boxes.Any(b => !b.IsReadOnly)));
        Assert.Equal("The report", AutomationProperties.GetName(boxes.Single(b => b.IsReadOnly)));
        Assert.Equal(
            "What happened?", ((TextBlock)AutomationProperties.GetLabeledBy(boxes.Single(b => !b.IsReadOnly))).Text);
        Assert.All(boxes, box => Assert.True(box.IsTabStop && box.Focusable && box.ActualHeight >= 60));
        Assert.All(
            renderer.All<Button>().Where(b => b.Content is "Copy" or "Delete log" or "Back"),
            button => Assert.InRange(renderer.BottomOf(button), 1, 480));
        var said = renderer.All<TextBlock>().Single(t => t.Text == ReportModel.Copied);
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(said));

        Assert.True(_log.TryDelete());
        _window.GoHome();
    }

    /// <summary>The Copy button, and the keyboard's and the context menu's commands in both text boxes.</summary>
    private void TheClipboardGoesThroughTheWindow()
    {
        var report = _window.ProblemReport!;
        var renderer = new PageRenderer(_window);
        _ = renderer.Render("report-commands");
        // The pen's input comes while the clipboard keeps the window waiting.
        _whileCopying = () =>
        {
            _world.LastInputUs = _world.NowMicros;
            _world.NowMicros += 2_500 * World.Ms;
        };

        Click(renderer.All<Button>().Single(b => b.Content is "Copy"));
        Copied(ReportText.With(report.Text, report.Words));

        var text = renderer.All<TextBox>().Single(b => b.IsReadOnly);
        var words = renderer.All<TextBox>().Single(b => !b.IsReadOnly);
        // What gets here would go on to the real clipboard, so it stops here.
        var past = new List<ICommand>();
        foreach (var box in new[] { text, words })
        {
            CommandManager.AddPreviewExecutedHandler(box, (_, e) =>
            {
                past.Add(e.Command);
                e.Handled = true;
            });
            CommandManager.AddPreviewCanExecuteHandler(box, (_, e) =>
            {
                past.Add(e.Command);
                e.Handled = true;
            });
        }

        ApplicationCommands.Copy.Execute(null, text);
        Assert.Empty(_copied);
        text.Select(0, 14);
        ApplicationCommands.Copy.Execute(null, text);
        Copied("Umbrapen 1.0.0");
        ApplicationCommands.Cut.Execute(null, text);
        Copied("Umbrapen 1.0.0");
        Assert.StartsWith("Umbrapen 1.0.0", text.Text, StringComparison.Ordinal);
        words.Select(0, 4);
        ApplicationCommands.Cut.Execute(null, words);
        Copied("The ");
        Assert.Equal("line began too late.", report.Words);

        // In the place of the selection, with the caret after it.
        _toPaste = "A 2nd ";
        words.Select(0, 5);
        ApplicationCommands.Paste.Execute(null, words);
        Waited();
        Assert.Equal(("A 2nd began too late.", 6, 0), (report.Words, words.CaretIndex, words.SelectionLength));
        ApplicationCommands.Paste.Execute(null, text);
        Assert.False(_window.Pen.Guard.IsPenInUse());
        // No more than there is room for, and no half of a character.
        _toPaste = new string('x', 1_978) + "\U0001F58A";
        ApplicationCommands.Paste.Execute(null, words);
        Waited();
        Assert.Equal("A 2nd " + new string('x', 1_978) + "began too late.", report.Words);
        report.Words = "line began too late.";
        // Whether it can is answered without a look at the clipboard.
        _whileCopying = () => Assert.Fail("The clipboard was used.");
        Assert.True(ApplicationCommands.Paste.CanExecute(null, words));
        Assert.False(ApplicationCommands.Paste.CanExecute(null, text));

        // One that fails takes nothing away.
        _whileCopying = () => Marshal.ThrowExceptionForHR(unchecked((int)0x800401D0)); // CLIPBRD_E_CANT_OPEN
        words.Select(0, 4);
        ApplicationCommands.Cut.Execute(null, words);
        Assert.Equal(("line began too late.", ReportModel.NotCopied), (report.Words, report.Result));
        words.Select(0, 4);
        ApplicationCommands.Paste.Execute(null, words);
        Assert.Equal("line began too late.", report.Words);

        Assert.Empty(past);
        ApplicationCommands.SelectAll.Execute(null, words);
        Assert.Equal([ApplicationCommands.SelectAll], past);
        // The keys that lead to these commands.
        Assert.Equal(["Ctrl+C", "Ctrl+Insert"], KeysOf(ApplicationCommands.Copy));
        Assert.Equal(["Ctrl+X", "Shift+Delete"], KeysOf(ApplicationCommands.Cut));
        Assert.Equal(["Ctrl+V", "Shift+Insert"], KeysOf(ApplicationCommands.Paste));

        _whileCopying = () => { };
        report.Words = "The line began too late.";
        Assert.True(_window.CopyReport());
        _copied.Clear();

        void Copied(string expected)
        {
            Assert.Equal(expected, Assert.Single(_copied).ReplaceLineEndings("\n"));
            _copied.Clear();
            Waited();
        }

        void Waited()
        {
            Assert.True(_window.Pen.Guard.IsPenInUse());
            _world.NowMicros += 10_000 * World.Ms;
            Assert.False(_window.Pen.Guard.IsPenInUse());
        }

        static IEnumerable<string> KeysOf(RoutedUICommand command) => command.InputGestures.OfType<KeyGesture>()
            .Select(key => key.GetDisplayStringForCulture(System.Globalization.CultureInfo.InvariantCulture));
    }

    private ReportModel Report() => new(
        _log.Read, _log.TryDelete, () => [new MonitorSize(1920, 1080, 100)],
        text =>
        {
            _whileCopying();
            _copied.Add(text);
        },
        () =>
        {
            _whileCopying();
            return _toPaste;
        },
        _logTime);

    /// <summary>
    /// Pairs, draws, loses strokes and the connection, pauses, meets a network that won't do and removes the iPad. Gives
    /// everything that must stay out of the log.
    /// </summary>
    private Dictionary<string, byte[]> AWholeSession()
    {
        _window.AddDevice();
        var link = _window.CodeText!;
        var pairing = Scan();
        pairing.Send(_server, seq => new Message.DeviceName(seq, TheirName));
        pairing.Received.Clear();
        Refresh();
        Assert.Equal(TheirName, _window.DeviceName);
        _world.NowMicros += 500 * World.Ms;
        _window.Answer(allow: true);
        Refresh();
        var key = pairing.Messages().OfType<Message.PairingKey>().Single();
        pairing.Send(_server, seq => new Message.PairingKeyAck(seq, key.KeyId));
        Refresh();

        var client = new TestClient(key.KeyId.ToArray(), key.Key.ToArray());
        _clients.Add(client);
        _world.Activate(_server, client);
        Draw(client, 1, PenPhase.Down, PenPhase.Up);
        _world.IsOpen = false;
        _server.Tick();
        Draw(client, 2, PenPhase.Down, PenPhase.Up);
        _world.IsOpen = true;
        for (var i = 0; i < 20; i++)
            _server.Tick();
        Draw(client, 3, PenPhase.Down, PenPhase.Move);
        for (var i = 0; i < 31; i++)
        {
            _world.NowMicros += 100 * World.Ms;
            _server.Tick();
        }

        Refresh();

        _window.SetPaused(true);
        _window.SetPaused(false);
        _network.Network = new HomeNetwork.NotPrivate();
        _window.AddDevice();
        _network.Network = new HomeNetwork.Found(TestNetwork.Home);
        Assert.Single(_window.Devices);
        _window.Remove(_window.Devices[0]);
        _window.AddDevice();
        Scan().Send(_server, seq => new Message.DeviceName(seq, TheirName));
        Refresh();
        _window.Answer(allow: false);
        Refresh();

        var secrets = new Dictionary<string, byte[]>
        {
            ["the iPad's name"] = Encoding.UTF8.GetBytes(TheirName),
            ["the link"] = Encoding.UTF8.GetBytes(link),
            ["the code"] = Encoding.UTF8.GetBytes(link[(link.IndexOf('#', StringComparison.Ordinal) + 1)..]),
            ["the address"] = Encoding.UTF8.GetBytes(TestNetwork.Home.Address.ToString()),
            ["another address"] = Encoding.UTF8.GetBytes(IPAddress.Loopback.ToString()),
            ["the port"] = Encoding.UTF8.GetBytes("47810"),
            ["the folder"] = Encoding.UTF8.GetBytes(_folder),
            ["the folder's name"] = Encoding.UTF8.GetBytes(Path.GetFileName(_folder)),
            ["the user"] = Encoding.UTF8.GetBytes(Environment.UserName),
            ["the PC"] = Encoding.UTF8.GetBytes(Environment.MachineName),
            ["a place across"] = "4321"u8.ToArray(),
            ["a place down"] = "8765"u8.ToArray(),
            ["a pressure"] = "2468"u8.ToArray(),
            ["a place in bytes"] = BitConverter.GetBytes(TheirX),
        };
        foreach (var (name, bytes) in new[] { ("key id", key.KeyId.ToArray()), ("key", key.Key.ToArray()) })
        {
            secrets[$"the {name}"] = bytes;
            // Its beginning is enough: no key may stand there in part either.
            secrets[$"the {name} in hex"] = Encoding.UTF8.GetBytes(Convert.ToHexString(bytes)[..12]);
            secrets[$"the {name} in small hex"] = Encoding.UTF8.GetBytes(Convert.ToHexStringLower(bytes)[..12]);
            secrets[$"the {name} in Base64"] = Encoding.UTF8.GetBytes(Convert.ToBase64String(bytes)[..8]);
        }

        return secrets;
    }

    private void Draw(TestClient client, ushort stroke, params PenPhase[] phases)
    {
        foreach (var phase in phases)
        {
            var now = (ulong)_world.NowMicros;
            var sample = new PenSample(
                now, TheirX, TheirY, TheirPressure, float.NaN, float.NaN, float.NaN, phase, default, 0);
            client.Send(_server, _ => new Message.PenFrame(
                _frame++, stroke, now, new[] { sample }, ReadOnlyMemory<PenSample>.Empty, World.FirstView));
        }
    }

    private sealed class NoSink : IPenSink
    {
        public bool Apply(in PenState state) => true;

        public bool Lift() => true;

        public void Dispose()
        {
        }
    }

    // Whatever its capitals.
    private static List<string> FoundIn(byte[] where, Dictionary<string, byte[]> secrets)
    {
        var lower = Lower(where);
        return [.. secrets.Where(s => lower.AsSpan().IndexOf(Lower(s.Value)) >= 0).Select(s => s.Key)];

        static byte[] Lower(byte[] bytes) =>
            [.. bytes.Select(b => b is >= (byte)'A' and <= (byte)'Z' ? (byte)(b + 32) : b)];
    }
}
