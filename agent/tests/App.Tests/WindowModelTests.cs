using System.Buffers.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Umbrapen.Core.Delay;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>The window's behaviour with the real server and store, and a simulated iPad.</summary>
public sealed partial class WindowModelTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"umbrapen-test-{Guid.NewGuid():N}");
    private readonly World _world = new();
    private readonly Queue<Action> _posted = new();
    private readonly List<TestClient> _clients = [];
    private readonly DeviceStore _store;
    private readonly SessionServer _server;
    private readonly TestNetwork _network = new();
    private readonly DelayStats _delay = new();
    private readonly StoppedTime _time = new();
    private readonly List<string> _opened = [];
    private readonly List<PenSettings> _applied = [];
    private readonly List<bool> _pausedAtApply = [];
    private readonly List<PairingStep> _pairingAtApply = [];
    private readonly Connection _connection;
    private readonly WindowModel _window;
    private float? _pressing;

    public WindowModelTests()
    {
        _store = DeviceStore.Open(Path.Combine(_folder, "devices.dat"), TimeProvider.System);
        var prompt = new PostedPrompt(_posted.Enqueue);
        _server = new SessionServer(_store, _world, prompt, _world, _world);
        _connection = new Connection(
            _server, _store, _world, _network.Parts(_server), p => _posted.Enqueue(() => _window!.Explain(p)));
        var figures = new DelayModel(_delay, new DelayFiles(DelayFolder, _time, _opened.Add));
        _window = new WindowModel(_server, _store, _world, _connection, Pen(), figures);
        prompt.Window = _window;
        Refresh();
    }

    public void Dispose()
    {
        _world.PenFails = false;
        _server.Dispose();
        _connection.Dispose();
        _store.Dispose();
        _clients.ForEach(c => c.Dispose());
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void Pairing_goes_from_the_code_to_the_new_device()
    {
        _window.AddDevice();
        Assert.Equal((WindowPage.Code, 120), (_window.Page, _window.SecondsLeft));

        var client = Scan();
        client.Send(_server, seq => new Message.DeviceName(seq, "My iPad"));
        Refresh();
        Assert.Equal((WindowPage.Question, "My iPad"), (_window.Page, _window.DeviceName));
        Assert.Null(_window.CodeText);

        _world.NowMicros += 500 * World.Ms;
        _window.Answer(allow: true);
        Refresh();
        Assert.Equal(WindowPage.Saving, _window.Page);

        var key = client.Messages().OfType<Message.PairingKey>().Single();
        client.Send(_server, seq => new Message.PairingKeyAck(seq, key.KeyId));
        Refresh();
        Assert.Equal(WindowPage.Paired, _window.Page);
        Assert.Equal("My iPad", Assert.Single(_window.Devices).Name);

        _window.GoHome();
        Assert.Equal(WindowPage.Home, _window.Page);
    }

    [Fact]
    public void The_window_steps_aside_once_when_the_new_iPad_connects()
    {
        var times = 0;
        _window.NewDeviceConnected += () => times++;
        var key = Paired();
        Assert.Equal((WindowPage.Paired, 0), (_window.Page, times));

        ConnectWith(key);
        Refresh();
        Assert.Equal((WindowPage.Home, 1), (_window.Page, times));

        // Only the first connection after the question: later the user may be looking at the window.
        _server.Disconnect(ByeReason.None);
        Refresh();
        ConnectWith(key);
        Refresh();
        Assert.True(_window.IsConnected);
        Assert.Equal(1, times);
    }

    [Fact]
    public void Another_iPad_that_has_the_pen_does_not_make_the_window_step_aside()
    {
        var times = 0;
        _window.NewDeviceConnected += () => times++;
        Connect();
        Refresh();

        var key = Paired();
        Refresh();
        Assert.True(_window.IsConnected);
        Assert.Equal((WindowPage.Paired, 0), (_window.Page, times));

        _server.Disconnect(ByeReason.None);
        ConnectWith(key);
        Refresh();
        Assert.Equal((WindowPage.Home, 1), (_window.Page, times));
    }

    [Fact]
    public void The_window_stays_when_it_has_something_to_say()
    {
        var times = 0;
        _window.NewDeviceConnected += () => times++;
        var key = Paired();
        _window.Report("Something the user must read.");

        ConnectWith(key);
        Refresh();

        Assert.Equal((WindowPage.Home, 0), (_window.Page, times));
    }

    [Fact]
    public void The_window_stays_when_the_pen_is_off()
    {
        var times = 0;
        _window.NewDeviceConnected += () => times++;
        var key = Paired();
        _world.IsOpen = false;
        for (var turn = 0; turn < 10; turn++)
            _server.Tick();

        ConnectWith(key);
        Refresh();

        Assert.NotNull(_window.PenOffText);
        Assert.Equal((WindowPage.Home, 0), (_window.Page, times));
    }

    [Fact]
    public void After_a_second_pairing_only_the_second_iPad_counts()
    {
        var times = 0;
        _window.NewDeviceConnected += () => times++;
        var first = Paired();
        var second = Paired();

        ConnectWith(first);
        Refresh();
        Assert.Equal((WindowPage.Paired, 0), (_window.Page, times));

        _server.Disconnect(ByeReason.None);
        ConnectWith(second);
        Refresh();
        Assert.Equal((WindowPage.Home, 1), (_window.Page, times));
    }

    [Fact]
    public void Deny_saves_nothing_and_goes_home()
    {
        var client = Asked();

        _window.Answer(allow: false);
        Refresh();

        Assert.Equal(WindowPage.Home, _window.Page);
        Assert.Equal((byte)ByeReason.PairingDenied, client.Messages().OfType<Message.Bye>().Single().Reason);
        Assert.Empty(_window.Devices);
    }

    [Fact]
    public void Leaving_the_code_makes_it_worthless()
    {
        _window.AddDevice();
        var client = Client();

        _window.GoHome();

        Assert.Equal((WindowPage.Home, null), (_window.Page, _window.CodeText));
        _server.Receive(client.Init, client);
        Assert.Empty(client.Received);
    }

    [Fact]
    public void The_countdown_ends_with_an_expired_code()
    {
        _window.AddDevice();

        _world.NowMicros += 60_500 * World.Ms;
        Refresh();
        Assert.Equal((WindowPage.Code, 60), (_window.Page, _window.SecondsLeft));
        _world.NowMicros += 60_000 * World.Ms;
        Refresh();

        Assert.Equal((WindowPage.Expired, null), (_window.Page, _window.CodeText));
        _window.AddDevice();
        Assert.Equal(WindowPage.Code, _window.Page);
    }

    [Fact]
    public void A_device_that_gives_up_takes_its_question_away()
    {
        var client = Asked();

        client.Send(_server, seq => new Message.Bye(seq, 1));
        Refresh();

        Assert.Equal(WindowPage.Failed, _window.Page);
        _window.Answer(allow: true);
        Refresh();
        Assert.Equal(WindowPage.Failed, _window.Page);
        Assert.Empty(_window.Devices);
    }

    [Fact]
    public void An_allowed_device_that_never_answers_is_a_failure()
    {
        Asked();
        _window.Answer(allow: true);

        for (var i = 0; i < 70; i++)
        {
            _world.NowMicros += 100 * World.Ms;
            _server.Tick();
            Refresh();
        }

        Assert.Equal(WindowPage.Failed, _window.Page);
    }

    [Fact]
    public void A_pen_held_off_because_Windows_looks_locked_is_said()
    {
        Refresh();
        Assert.Null(_window.PenOffText);

        _world.IsOpen = false;
        for (var turn = 0; turn < 10; turn++)
            _server.Tick();
        Refresh();
        Assert.Equal("The pen is off: Windows looks locked, or didn't say.", _window.PenOffText);

        _world.IsOpen = true;
        Refresh();
        Assert.Null(_window.PenOffText);
    }

    [Fact]
    public void A_pen_still_waiting_for_a_sleep_that_did_not_happen_is_said()
    {
        _server.Suspending();
        Refresh();
        Assert.Equal(
            "The pen is off: the PC was about to sleep. It comes back within about a minute.", _window.PenOffText);

        // Never told of waking up.
        for (var turn = 0; turn < 600; turn++)
            _server.Tick();
        Refresh();
        Assert.Null(_window.PenOffText);
    }

    [Fact]
    public void The_usual_second_after_waking_is_not_said()
    {
        _server.Suspending();
        _server.Resumed();
        Refresh();

        Assert.Null(_window.PenOffText);
    }

    [Fact]
    public void A_pen_held_off_because_the_ticks_stall_is_said()
    {
        _server.Tick();
        _world.NowMicros += 1_000 * World.Ms;
        Refresh();
        Assert.Null(_window.PenOffText);

        // Not at the first look: the ticks may be about to come again.
        _world.NowMicros += 1;
        Refresh();
        Assert.Null(_window.PenOffText);
        _world.NowMicros += 1_000 * World.Ms;
        Refresh();
        Assert.Equal("The pen is off: Umbrapen has fallen behind. If this stays, restart it.", _window.PenOffText);

        _server.Tick();
        Refresh();
        Assert.Null(_window.PenOffText);
    }

    [Fact]
    public void A_look_between_waking_and_the_first_tick_does_not_say_fallen_behind()
    {
        _server.Tick();
        _server.Suspending();
        _world.NowMicros += 3_600_000 * World.Ms;

        Refresh();
        Assert.DoesNotContain("fallen behind", _window.PenOffText ?? "");

        _server.Tick();
        _world.NowMicros += 1_000 * World.Ms;
        _server.Tick();
        Refresh();
        Assert.DoesNotContain("fallen behind", _window.PenOffText ?? "");
    }

    [Theory]
    [InlineData(true, true, true, true, null)]
    [InlineData(false, true, true, true, "looks locked")]
    [InlineData(false, false, true, true, "fallen behind")]
    [InlineData(false, false, false, true, "about to sleep")]
    public void Of_the_reasons_why_the_pen_is_off_the_first_that_applies_is_said(
        bool paused, bool closed, bool stalled, bool sleeping, string? said)
    {
        var text = WindowModel.WhyOff(new ServerStatus(
            paused, null, PairingStep.None, IsDesktopClosed: closed, IsAwaitingSleep: sleeping, IsStalled: stalled));

        if (said is null)
            Assert.Null(text);
        else
            Assert.Contains(said, text);
    }

    [Fact]
    public void A_save_that_failed_is_said_outside_the_pen_page_until_one_succeeds()
    {
        var blocked = Path.Combine(_folder, "settings.json.new");
        Directory.CreateDirectory(blocked);
        _window.OpenPen();
        _window.Pen.ChooseFeel(PenFeel.Firm);
        _window.GoHome();
        Refresh();

        Assert.Equal(
            "The last change to the pen settings couldn't be saved, so it only lasts until Umbrapen closes.",
            _window.SaveText);
        Assert.True(_window.Tells(nameof(WindowModel.SaveText)));

        Directory.Delete(blocked);
        _window.Pen.ChooseFeel(PenFeel.Soft);
        Refresh();

        Assert.Null(_window.SaveText);
        Assert.False(_window.Tells(nameof(WindowModel.SaveText)));
    }

    [Fact]
    public void A_refused_registration_reaches_the_window_on_its_own_thread()
    {
        var notices = AgentWiring.Notices(_posted.Enqueue, () => _window);

        notices("Windows refused.");

        Assert.Null(_window.Notice);
        Refresh();
        Assert.Equal("Windows refused.", _window.Notice);
        Assert.True(_window.Tells(nameof(WindowModel.Notice)));
        Assert.False(_window.Tells(nameof(WindowModel.Status)));
    }

    [Fact]
    public void Pausing_stops_the_pen_and_the_pairing()
    {
        Asked();

        _window.SetPaused(true);
        Refresh();
        Assert.Equal((true, WindowPage.Home), (_window.IsPaused, _window.Page));
        Assert.Equal("Paused", _window.Status);

        _window.AddDevice();
        Assert.Equal(WindowPage.Home, _window.Page);
        _window.SetPaused(false);
        Assert.False(_window.IsPaused);
    }

    [Fact]
    public void A_pen_that_fails_does_not_stop_the_window_from_pausing()
    {
        Connect();
        _world.PenFails = true;

        _window.SetPaused(true);

        Assert.True(_window.IsPaused);
        Assert.NotNull(_window.Notice);
    }

    [Fact]
    public void A_public_network_is_explained_instead_of_a_code()
    {
        _network.Network = new HomeNetwork.NotPrivate();

        _window.AddDevice();

        Assert.Equal((WindowPage.Home, true), (_window.Page, _window.OffersNetworkSettings));
        Assert.Contains("public", _window.Notice, StringComparison.Ordinal);
        Assert.Null(_window.CodeText);

        _network.Network = new HomeNetwork.Found(TestNetwork.Home);
        _window.AddDevice();
        Assert.Equal((WindowPage.Code, false), (_window.Page, _window.OffersNetworkSettings));
        Assert.Null(_window.Notice);
    }

    [Fact]
    public void Pausing_closes_the_port_and_resuming_opens_it_for_the_same_iPad()
    {
        _window.AddDevice();
        Connect();
        _connection.Tick();

        _window.SetPaused(true);
        _connection.Tick();
        Assert.False(_connection.IsOpen);

        _window.SetPaused(false);
        _connection.Tick();
        Refresh();
        Assert.True(_connection.IsOpen);
        Assert.Equal("Waiting for your iPad", _window.Status);
    }

    [Fact]
    public void Every_problem_has_its_own_text()
    {
        var texts = Enum.GetValues<ConnectionProblem>().Select(ProblemTexts.Of).ToList();

        Assert.Equal(texts.Count, texts.Distinct().Count());
    }

    [Fact]
    public void A_network_that_changes_takes_the_code_away()
    {
        _window.AddDevice();
        _network.Network = new HomeNetwork.None();

        _connection.Tick();
        Refresh();

        Assert.Equal((WindowPage.Home, "Not connected"), (_window.Page, _window.Status));
        Assert.Contains("network changed", _window.Notice, StringComparison.Ordinal);
    }

    [Fact]
    public void The_connected_device_is_shown()
    {
        Assert.Equal("Not connected", _window.Status);
        _window.AddDevice();
        Assert.Equal("Waiting for your iPad", _window.Status);

        Connect();
        Refresh();

        Assert.Equal((true, "Connected: iPad"), (_window.IsConnected, _window.Status));
        Assert.Equal("Connected", Assert.Single(_window.Devices).Detail);
    }

    [Fact]
    public void The_status_names_the_connected_device_as_the_list_does()
    {
        Assert.True(((IDeviceKeys)_store).TryAdd([.. Enumerable.Repeat((byte)1, 16)], new byte[32], "iPad"));

        Connect();
        Refresh();

        Assert.Equal("iPad (2)", _window.Devices.Single(d => d.Detail == "Connected").Name);
        Assert.Equal("Connected: iPad (2)", _window.Status);
    }

    [Fact]
    public void Removing_a_device_ends_its_session_and_deletes_its_key()
    {
        var client = Connect();
        Refresh();

        _window.Remove(_window.Devices[0]);

        Assert.Empty(_window.Devices);
        Assert.False(_window.IsConnected);
        Assert.Equal((byte)ByeReason.DeviceRemoved, client.Messages().OfType<Message.Bye>().Single().Reason);
        Assert.Empty(_store.Devices);
        Assert.Null(_window.Notice);
    }

    [Fact]
    public void A_removal_that_cannot_be_saved_is_reported()
    {
        Connect();
        Refresh();

        using (new FileStream(Path.Combine(_folder, "devices.dat"), FileMode.Open, FileAccess.Read, FileShare.None))
            _window.Remove(_window.Devices[0]);

        Assert.Empty(_window.Devices);
        Assert.Contains("restart", _window.Notice, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unreadable_store_is_reported()
    {
        var path = Path.Combine(_folder, "other.dat");
        File.WriteAllText(path, "damaged");
        using var store = DeviceStore.Open(path, TimeProvider.System);

        var window = new WindowModel(_server, store, _world, _connection, Pen());

        Assert.Contains("again", window.Notice, StringComparison.Ordinal);
    }

    [Fact]
    public void The_delay_table_follows_what_was_measured()
    {
        _delay.Record(0, 4_000, 0, 1_000, null);
        Refresh();

        var table = Assert.IsType<DelayModel>(_window.Delay);
        Assert.Equal("1", table.Rows[7].Count);
        Assert.Contains("1 without clock estimate", table.Notes, StringComparison.Ordinal);
    }

    [Fact]
    public void The_delay_figures_are_saved_in_the_apps_own_folder_under_a_new_name()
    {
        _delay.Record(0, 4_000, 0, 1_000, 7_000);
        Refresh();

        _window.SaveDelay();

        var file = Assert.Single(Directory.GetFiles(DelayFolder));
        Assert.Equal("delay-20261222-153012.txt", Path.GetFileName(file));
        Assert.Contains("Total", File.ReadAllText(file), StringComparison.Ordinal);
        Assert.Equal("Saved delay-20261222-153012.txt in Umbrapen's folder.", _window.Delay!.FileResult);
    }

    [Fact]
    public void A_save_never_replaces_a_file()
    {
        Directory.CreateDirectory(DelayFolder);
        var earlier = Path.Combine(DelayFolder, "delay-20261222-153012.txt");
        File.WriteAllText(earlier, "earlier");

        _window.SaveDelay();
        _window.SaveDelay();

        Assert.Equal("earlier", File.ReadAllText(earlier));
        Assert.Equal(3, Directory.GetFiles(DelayFolder).Length);
        Assert.Contains("delay-20261222-153012-3.txt", _window.Delay!.FileResult, StringComparison.Ordinal);
    }

    [Fact]
    public void A_save_that_fails_says_so_without_the_path()
    {
        // A file where the folder should be.
        Directory.CreateDirectory(_folder);
        File.WriteAllText(DelayFolder, "");

        _window.SaveDelay();

        Assert.Equal("The delay figures couldn't be saved.", _window.Delay!.FileResult);
    }

    [Fact]
    public void The_pen_can_neither_save_the_figures_nor_open_the_folder()
    {
        Connect();
        _world.LastInputUs = _world.NowMicros;

        _window.SaveDelay();
        Assert.Equal(PenGuard.PutItDown, _window.PenHint);
        _window.OpenDelayFolder();

        Assert.False(Directory.Exists(DelayFolder));
        Assert.Empty(_opened);
    }

    [Fact]
    public void Open_folder_shows_only_the_figures_folder()
    {
        _window.OpenDelayFolder();

        // With a separator at the end, so that it can't be taken for a file.
        Assert.Equal([DelayFolder + Path.DirectorySeparatorChar], _opened);
        Assert.True(Directory.Exists(DelayFolder));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_click_made_while_a_save_held_the_window_up_is_still_the_pens(bool saveThrows)
    {
        Connect();
        _time.OnAsked = () =>
        {
            _world.NowMicros += 5_000 * World.Ms;
            if (saveThrows)
                throw new InvalidOperationException();
        };
        var fromUs = _world.NowMicros;

        var thrown = Record.Exception(_window.SaveDelay);

        Assert.Equal(saveThrows, thrown is InvalidOperationException);
        // The pen did something while the window was busy, and the click is handled only now.
        _world.LastInputUs = fromUs + 1_000 * World.Ms;
        Assert.False(_window.MayRemove());
    }

    [Fact]
    public void A_click_that_was_meant_for_the_page_before_allows_nobody()
    {
        var client = Asked();
        _world.NowMicros -= 1;

        _window.Answer(allow: true);
        Refresh();
        Assert.Equal(WindowPage.Question, _window.Page);
        Assert.Empty(client.Messages().OfType<Message.PairingKey>());

        _world.NowMicros += 1;
        _window.Answer(allow: true);
        Refresh();
        Assert.Equal(WindowPage.Saving, _window.Page);
    }

    [Fact]
    public void A_key_that_was_meant_for_another_program_allows_nobody()
    {
        _ = Asked();
        _window.Reappeared();

        _window.Answer(allow: true);
        Assert.Equal(WindowPage.Question, _window.Page);

        _world.NowMicros += 500 * World.Ms;
        _window.Answer(allow: true);
        Assert.Equal(WindowPage.Saving, _window.Page);
    }

    [Fact]
    public void A_device_cannot_take_the_number_of_another()
    {
        string[] names = ["iPad", "iPad (2)", "iPad"];
        for (byte i = 0; i < names.Length; i++)
            Assert.True(((IDeviceKeys)_store).TryAdd([.. Enumerable.Repeat(i, 16)], new byte[32], names[i]));

        Refresh();

        Assert.Equal(["iPad", "iPad (2)", "iPad (3)"], _window.Devices.Select(d => d.Name));
    }

    [Fact]
    public void A_second_notice_does_not_hide_the_first()
    {
        _window.Report("first");
        _window.Report("second");

        Assert.Contains("first", _window.Notice, StringComparison.Ordinal);
        Assert.Contains("second", _window.Notice, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, "Ctrl+Alt+P")]
    [InlineData(false, null)]
    public void The_shortcut_is_named_only_when_it_works(bool works, string? named)
    {
        _window.SetPauseShortcut(works);

        Assert.Equal(named, _window.PauseShortcut);
        Assert.Equal(works, _window.Notice is null);
    }

    [Fact]
    public void Devices_with_the_same_name_can_be_told_apart()
    {
        for (byte i = 1; i <= 3; i++)
            Assert.True(((IDeviceKeys)_store).TryAdd([.. Enumerable.Repeat(i, 16)], new byte[32], i == 2 ? "Other" : "iPad"));

        Refresh();

        Assert.Equal(["iPad", "Other", "iPad (2)"], _window.Devices.Select(d => d.Name));
    }

    [Fact]
    public void Every_change_is_announced_and_nothing_else()
    {
        var changes = 0;
        _window.PropertyChanged += (_, _) => changes++;

        Refresh();
        Assert.Equal(0, changes);
        _window.AddDevice();

        Assert.NotEqual(0, changes);
    }

    [Fact]
    public void Leaving_the_pen_page_keeps_the_frame_where_it_was_put()
    {
        _window.OpenPen();
        Assert.Equal(WindowPage.Pen, _window.Page);
        _window.Pen.ChooseSize(0.5);
        _window.Pen.Move(0.1, 0);

        _window.GoHome();

        Assert.Equal(WindowPage.Home, _window.Page);
        Assert.Equal(new DrawingArea(0.35, 0.25, 0.5, 0.5), _applied[^1].Area);
    }

    [Fact]
    public void Pausing_stops_the_pen_before_the_page_saves_anything()
    {
        _window.OpenPen();
        _window.Pen.Move(0, 0);
        _window.Pen.ChooseSize(0.5);
        _window.Pen.Move(0.1, 0);
        _pausedAtApply.Clear();

        _window.SetPaused(true);

        Assert.Equal([true], _pausedAtApply);
    }

    [Fact]
    public void Leaving_hides_the_code_before_it_saves_anything()
    {
        _window.AddDevice();
        _window.Pen.ChooseSize(0.5);
        _window.Pen.Move(0.1, 0);
        _pairingAtApply.Clear();

        _window.GoHome();

        Assert.Equal([PairingStep.None], _pairingAtApply);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_pause_or_a_connection_problem_gives_up_a_drag(bool isProblem)
    {
        _window.OpenPen();
        _window.Pen.ChooseSize(0.5);
        _window.Pen.BeginDrag();
        _window.Pen.Move(0.2, 0);

        if (isProblem)
            _window.Explain(ConnectionProblem.NotPrivate);
        else
            _window.SetPaused(true);

        Assert.False(_window.Pen.IsDragging);
        Assert.Equal(DrawingArea.Centred(0.5), _window.Pen.Area);
        Assert.Equal(DrawingArea.Centred(0.5), _applied[^1].Area);
    }

    [Fact]
    public void Settings_that_cannot_be_read_are_reported()
    {
        File.WriteAllText(Path.Combine(_folder, "settings.json"), "{");

        var window = new WindowModel(_server, _store, _world, _connection, Pen());

        Assert.Contains("pen settings", window.Notice, StringComparison.Ordinal);
        Assert.Contains("with finger taps and the iPad's buttons off", window.Notice, StringComparison.Ordinal);
    }

    [Fact]
    public void Add_iPad_waits_until_the_pen_was_still_for_2_s()
    {
        _world.LastInputUs = _world.NowMicros;
        _world.NowMicros += (2_000 * World.Ms) - 1;

        _window.AddDevice();
        Assert.Equal((WindowPage.Home, null), (_window.Page, _window.CodeText));
        Assert.Equal("The pen was just used. Put it down, wait two seconds, then try again.", _window.PenHint);
        Assert.False(_connection.IsOpen);

        _world.NowMicros += 1;
        _window.AddDevice();
        Assert.Equal((WindowPage.Code, null), (_window.Page, _window.PenHint));
    }

    [Fact]
    public void A_new_code_waits_for_the_pen_and_going_back_does_not()
    {
        _window.AddDevice();
        _world.NowMicros += 121_000 * World.Ms;
        Refresh();
        _world.LastInputUs = _world.NowMicros;

        _window.AddDevice();
        Assert.Equal(WindowPage.Expired, _window.Page);
        Assert.NotNull(_window.PenHint);

        _window.GoHome();
        Assert.Equal((WindowPage.Home, null), (_window.Page, _window.PenHint));
    }

    [Fact]
    public void Allow_waits_for_the_pen()
    {
        var client = Asked();
        _world.LastInputUs = _world.NowMicros;

        _window.Answer(allow: true);
        Refresh();
        Assert.Equal(WindowPage.Question, _window.Page);
        Assert.NotNull(_window.PenHint);
        Assert.Empty(client.Messages().OfType<Message.PairingKey>());

        _world.NowMicros += 2_000 * World.Ms;
        _window.Answer(allow: true);
        Assert.Equal((WindowPage.Saving, null), (_window.Page, _window.PenHint));
    }

    [Fact]
    public void Deny_does_not_wait_for_the_pen()
    {
        _ = Asked();
        _world.LastInputUs = _world.NowMicros;
        _window.Answer(allow: true);

        _window.Answer(allow: false);

        Assert.Equal((WindowPage.Home, null), (_window.Page, _window.PenHint));
        Assert.Equal(PairingStep.None, _server.Status.Pairing);
    }

    [Fact]
    public void Remove_waits_for_the_pen_before_and_after_its_confirmation()
    {
        Connect();
        Refresh();
        Assert.True(_window.MayRemove());
        _world.LastInputUs = _world.NowMicros;

        Assert.False(_window.MayRemove());
        Assert.NotNull(_window.PenHint);
        _window.Remove(_window.Devices[0]);
        Assert.Single(_store.Devices);
        Assert.True(_window.IsConnected);

        _world.NowMicros += 2_000 * World.Ms;
        Assert.True(_window.MayRemove());
        Assert.Null(_window.PenHint);
        _window.Remove(_window.Devices[0]);
        Assert.Empty(_store.Devices);
    }

    [Fact]
    public void A_pen_that_keeps_moving_cannot_stop_a_removal_after_a_pause()
    {
        Connect();
        Refresh();
        var device = _window.Devices[0];
        for (var i = 0; i < 5; i++)
        {
            _world.NowMicros += 1_000 * World.Ms;
            _world.LastInputUs = _world.NowMicros;
            Assert.False(_window.MayRemove());
        }

        Assert.Equal("The pen was just used. Press Pause, wait two seconds, then try again.", _window.PenHint);
        // The pen moved while the confirmation was open, and the answer was yes.
        _window.Remove(device);
        Assert.Equal(
            "iPad was NOT removed, because the pen was just used. Press Pause, wait two seconds, then try again.",
            _window.Notice);
        Assert.Single(_store.Devices);

        _window.SetPaused(true);
        _world.NowMicros += 2_000 * World.Ms;
        Assert.True(_window.MayRemove());
        _window.Remove(device);
        Assert.Equal((true, null), (_window.IsPaused, _window.Notice));
        Assert.Empty(_store.Devices);
    }

    [Fact]
    public void The_hint_goes_by_itself_once_the_pen_was_still_for_2_s()
    {
        _world.LastInputUs = _world.NowMicros;
        _window.AddDevice();

        _world.NowMicros += (2_000 * World.Ms) - 1;
        Refresh();
        Assert.NotNull(_window.PenHint);

        _world.NowMicros += 1;
        Refresh();
        Assert.Null(_window.PenHint);
    }

    [Fact]
    public void A_pen_that_cannot_be_lifted_shows_that_pairing_failed_not_that_the_code_expired()
    {
        _window.AddDevice();
        var client = Scan();
        _world.PenFails = true;

        Assert.Throws<InvalidOperationException>(() =>
            client.Send(_server, seq => new Message.DeviceName(seq, "My iPad")));
        _world.PenFails = false;
        Refresh();
        Assert.Equal(WindowPage.Failed, _window.Page);

        // The next code expires as usual.
        _window.AddDevice();
        _world.NowMicros += 121_000 * World.Ms;
        Refresh();
        Assert.Equal(WindowPage.Expired, _window.Page);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_click_that_waited_while_the_window_was_busy_counts_as_made_back_then(bool penUsed)
    {
        _network.OnListen = () =>
        {
            // The pen clicks something while Windows takes long to answer.
            if (penUsed)
                _world.LastInputUs = _world.NowMicros;
            _world.NowMicros += 3_000 * World.Ms;
        };
        _window.AddDevice();

        // The click that waited is handled only now.
        Assert.Equal(!penUsed, _window.MayRemove());

        _world.NowMicros += 3_000 * World.Ms;
        Assert.True(_window.MayRemove());
    }

    [Fact]
    public void The_pen_page_waits_by_the_same_rule_as_the_window()
    {
        _network.OnListen = () =>
        {
            _world.LastInputUs = _world.NowMicros;
            _world.NowMicros += 3_000 * World.Ms;
        };
        _window.AddDevice();
        _window.OpenPen();

        // 3 s after the input, but the click may have waited while the window was busy.
        _window.Pen.ChooseFeel(PenFeel.Firm);
        Assert.Equal(PenFeel.Normal, _window.Pen.Feel);
        Assert.NotNull(_window.Pen.PenHint);

        _world.NowMicros += 3_000 * World.Ms;
        _window.Refresh();
        Assert.Null(_window.Pen.PenHint);
        _window.Pen.ChooseFeel(PenFeel.Firm);
        Assert.Equal(PenFeel.Firm, _window.Pen.Feel);
    }

    [Fact]
    public void Pausing_does_not_wait_for_the_pen()
    {
        Connect();
        _world.LastInputUs = _world.NowMicros;
        _window.AddDevice();

        _window.SetPaused(true);

        Assert.Equal((true, null), (_window.IsPaused, _window.PenHint));
        Assert.Null(_server.Status.ConnectedKeyId);
    }

    /// <summary>One test for all pages, because a process can have only one WPF application.</summary>
    [Fact]
    public void Every_page_shows_its_texts_in_both_themes()
    {
        Exception? problem = null;
        var thread = new Thread(() =>
        {
            try
            {
                RenderPages();
            }
#pragma warning disable CA1031 // It is thrown again on the test's own thread.
            catch (Exception e)
#pragma warning restore CA1031
            {
                problem = e;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(problem);
    }

    private void RenderPages()
    {
        var app = new App();
        app.InitializeComponent();
        void Shows(string page, params string[] texts)
        {
            foreach (var isDark in new[] { false, true })
            {
#pragma warning disable WPF0001 // Setting the theme in code is experimental; the app itself only follows Windows.
                app.ThemeMode = isDark ? System.Windows.ThemeMode.Dark : System.Windows.ThemeMode.Light;
#pragma warning restore WPF0001
                // A new one each time: a change of theme only reaches content that is in an open window.
                var renderer = new PageRenderer(_window);
                var shown = renderer.Render($"{page}-{(isDark ? "dark" : "light")}");
                Assert.Equal(isDark, renderer.IsDark);
                Assert.Empty(renderer.Unreadable());
                Assert.All(texts, text => Assert.Contains(text, shown));
                Assert.Equal(page.StartsWith("home", StringComparison.Ordinal), shown.Contains("Add iPad"));
            }
        }

        Shows("home-empty", "Not connected", "None yet. Choose Add iPad to pair yours.", "Pause");
        WaitsOnTheHomePage(Shows);
        using (var release = new Connection(
            _server, _store, _world, _network.Parts(_server), p => _posted.Enqueue(() => { })))
        {
            // As a release builds it: without figures.
            var window = new WindowModel(_server, _store, _world, release, Pen());
            var texts = new PageRenderer(window).Render("home-no-delay");
            Assert.DoesNotContain("Network", texts);
            Assert.DoesNotContain("Start again", texts);
        }

        _delay.Record(0, 4_000, 0, 1_000, 7_000);
        _window.Refresh();
        Shows(
            "home-delay", "Delay", "Stage", "p95", "Network (slowest)", "Total", "Start again", "Save to a file",
            "Open folder");
        _window.SaveDelay();
        Shows("home-delay-saved", "Saved delay-20261222-153012.txt in Umbrapen's folder.");
        // Keyboard and screen reader: each row can be reached and says what it shows.
        var table = new PageRenderer(_window);
        _ = table.Render("home-delay-rows");
        var rows = table.All<ListBoxItem>().ToList();
        Assert.Equal(9, rows.Count);
        Assert.All(rows, row => Assert.True(row.Focusable));
        Assert.StartsWith(
            "Network, the slowest stage", AutomationProperties.GetName(rows[4]), StringComparison.Ordinal);
        _delay.Reset();
        _window.Refresh();
        _network.Network = new HomeNetwork.NotPrivate();
        _window.AddDevice();
        Shows("home-public", _window.Notice!, "Open network settings");
        _network.Network = new HomeNetwork.Found(TestNetwork.Home);
        _window.AddDevice();
        Shows("code", "Scan this with your iPad", "Works for another 120 seconds", "Cancel");
        _world.NowMicros += 121_000 * World.Ms;
        Refresh();
        Shows("expired", "The code has expired", "Show a new code");
        // What a click with the pen shows, on each page that has such a button.
        void ShowsHint(string page, Action click, string how = "Put it down")
        {
            _world.LastInputUs = _world.NowMicros;
            click();
            Shows(page, $"The pen was just used. {how}, wait two seconds, then try again.");
            _world.LastInputUs = null;
        }

        ShowsHint("expired-pen", _window.AddDevice);

        var client = Asked();
        Shows("question", "Allow this iPad to control the pen?", "My iPad", "Allow", "Deny");
        ShowsHint("question-pen", () => _window.Answer(allow: true));
        _window.Answer(allow: true);
        Shows("saving", "Pairing…");
        var key = client.Messages().OfType<Message.PairingKey>().Single();
        client.Send(_server, seq => new Message.PairingKeyAck(seq, key.KeyId));
        Refresh();
        Shows("paired", "Your iPad is paired", "My iPad can now control the pen.", "Done");

        _window.GoHome();
        Connect();
        Refresh();
        Shows("home", "Connected: iPad", "Connected", "My iPad", "Remove");
        ShowsHint("home-pen", _window.AddDevice);
        ShowsHint("home-pen-remove", () => _window.MayRemove(), "Press Pause");
        _window.SetPaused(true);
        _window.Report("Another program uses Ctrl+Alt+P, so that shortcut doesn't pause the pen.");
        Shows("home-paused", "Paused", "Resume");
        _window.SetPaused(false);
        client = Asked();
        client.Send(_server, seq => new Message.Bye(seq, 1));
        Refresh();
        Shows("failed", "That didn't work", "Back");
        ShowsHint("failed-pen", _window.AddDevice);

        _window.GoHome();
        _window.OpenPen();
        Shows(
            "pen", "Pen", "Feel", "Soft", "Normal", "Firm", "Custom", PenModel.NormalHelp, "Every touch draws.",
            "Full pressure at the hardest press.", "Drawing area",
            "Drag it, or use the arrow keys. Hold Shift to resize.", "The iPad covers the whole screen.",
            "Whole screen", "Half size", "Quarter size", "Fill the iPad", "Connect the iPad first.", "Finger taps",
            "Undo and redo by finger taps",
            "Tap the iPad with two fingers to undo, with three to redo. The keys go to the program in front.",
            "Reset pen settings", "Changes to the pen start with your next stroke.", "Back");
        FillsTheConnectedIPad();
        _window.Pen.ChooseFeel(PenFeel.Firm);
        _window.Pen.ChooseSize(0.5);
        _window.Pen.Move(0.2, -0.1);
        Shows("pen-area", PenModel.FirmHelp, _window.Pen.AreaText);
        UsesThePenControls();
        EscapesADrag();
        ChangesTheCurve();
        KeepsCornerHandlesApart();
        SaysAFailedSave();
        TheRealWindowIsKeptOutWhileTheCodeShows();
        SaysThatOthersMaySeeTheCode();
        _window.OpenPen();
        RefusesThePenOnThePenPage();
        ShowsHint("pen-pen", () => _window.Pen.ChooseSize(0.25));
        _window.Refresh();
#if DEBUG
        AsksToMirror(Shows, ShowsHint);
        AMirroringRunNeverLetsTheWindowBackIn();
#endif
        Assert.False(app.HasAgent);
        Assert.DoesNotContain(true, app.Windows.OfType<System.Windows.Window>().Select(w => w.IsVisible));
        app.Shutdown();
    }

#if DEBUG
    /// <summary>The button, the question and the sign of mirroring, which only the start option brings.</summary>
    private void AsksToMirror(Action<string, string[]> shows, Action<string, Action, string> showsHint)
    {
        const string button = "Show the main monitor on the iPad";
        _window.GoHome();
        Assert.DoesNotContain(button, new PageRenderer(_window).Render("home-no-mirroring"));
        Enable<MadeUpPictures>();
        _window.SetPauseShortcut(works: true);
        _server.Disconnect(ByeReason.None);
        for (var i = 0; i < 20; i++)
            _server.Tick();
        var client = new TestClient([.. Enumerable.Repeat((byte)7, 16)], new byte[32]);
        _clients.Add(client);
        _world.Activate(_server, client);
        client.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, default, 1024, 768));
        _window.Refresh();
        shows("home-mirroring", [button]);

        AsksOnlyInAWindowThatNoPictureHolds();
        shows("mirror-question",
        [
            "Show the main monitor on \"iPad\"?",
            "Whoever holds that iPad sees everything in the drawing area: messages, notifications, passwords you make visible.",
            "The drawing area is the whole monitor: 1920 × 1080 pixels.",
            "With the pen they can control this PC and type on it.",
            "It ends after 30 minutes, after 2 minutes without the pen touching, or when you press Ctrl+Alt+P.",
            "What was seen, done or installed by then stays.",
            "This test page isn't protected against someone who tampers with your network. They could see everything and control this PC too.",
            "This test version sends only made-up pictures, not your screen.",
            "Show the monitor", "Cancel",
        ]);
        // The question says what the source says about itself, and nothing else.
        Enable<OtherPictures>();
        var other = new PageRenderer(_window).Render("mirror-question-other");
        Assert.Contains(OtherPictures.WhatItShows, other);
        Assert.DoesNotContain(other, text => text.Contains("made-up", StringComparison.Ordinal));
        Enable<ScreenPictures>();
        TheQuestionSaysFirstWhatIsShown();
        Enable<MadeUpPictures>();
        var page = new PageRenderer(_window);
        _ = page.Render("mirror-question-early");
        var buttons = page.All<Button>().ToList();
        Assert.Equal(["Show the monitor", "Cancel"], buttons.Select(b => b.Content));
        // Greyed out for two seconds. Neither is Enter's button; the focused one is Cancel, which is also Escape's.
        Assert.Equal([false, true], buttons.Select(b => b.IsEnabled));
        Assert.Equal([false, false], buttons.Select(b => b.IsDefault));
        Assert.Equal([false, true], buttons.Select(b => b.IsCancel));

        TwoSecondsPass();
        _ = page.Render("mirror-question-late");
        Assert.All(buttons, b => Assert.True(b.IsEnabled));
        showsHint("mirror-question-pen", () => _window.AnswerMirroring(show: true), "Put it down");
        Click(buttons[0]);
        Assert.True(_window.IsMirroring);
        Assert.False(_server.IsMirroring);

        // What Windows says about the real window, which stays hidden here, so only that much is made up.
        var isShown = false;
        var sign = new MirrorSign(_window, window => SignWindow.Read(window) with { IsVisible = isShown });
        SignStaysOnTheMainMonitor(sign);
        // The offer waited for the drawing, and a sign that is drawn but hidden is none.
        Assert.False(_server.IsMirroring);
        isShown = true;
        DrainUntil(() => _server.IsMirroring);
        Assert.Equal(WindowPage.Home, _window.Page);
        ClosingTheSignIsAStop(sign);

        MirrorAgain();
        // A regular look finds it gone, before anything puts it back.
        _ = MoveAway(new WindowInteropHelper(sign).Handle);
        DrainUntil(() => !_window.IsMirroring);
        Assert.Contains("wasn't on the main monitor", _window.Notice, StringComparison.Ordinal);

        MirrorAgain();
        SignStopsIt();

        void MirrorAgain()
        {
            TwoSecondsPass();
            _window.KeepsOutOfCaptures = () => true;
            _window.AskToMirror();
            TwoSecondsPass();
            _window.AnswerMirroring(show: true);
            _window.SignLooked(SignFault.None);
            Assert.True(_server.IsMirroring);
        }

        void Enable<TSource>()
            where TSource : class, INamedPictureSource =>
            _server.EnableMirroring<TSource>(
                _ => throw new InvalidOperationException("No pictures here."), () => _world.Reach);

        void TwoSecondsPass()
        {
            for (var i = 0; i < 20; i++)
            {
                _world.NowMicros += 100 * World.Ms;
                var now = (ulong)_world.NowMicros;
                client.Send(_server, seq => new Message.Pong(seq, now, now, now));
                _server.Tick();
            }

            _window.Refresh();
        }
    }

    /// <summary>The main window gets a handle here, as Windows needs one, but nothing shows it.</summary>
    private void AsksOnlyInAWindowThatNoPictureHolds()
    {
        var main = new MainWindow(_window);
        _window.AskToMirror();
        Assert.Contains("wouldn't keep this window out", _window.Notice, StringComparison.Ordinal);
        Assert.Equal(WindowPage.Home, _window.Page);

        var handle = new WindowInteropHelper(main).EnsureHandle();
        // From the first moment, not only once somebody asks: WDA_EXCLUDEFROMCAPTURE, winuser.h.
        Assert.True(GetWindowDisplayAffinity(handle, out var affinity));
        Assert.Equal(0x11u, affinity);
        _window.AskToMirror();
        Assert.Null(_window.Notice);
        Assert.Equal(WindowPage.MirrorQuestion, _window.Page);
        Assert.False(main.IsVisible);
        main.IsQuitting = true;
        main.Close();
    }

    /// <summary>The sign's window exists here, but nothing shows it.</summary>
    private static void SignStaysOnTheMainMonitor(MirrorSign sign)
    {
        var window = new WindowInteropHelper(sign).EnsureHandle();
        // WM_DISPLAYCHANGE, and WM_DPICHANGED, which brings the window's new edges.
        foreach (var message in new uint[] { 0x007E, 0x02E0 })
        {
            var gone = MoveAway(window);
            _ = SendMessage(window, message, (96 << 16) | 96, ref gone);
            Drain();
            IsOnTheMainMonitor(window);
        }

        // What WPF calls once the sign has been drawn, wherever it was until then.
        _ = MoveAway(window);
        typeof(System.Windows.Window).GetMethod("OnContentRendered", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(sign, [EventArgs.Empty]);
        IsOnTheMainMonitor(window);
        Assert.False(sign.IsVisible);
    }

    /// <summary>To where a monitor was that is gone.</summary>
    private static Edges MoveAway(nint window)
    {
        const uint moveOnly = 0x0001 | 0x0004 | 0x0010; // SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE
        Assert.True(SetWindowPos(window, 0, 30_000, 20_000, 0, 0, moveOnly));
        Assert.True(GetWindowRect(window, out var gone));
        Assert.Equal((30_000, 20_000), (gone.Left, gone.Top));
        return gone;
    }

    // The main monitor begins at 0, 0.
    private static void IsOnTheMainMonitor(nint window)
    {
        Assert.True(GetWindowRect(window, out var now));
        Assert.Equal((MirrorSign.LeftOf(0, GetSystemMetrics(0), now.Right - now.Left), 0), (now.Left, now.Top));
    }

    private void ClosingTheSignIsAStop(MirrorSign sign)
    {
        sign.Close();
        Drain();

        Assert.False(_server.IsMirroring);
        Assert.False(_window.IsMirroring);
        Assert.True(_window.IsConnected);
    }

    /// <summary>Runs what waits for this thread.</summary>
    private static void Drain() =>
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

    /// <summary>Lets the sign's timer run until it has done its work.</summary>
    private static void DrainUntil(Func<bool> condition)
    {
        var from = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            Assert.InRange(from.Elapsed.TotalSeconds, 0, 10);
            Drain();
            Thread.Sleep(10);
        }
    }

    /// <summary>The sign is only drawn into a picture here: nothing opens it.</summary>
    private void SignStopsIt()
    {
        var sign = new MirrorSign(_window);
        // Never the focus, never a place in the taskbar, always on top.
        Assert.Equal(
            (false, false, true, false),
            (sign.ShowActivated, sign.ShowInTaskbar, sign.Topmost, sign.Focusable));
        var content = (UIElement)sign.Content;
        sign.Content = null;
        var texts = new PageRenderer(content).Render("mirror-sign");
        Assert.Contains("iPad sees this screen.", texts);
        Assert.Contains("Stop (Ctrl+Alt+P)", texts);
        var stop = Descendants(content).OfType<Button>().Single();
        Assert.False(stop.Focusable);

        Click(stop);

        Assert.False(_window.IsMirroring);
        Assert.True(_window.IsConnected);
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    [Theory]
    [InlineData(0, 1920, 400, 760)]
    [InlineData(0, 1280, 400, 440)]
    [InlineData(-2560, 2560, 400, -1480)]
    [InlineData(0, 300, 400, 0)]
    public void The_sign_is_in_the_middle_of_its_monitor_and_never_left_of_it(
        int monitorLeft, int monitorWidth, int signWidth, int left) =>
        Assert.Equal(left, MirrorSign.LeftOf(monitorLeft, monitorWidth, signWidth));

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint window, out Edges edges);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint SendMessage(nint window, uint message, nint kind, ref Edges edges);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int GetSystemMetrics(int index);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Edges(int Left, int Top, int Right, int Bottom);

    /// <summary>That it is the real screen has to be seen without scrolling, also in the smallest window.</summary>
    private void TheQuestionSaysFirstWhatIsShown()
    {
        // MinWidth and MinHeight of the window, less Windows' own frame and title bar.
        var page = new PageRenderer(_window, width: 344, height: 480);
        _ = page.Render("mirror-question-smallest");
        var texts = page.All<TextBlock>().Where(text => text.Text.Length > 0).ToList();
        var title = texts.FindIndex(text => text.Text == _window.MirrorTitle);
        var shown = texts[title + 1];
        Assert.Equal(ScreenPictures.WhatItShows, shown.Text);
        Assert.Equal(FontWeights.SemiBold, shown.FontWeight);
        // Not in the muted colour.
        Assert.Equal(((SolidColorBrush)texts[title].Foreground).Color, ((SolidColorBrush)shown.Foreground).Color);
        AssertInView();

        // The longest name that an iPad may give itself (spec-v0: 64 bytes).
        texts[title].Text = $"Show the main monitor on \"{new string('W', 64)}\"?";
        _ = page.Render("mirror-question-smallest-long-name");
        AssertInView();

        void AssertInView()
        {
            var scroller = page.All<ScrollViewer>().Single(viewer => shown.IsDescendantOf(viewer));
            Assert.Equal(0, scroller.VerticalOffset);
            Assert.InRange(page.BottomOf(shown), 1, page.BottomOf(scroller));
        }
    }

    /// <summary>A source that shows something else, as the real screen will.</summary>
    private sealed class OtherPictures : INamedPictureSource
    {
        public static string WhatItShows => "Something else entirely.";

        public bool Draw(long nowUs, out PictureLoss? loss)
        {
            loss = null;
            return false;
        }

        public bool TryCompress(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg) =>
            throw new InvalidOperationException("No pictures here.");

        public void Clear()
        {
        }

        public void Dispose()
        {
        }
    }
#endif

    /// <summary>What a screen reader and the keyboard can reach on the pen page.</summary>
    private void UsesThePenControls()
    {
        var renderer = new PageRenderer(_window);
        _ = renderer.Render("pen-controls");

        var feels = renderer.All<RadioButton>().ToList();
        Assert.Equal(
            ["Soft feel", "Normal feel", "Firm feel", "Custom feel"], feels.Select(AutomationProperties.GetName));
        var soft = new RadioButtonAutomationPeer(feels[0]);
        ((ISelectionItemProvider)soft).Select();
        Assert.Equal(PenFeel.Soft, _window.Pen.Feel);
        Assert.Equal([true, false, false, false], feels.Select(f => f.IsChecked == true));

        var frame = Assert.Single(renderer.All<Thumb>(), t => t.Name == "FrameThumb");
        Assert.Equal(_window.Pen.AreaText, AutomationProperties.GetName(frame));
        Assert.Contains("Arrow keys", AutomationProperties.GetHelpText(frame), StringComparison.Ordinal);
    }

    /// <summary>The pressure curve's controls, as the mouse, the keyboard and a screen reader use them.</summary>
    private void ChangesTheCurve()
    {
        var pen = _window.Pen;
        pen.Reset();
        var renderer = new PageRenderer(_window);
        _ = renderer.Render("pen-curve-normal");
        var line = Assert.Single(renderer.All<Thumb>(), t => t.Name == "CurveThumb");
        Assert.True(line.Focusable && line.IsTabStop);
        Assert.Equal(pen.CurveText, AutomationProperties.GetName(line));
        Assert.Contains("Enter adds a point", AutomationProperties.GetHelpText(line), StringComparison.Ordinal);
        var view = Assert.Single(renderer.All<CurveView>());

        // Far from the line, a press is no hold.
        line.RaiseEvent(new DragStartedEventArgs(60, 20));
        line.RaiseEvent(new DragDeltaEventArgs(5, -36));
        line.RaiseEvent(new DragCompletedEventArgs(5, -36, canceled: false));
        Assert.Equal((PenFeel.Normal, 0), (pen.Feel, pen.Handles.Count));

        // The middle of the picture, 36 of its 144 units up: a quarter more pressure.
        line.RaiseEvent(new DragStartedEventArgs(152, 80));
        line.RaiseEvent(new DragDeltaEventArgs(3, -20));
        line.RaiseEvent(new DragDeltaEventArgs(5, -36));
        Assert.True(view.IsHeld);
        Assert.Equal(PenFeel.Normal, _applied[^1].Feel);
        line.RaiseEvent(new DragCompletedEventArgs(5, -36, canceled: false));
        Assert.Equal(0.75f, _applied[^1].Curve.Apply(0.5f + (5 / 288f)), 0.001f);
        Assert.Equal(PenFeel.Custom, _applied[^1].Feel);

        // Escape gives a drag up, and the Back button doesn't see it.
        var kept = pen.Curve;
        line.RaiseEvent(new DragStartedEventArgs(8 + (0.8 * 288), 8 + ((1 - kept.Apply(0.8f)) * 144)));
        line.RaiseEvent(new DragDeltaEventArgs(0, 10));
        Assert.Equal(2, pen.Handles.Count);
        var escape = KeyDown(Key.Escape, Keyboard.PreviewKeyDownEvent);
        line.RaiseEvent(escape);
        Assert.True(escape.Handled);
        Assert.False(pen.IsDraggingCurve);
        Assert.Equal(kept, pen.Curve);

        // So does losing the mouse, to another window for one.
        line.RaiseEvent(new DragStartedEventArgs(8 + (0.8 * 288), 8 + ((1 - kept.Apply(0.8f)) * 144)));
        line.RaiseEvent(new DragDeltaEventArgs(0, 10));
        Assert.NotEqual(kept, pen.Curve);
        line.RaiseEvent(new DragCompletedEventArgs(0, 10, canceled: true));
        Assert.Equal((false, kept, kept), (pen.IsDraggingCurve, pen.Curve, _applied[^1].Curve));
        UsesTheCurvePoints(renderer, line);

        var ends = renderer.All<Slider>().ToList();
        Assert.Equal(2, ends.Count);
        Assert.All(ends, end => Assert.NotEmpty(AutomationProperties.GetName(end)));
        ((IRangeValueProvider)new SliderAutomationPeer(ends[0])).SetValue(10);
        ((IRangeValueProvider)new SliderAutomationPeer(ends[1])).SetValue(80);
        Assert.Equal((0.1f, 0.8f), (_applied[^1].Curve.Start, _applied[^1].Curve.End));

        // Dragged with the slider's own thumb, and it counts at the end only.
        var grip = Descendants(ends[0]).OfType<Thumb>().Single();
        grip.RaiseEvent(new DragStartedEventArgs(0, 0));
        ends[0].Value = 20;
        Assert.Equal((0.2f, 0.1f), (pen.Curve.Start, _applied[^1].Curve.Start));
        grip.RaiseEvent(new DragCompletedEventArgs(0, 0, canceled: false));
        Assert.Equal(0.2f, _applied[^1].Curve.Start);

        // The iPad's pen moves no slider, but its pressure shows, on the line.
        Assert.Null(view.DotPlace);
        _world.LastInputUs = _world.NowMicros;
        _pressing = 0.9f;
        pen.RefreshPressing();
        ends[0].Value = 5;
        Assert.Equal((20, 0.2f), (ends[0].Value, _applied[^1].Curve.Start));
        var shown = renderer.Render("pen-curve-dot");
        Assert.Contains(pen.StartText, shown);
        Assert.Contains(pen.EndText, shown);
        Assert.Contains(PenModel.CustomHelp, shown);
        Assert.Equal((0.9 * 288, 0), (Math.Round(view.DotPlace!.Value.X, 1), view.DotPlace.Value.Y));
        _pressing = null;
        pen.RefreshPressing();
        Assert.Null(view.DotPlace);
        _world.LastInputUs = null;
        _window.Refresh();
        pen.Reset();
    }

    /// <summary>One point is on the line. Each of them is a control of its own.</summary>
    private void UsesTheCurvePoints(PageRenderer renderer, Thumb line)
    {
        var pen = _window.Pen;
        Assert.Contains(pen.PointHint, renderer.Render("pen-curve-point"));
        var view = Assert.Single(renderer.All<CurveView>());
        var point = Assert.Single(Points());
        Assert.True(point.Focusable && point.IsTabStop);
        Assert.Equal(pen.Handles[0].Text, AutomationProperties.GetName(point));
        Assert.Contains("Delete removes it", AutomationProperties.GetHelpText(point), StringComparison.Ordinal);
        Assert.InRange(point.ActualWidth, 24, 48);
        IsOnTheLine(point);

        // Its own thumb moves with the mouse, so two steps of 10 make 20.
        var before = pen.Handles[0].Up;
        point.RaiseEvent(new DragStartedEventArgs(12, 12));
        point.RaiseEvent(new DragDeltaEventArgs(0, 10));
        point.RaiseEvent(new DragDeltaEventArgs(0, 10));
        point.RaiseEvent(new DragCompletedEventArgs(0, 20, canceled: false));
        Assert.Equal(before - (20 / 144.0), pen.Handles[0].Up, 0.0001);
        Assert.Equal(pen.Curve, _applied[^1].Curve);
        _ = renderer.Render("pen-curve-point");
        IsOnTheLine(point);

        // Losing the mouse puts the point back.
        var kept = pen.Curve;
        point.RaiseEvent(new DragStartedEventArgs(12, 12));
        point.RaiseEvent(new DragDeltaEventArgs(0, 10));
        Assert.NotEqual(kept, pen.Curve);
        point.RaiseEvent(new DragCompletedEventArgs(0, 10, canceled: true));
        Assert.Equal((false, kept, kept), (pen.IsDraggingCurve, pen.Curve, _applied[^1].Curve));

        // The keys act on the point that has the keyboard, and Enter on the line adds one.
        pen.SelectPoint(-1);
        point.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, null, point)
        {
            RoutedEvent = Keyboard.GotKeyboardFocusEvent,
        });
        Assert.Equal(0, pen.SelectedPoint);
        before = pen.Handles[0].Up;
        Press(point, Key.Up);
        point.RaiseEvent(KeyDown(Key.Up, Keyboard.KeyUpEvent));
        Assert.Equal(before + 0.02, pen.Handles[0].Up, 0.0001);
        Assert.Equal(pen.Curve, _applied[^1].Curve);
        Press(line, Key.Enter);
        Press(line, Key.Insert);
        _ = renderer.Render("pen-curve-points");
        Assert.Equal(3, Points().Count);
        Assert.All(Points(), IsOnTheLine);
        Assert.Equal(pen.Handles.Select(h => h.Text), Points().Select(AutomationProperties.GetName));

        // The iPad's pen can't remove one, and the mouse and the keyboard can.
        _world.LastInputUs = _world.NowMicros;
        RightClick(Points()[1]);
        Press(Points()[1], Key.Delete);
        Assert.Equal(3, pen.Handles.Count);
        _world.LastInputUs = null;
        var last = pen.Handles[2].Right;
        RightClick(Points()[1]);
        Assert.Equal((2, last), (pen.Handles.Count, pen.Handles[1].Right));
        Press(Points()[1], Key.Delete);
        Assert.Equal(pen.Curve, _applied[^1].Curve);
        Assert.Single(pen.Handles);

        List<Thumb> Points() => [.. renderer.All<Thumb>().Where(t => t.DataContext is CurveHandle)];

        void IsOnTheLine(Thumb thumb)
        {
            var middle = thumb.TranslatePoint(new Point(thumb.ActualWidth / 2, thumb.ActualHeight / 2), view);
            Assert.Equal((1 - pen.Curve.Apply((float)(middle.X / 288))) * 144, middle.Y, 0.01);
        }

        static void Press(Thumb thumb, Key key)
        {
            var down = KeyDown(key, Keyboard.KeyDownEvent);
            thumb.RaiseEvent(down);
            Assert.True(down.Handled);
        }

        static void RightClick(Thumb thumb) => thumb.RaiseEvent(
            new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right)
            {
                RoutedEvent = Mouse.MouseUpEvent,
            });
    }

    private static KeyEventArgs KeyDown(Key key, RoutedEvent how) =>
        new(Keyboard.PrimaryDevice, new NoSource(), 0, key) { RoutedEvent = how };

    /// <summary>A drag as the frame's thumb reports it, given up with Escape.</summary>
    private void EscapesADrag()
    {
        _window.Pen.ChooseSize(0.5);
        var renderer = new PageRenderer(_window);
        _ = renderer.Render("pen-drag");
        var frame = Assert.Single(renderer.All<Thumb>(), t => t.Name == "FrameThumb");
        var shown = (Grid)frame.Parent;
        // A glide that a size button left running.
        shown.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(0, 1, new Duration(TimeSpan.FromHours(1))));

        frame.RaiseEvent(new DragStartedEventArgs(0, 0));
        frame.RaiseEvent(new DragDeltaEventArgs(30, 0));
        Assert.False(shown.HasAnimatedProperties);
        Assert.NotEqual(DrawingArea.Centred(0.5), _window.Pen.Area);
        // Escape works whoever uses the pen.
        _world.LastInputUs = _world.NowMicros;

        var escape = new KeyEventArgs(Keyboard.PrimaryDevice, new NoSource(), 0, Key.Escape)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent,
        };
        frame.RaiseEvent(escape);

        // Handled, so the Back button, which Escape also presses, never sees it.
        Assert.True(escape.Handled);
        Assert.Equal(WindowPage.Pen, _window.Page);
        Assert.False(_window.Pen.IsDragging);
        Assert.Equal(DrawingArea.Centred(0.5), _window.Pen.Area);
        // What the mouse still reports changes nothing.
        frame.RaiseEvent(new DragDeltaEventArgs(30, 0));
        Assert.Equal(DrawingArea.Centred(0.5), _window.Pen.Area);

        // Without a drag, Escape is the Back button's.
        var back = new KeyEventArgs(Keyboard.PrimaryDevice, new NoSource(), 0, Key.Escape)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent,
        };
        frame.RaiseEvent(back);
        Assert.False(back.Handled);
        _world.LastInputUs = null;
    }

    /// <summary>A radio button checks itself when pressed, so a refused one has to be put back.</summary>
    private void RefusesThePenOnThePenPage()
    {
        _window.Pen.ChooseFeel(PenFeel.Normal);
        var renderer = new PageRenderer(_window);
        _ = renderer.Render("pen-refused");
        var feels = renderer.All<RadioButton>().ToList();
        var scroll = Assert.Single(renderer.All<ScrollViewer>(), s => s.Content is PenPage);
        scroll.ScrollToEnd();
        scroll.UpdateLayout();
        Assert.NotEqual(0, scroll.VerticalOffset);
        _world.LastInputUs = _world.NowMicros;

        // What a click, the Space key and a screen reader all come to.
        ((ISelectionItemProvider)new RadioButtonAutomationPeer(feels[2])).Select();
        var shown = renderer.Render("pen-refused").ToList();

        Assert.Equal(PenFeel.Normal, _window.Pen.Feel);
        Assert.Equal([false, true, false, false], feels.Select(f => f.IsChecked == true));
        // At the top of the page, which scrolls there, and read out.
        Assert.Equal(0, scroll.VerticalOffset);
        Assert.InRange(shown.IndexOf(PenGuard.PutItDown), 0, shown.IndexOf("Feel") - 1);
        var hint = Assert.Single(renderer.All<TextBlock>(), t => t.Text == PenGuard.PutItDown);
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(hint));
        _world.LastInputUs = null;
        _window.Refresh();
        Assert.DoesNotContain(PenGuard.PutItDown, renderer.Render("pen-refused"));
    }

    /// <summary>On a monitor standing upright, a quarter is narrower than two handles of the full size.</summary>
    private void KeepsCornerHandlesApart()
    {
        var pen = new PenModel(
            Path.Combine(_folder, "upright.json"), new PenRegion(0, 0, 1080, 1920), _ => { },
            new PenGuard(_world, () => null), runSave: save => save());
        pen.ChooseSize(0.25);
        var page = new PenPage { DataContext = pen };
        page.Measure(new Size(368, 700));
        page.Arrange(new Rect(0, 0, 368, 700));
        page.UpdateLayout();

        var corners = Descendants(page).OfType<Thumb>().Where(t => t.Tag is string).ToList();

        Assert.Equal(4, corners.Count);
        Assert.All(corners, c => Assert.InRange(c.ActualWidth, 1, pen.FrameWidth / 2.5));
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var inner in Descendants(child))
                yield return inner;
        }
    }

    /// <summary>A save that fails is said in a live region, which a screen reader reads out.</summary>
    private void SaysAFailedSave()
    {
        var blocked = Path.Combine(_folder, "settings.json.new");
        Directory.CreateDirectory(blocked);
        _window.Pen.ChooseFeel(PenFeel.Firm);
        var renderer = new PageRenderer(_window);
        _ = renderer.Render("pen-problem");

        var problem = Assert.Single(renderer.All<TextBlock>(), t => t.Text == _window.Pen.Problem);
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(problem));

        _window.GoHome();
        _window.Refresh();
        Assert.Contains(_window.Pen.Problem, new PageRenderer(_window).Render("home-save-problem"));
        _window.OpenPen();
        Directory.Delete(blocked);
    }

    /// <summary>Lets a key event be made without a window.</summary>
    private sealed class NoSource : PresentationSource
    {
        public override Visual RootVisual { get; set; } = null!;

        public override bool IsDisposed => false;

        protected override CompositionTarget GetCompositionTargetCore() => null!;
    }

    /// <summary>The real button: off without an iPad, and it fills the one that said its size.</summary>
    private void FillsTheConnectedIPad()
    {
        // Tall enough for the buttons, which are further down than the window shows at first.
        var renderer = new PageRenderer(_window, height: 1300);
        _ = renderer.Render("pen-no-ipad");
        var fill = renderer.All<Button>().Single(b => b.Content is "Fill the iPad");
        Assert.False(fill.IsEnabled);
        // The iPad that was paired on the home page.
        var client = new TestClient([.. Enumerable.Repeat((byte)7, 16)], new byte[32]);
        _clients.Add(client);
        _world.Activate(_server, client);
        client.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, default, 1024, 768));
        Refresh();

        var texts = renderer.Render("pen-ipad-connected");

        Assert.True(fill.IsEnabled);
        Assert.DoesNotContain("Connect the iPad first.", texts);
        Click(fill);
        Assert.Equal(new DrawingArea(0.125, 0, 0.75, 1), _window.Pen.Area);
        _ = renderer.Render("pen-filled");

        // As the test found it.
        _server.Disconnect(ByeReason.None);
        _window.Pen.Reset();
        Refresh();
    }

    private PenModel Pen() => new(
        Path.Combine(_folder, "settings.json"), new PenRegion(0, 0, 1920, 1080), settings =>
        {
            _applied.Add(settings);
            _pausedAtApply.Add(_server.Status.IsPaused);
            _pairingAtApply.Add(_server.Status.Pairing);
        }, new PenGuard(_world, () => _server.Status.LastPenInputUs), runSave: save => save(),
        pressing: () => _pressing, surface: () => _server.Status.ConnectedSurface);

    /// <summary>A few tenths of a second go by in the window.</summary>
    private void Refresh()
    {
        while (_posted.TryDequeue(out var action))
            action();
        _window.Refresh();
    }

    private string DelayFolder => Path.Combine(_folder, "delay");

    /// <summary>A clock on the wall that stands still.</summary>
    private sealed class StoppedTime : TimeProvider
    {
        public Action? OnAsked { get; set; }

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow()
        {
            OnAsked?.Invoke();
            return new DateTimeOffset(2026, 12, 22, 15, 30, 12, TimeSpan.Zero);
        }
    }

    /// <summary>An iPad that read the code from the window.</summary>
    private TestClient Client()
    {
        var content = Base64Url.DecodeFromChars(_window.CodeText.AsSpan(_window.CodeText!.IndexOf('#') + 1));
        var client = new TestClient(content[1..17], content[17..]);
        _clients.Add(client);
        return client;
    }

    private TestClient Scan()
    {
        var client = Client();
        client.Shake(_server);
        return client;
    }

    private TestClient Asked()
    {
        _window.AddDevice();
        var client = Scan();
        client.Send(_server, seq => new Message.DeviceName(seq, "My iPad"));
        client.Received.Clear();
        Refresh();
        _world.NowMicros += 500 * World.Ms;
        return client;
    }

    /// <summary>An iPad was allowed and has its key, but hasn't connected with it yet.</summary>
    private Message.PairingKey Paired()
    {
        var client = Asked();
        _window.Answer(allow: true);
        Refresh();
        var key = client.Messages().OfType<Message.PairingKey>().Single();
        client.Send(_server, seq => new Message.PairingKeyAck(seq, key.KeyId));
        Refresh();
        return key;
    }

    private void ConnectWith(Message.PairingKey key)
    {
        var client = new TestClient(key.KeyId.ToArray(), key.Key.ToArray());
        _clients.Add(client);
        _world.Activate(_server, client);
    }

    private TestClient Connect()
    {
        byte[] keyId = [.. Enumerable.Repeat((byte)7, 16)];
        Assert.True(((IDeviceKeys)_store).TryAdd(keyId, new byte[32], "iPad"));
        var client = new TestClient(keyId, new byte[32]);
        _clients.Add(client);
        _world.Activate(_server, client);
        return client;
    }
}
