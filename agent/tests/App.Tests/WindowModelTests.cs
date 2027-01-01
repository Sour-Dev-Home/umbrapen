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
#if DEBUG
    private readonly DelayStats _delay = new();
    private readonly MirrorTimings _mirror = new();
    private readonly StoppedTime _time = new();
#endif
    private readonly List<string> _opened = [];
    private readonly Connection _connection;
    private readonly WindowModel _window;

    public WindowModelTests()
    {
        _store = DeviceStore.Open(Path.Combine(_folder, "devices.dat"), TimeProvider.System);
        var prompt = new PostedPrompt(_posted.Enqueue);
        _server = new SessionServer(_store, _world, prompt, _world, _world);
        _connection = new Connection(
            _server, _store, _world, _network.Parts(_server), p => _posted.Enqueue(() => _window!.Explain(p)));
        _log = new EventLog(LogPath, _logTime, fileLimit: TimeSpan.FromSeconds(10));
        _server.Happened = _log.Add;
        _server.Watch = new StrokeWatch(_log.AddLost, _ => { });
#if DEBUG
        var figures = new DelayModel(_delay, new DelayFiles(DelayFolder, _time, _opened.Add), mirror: _mirror);
        _window = new WindowModel(_server, _store, _world, _connection, Guard(), figures, Report())
#else
        _window = new WindowModel(_server, _store, _world, _connection, Guard(), Report())
#endif
        {
            StartOutside = StartNothing,
        };
        prompt.Window = _window;
        _window.PropertyChanged += (_, changed) =>
        {
            if (changed.PropertyName == nameof(WindowModel.Page))
                LookForThePage();
        };
        Refresh();
    }

    public void Dispose()
    {
        _world.PenFails = false;
        _server.Dispose();
        _connection.Dispose();
        _store.Dispose();
        _log.Dispose();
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
    public void The_first_page_is_back_when_the_new_iPad_connects()
    {
        var key = Paired();
        Assert.Equal(WindowPage.Paired, _window.Page);

        ConnectWith(key);
        Refresh();
        Assert.Equal(WindowPage.Home, _window.Page);
    }

    [Fact]
    public void Another_iPad_that_has_the_pen_does_not_bring_the_first_page_back()
    {
        Connect();
        Refresh();

        var key = Paired();
        Refresh();
        Assert.True(_window.IsConnected);
        Assert.Equal(WindowPage.Paired, _window.Page);

        _server.Disconnect(ByeReason.None);
        ConnectWith(key);
        Refresh();
        Assert.Equal(WindowPage.Home, _window.Page);
    }

    [Fact]
    public void After_a_second_pairing_only_the_second_iPad_counts()
    {
        var first = Paired();
        var second = Paired();

        ConnectWith(first);
        Refresh();
        Assert.Equal(WindowPage.Paired, _window.Page);

        _server.Disconnect(ByeReason.None);
        ConnectWith(second);
        Refresh();
        Assert.Equal(WindowPage.Home, _window.Page);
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

        var path = Path.Combine(_folder, "devices.dat");
        using (BusyFile.WhenFree(() => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)))
            _window.Remove(_window.Devices[0]);

        Assert.Empty(_window.Devices);
        Assert.Contains("restart", _window.Notice, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_old_list_that_cannot_be_deleted_is_reported_and_the_iPad_is_removed(bool penFails)
    {
        var old = Path.Combine(_folder, "devices.dat.unreadable");
        File.WriteAllText(old, "old");
        Connect();
        Refresh();
        _world.PenFails = penFails;

        using (BusyFile.WhenFree(() => new FileStream(old, FileMode.Open, FileAccess.Read, FileShare.None)))
            _window.Remove(_window.Devices[0]);

        const string words = "The iPad is removed, but an old copy of the list couldn't be deleted.";
        // Trouble with the pen is still said too.
        Assert.Equal(
            penFails
                ? $"{words}\n\nWindows didn't let go of the pen at once. If the pointer is stuck, restart Umbrapen."
                : words,
            _window.Notice);
        Assert.Empty(_window.Devices);
        Assert.Empty(_store.Devices);
        Assert.False(_window.IsConnected);
    }

    [Fact]
    public void An_unreadable_store_is_reported()
    {
        var path = Path.Combine(_folder, "other.dat");
        File.WriteAllText(path, "damaged");
        using var store = DeviceStore.Open(path, TimeProvider.System);

        var window = new WindowModel(_server, store, _world, _connection, Guard());

        Assert.Contains("again", window.Notice, StringComparison.Ordinal);
    }

    [Fact]
    public void The_picture_of_the_code_comes_after_its_page_and_leaves_no_text()
    {
        var seen = new List<(WindowPage Page, bool HasCode)>();
        _window.PropertyChanged += (_, changed) =>
        {
            if (changed.PropertyName == nameof(WindowModel.Code))
                seen.Add((_window.Page, _window.Code is not null));
        };

        _window.AddDevice();

        // The page keeps the window out of captures first.
        Assert.Equal([(WindowPage.Code, true)], seen);
        Assert.True(_window.Code!.IsFrozen);
        var secret = _window.CodeText![(_window.CodeText!.IndexOf('#') + 1)..];
        var texts = typeof(WindowModel).GetProperties().Where(one => one.PropertyType == typeof(string))
            .Select(one => (string?)one.GetValue(_window)).OfType<string>().ToList();
        // The control: it does read texts.
        Assert.Contains(texts, text => text.StartsWith("Works for another", StringComparison.Ordinal));
        Assert.All(texts, text => Assert.False(
            text.Contains(secret, StringComparison.Ordinal) || text.Contains("UMBRAPEN ", StringComparison.Ordinal)
                || text.Contains("192.168.", StringComparison.Ordinal), text));

        _window.GoHome();
        Assert.Null(_window.Code);
    }

#if DEBUG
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
#endif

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
    public void The_list_of_iPads_says_where_Pause_is()
    {
        const string there = "Go back and press Pause, wait two seconds, then come here again.";
        Connect();
        Refresh();
        _window.OpenDevices();
        _world.LastInputUs = _world.NowMicros;

        Assert.False(_window.MayRemove());
        Assert.Equal($"The pen was just used. {there}", _window.PenHint);
        _window.Remove(_window.Devices[0]);
        Assert.Equal($"iPad was NOT removed, because the pen was just used. {there}", _window.Notice);

        // The notice stays on the first page, which has the button.
        _window.GoHome();
        Assert.Equal(
            "iPad was NOT removed, because the pen was just used. Press Pause, wait two seconds, then try again.",
            _window.Notice);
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
        // Not on the graphics card (ADR 0022). No window is shown here, so only the choice can be seen.
        Assert.Equal(RenderMode.SoftwareOnly, RenderOptions.ProcessRenderMode);
        // This test took 286 s with that choice and 178 s without, once each on a busy PC. Nobody knows why.
        RenderOptions.ProcessRenderMode = RenderMode.Default;
        app.InitializeComponent();
        // Before the pages below: their animations would leave the thread never idle for these.
        TheLook();
        ThePartsOfThePages();
        ShowsExtremes();
        void Shows(string page, params string[] texts)
        {
            // A new one each time: a change of theme only reaches content that is in an open window.
            var shown = DrawEverywhere(page, (width, height) => new PageRenderer(_window, width, height));
            Assert.All(texts, text => Assert.Contains(text, shown));
            Assert.All(shown, PlainWordsTests.AssertPlain);
        }

#if !DEBUG
        using (var fresh = new WindowModelTests())
            fresh.DrawsTheStorePictures();
#endif
        TheMessagesAfterACrash();
        Shows(
            "home-empty", "Add your iPad", "Draw in any Windows program with your Pencil.", "Show the code",
            "Report a problem", "Privacy");
        PrivacyIsBesideTheReport("home-empty-privacy");
        ShowsTheReport(Shows);
        WaitsOnTheHomePage(Shows);
#if DEBUG
        ShowsTheMeasurements(Shows);
#endif
        foreach (var problem in new[]
        {
            ConnectionProblem.FirewallMissing, ConnectionProblem.FirewallMissingInStore,
            ConnectionProblem.FirewallUnclear, ConnectionProblem.FirewallOther, ConnectionProblem.FirewallOtherInStore,
            ConnectionProblem.MissingFile,
            ConnectionProblem.OtherNetworkInTheWay, ConnectionProblem.NotHomeNetwork, ConnectionProblem.NetworkUnclear,
        })
        {
            // Takes the notice before it away.
            _window.SetPaused(false);
            _window.Explain(problem);
            // Two of these texts name the button.
            Shows($"home-problem-{problem}", ProblemTexts.Of(problem), "Report a problem");
        }

        _network.Network = new HomeNetwork.NotPrivate();
        ButtonsSettle();
        _window.AddDevice();
        Shows("home-public", _window.Notice!, "Open network settings");
        NetworkSettingsOpen("home-public-settings");
        _network.Network = new HomeNetwork.Found(TestNetwork.Home);
        _window.AddDevice();
        Shows("code", ScanTitle, StaysPaired, "Works for another 120 seconds", "Cancel");
        _world.NowMicros += 121_000 * World.Ms;
        Refresh();
        Shows("expired", "The code has expired", "Show a new code");
        // What a click with the pen shows, on each page that has such a button.
        void ShowsHint(string page, Action click, string how = "Put it down, wait two seconds, then try again.")
        {
            _world.LastInputUs = _world.NowMicros;
            click();
            Shows(page, $"The pen was just used. {how}");
            _world.LastInputUs = null;
        }

        ShowsHint("expired-pen", _window.AddDevice);

        var client = Asked();
        Shows(
            "question", "Allow this iPad to use the pen?", "My iPad",
            "Only choose Allow if your own iPad says it is waiting for approval. Any device can use any name.",
            "Allow", "Deny");
        ShowsHint("question-pen", () => _window.Answer(allow: true));
        _window.Answer(allow: true);
        Shows("saving", "Pairing…");
        var key = client.Messages().OfType<Message.PairingKey>().Single();
        client.Send(_server, seq => new Message.PairingKeyAck(seq, key.KeyId));
        Refresh();
        Shows("paired", "Your iPad is paired", "My iPad can now control the pen.", "Done");

        _window.GoHome();
        Connect();
        // The clock jumped above, which the server takes for a stall until it has run for a while.
        for (var i = 0; i < 20; i++)
            _server.Tick();
        Refresh();
        Shows("home", "Ready to draw", "iPad is connected.", "Pause", "iPads", "2", "Report a problem", "Privacy");
        TheFirstPageLeadsToTheseOnly();
        PrivacyIsBesideTheReport("home-privacy");
        ShowsHint("home-pen", _window.AddDevice);
        _window.OpenDevices();
        Shows("ipads", "iPads", "iPad", "Connected", "My iPad", "Remove", "Add iPad", "Back");
        ShowsHint(
            "ipads-pen", () => _window.MayRemove(),
            "Go back and press Pause, wait two seconds, then come here again.");
        _window.GoHome();
        _window.SetPaused(true);
        _window.Report("Another program uses Ctrl+Alt+P, so that shortcut doesn't pause the pen.");
        Shows("home-paused", "Paused", "The pen does nothing on this PC.", "Go on");
        _window.SetPaused(false);
        client = Asked();
        client.Send(_server, seq => new Message.Bye(seq, 1));
        Refresh();
        Shows("failed", "That didn't work", "Back");
        ShowsHint("failed-pen", _window.AddDevice);

        _window.GoHome();
        TheRealWindowIsKeptOutWhileTheCodeShows();
        SaysThatOthersMaySeeTheCode();
        _window.Refresh();
        AsksToMirror(Shows, ShowsHint);
        TheSignGivesWay();
        SaysThatMirroringIsOff();
        Assert.False(app.HasAgent);
        Assert.DoesNotContain(true, app.Windows.OfType<System.Windows.Window>().Select(w => w.IsVisible));
        app.Shutdown();
        PageRenderer.WaitForPicture();
    }

    /// <summary>
    /// The button, the question and the sign of mirroring, once it was turned on. In a development build that takes the start
    /// option.
    /// </summary>
    private void AsksToMirror(Action<string, string[]> shows, Action<string, Action, string> showsHint)
    {
        const string button = "Show my screen on it";
        _window.GoHome();
        Assert.DoesNotContain(button, new PageRenderer(_window).Render("home-no-mirroring"));
        Enable<ScreenPictures>();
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
            "Show your screen on this iPad?",
            "iPad",
            .. WhatTheQuestionSays,
            "More about this", "Show my screen", "Cancel",
        ]);
        OnlyADevelopmentBuildNamesATestPage();
        OpensTheRestOfTheQuestion();
        // The question says what the source says about itself, and nothing else.
        Enable<OtherPictures>();
        var other = new PageRenderer(_window).Render("mirror-question-other");
        Assert.Contains(OtherPictures.WhatItShows, other);
        Assert.DoesNotContain(other, text => text.Contains("sees your main monitor", StringComparison.Ordinal));
#if DEBUG
        Enable<MadeUpPictures>();
        var madeUp = new PageRenderer(_window).Render("mirror-question-made-up");
        Assert.Contains(
            "This test version sends only made-up pictures, not your screen. Whoever holds it can control this PC, click and type.",
            madeUp);
        Assert.DoesNotContain(madeUp, text => text.Contains("sees your main monitor", StringComparison.Ordinal));
#endif
        Enable<ScreenPictures>();
        TheQuestionSaysFirstWhatIsShown();
        var page = new PageRenderer(_window);
        _ = page.Render("mirror-question-early");
        var buttons = page.All<Button>().ToList();
        Assert.Equal(["Cancel", "Show my screen"], buttons.Select(b => b.Content));
        // Greyed out for two seconds. Neither is Enter's button; the focused one is Cancel, which is also Escape's.
        Assert.Equal([true, false], buttons.Select(b => b.IsEnabled));
        Assert.Equal([false, false], buttons.Select(b => b.IsDefault));
        Assert.Equal([true, false], buttons.Select(b => b.IsCancel));
        Assert.Equal([true, false], buttons.Select(Round.GetIsMain));

        TwoSecondsPass();
        _ = page.Render("mirror-question-late");
        Assert.All(buttons, b => Assert.True(b.IsEnabled));
        showsHint(
            "mirror-question-pen", () => _window.AnswerMirroring(show: true),
            "Put it down, wait two seconds, then try again.");
        Click(buttons[1]);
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
        // As the program does at the end of mirroring. Otherwise its timer goes on looking in all that follows.
        typeof(MirrorSign).GetMethod("Leave", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(sign, null);

        MirrorAgain();
        SignStopsIt();

        void MirrorAgain()
        {
            TwoSecondsPass();
            _window.Captures.Apply = _ => true;
            _window.AskToMirror();
            TwoSecondsPass();
            _window.AnswerMirroring(show: true);
            _window.SignLooked(SignFault.None);
            Assert.True(_server.IsMirroring);
        }

        void Enable<TSource>()
            where TSource : class, INamedPictureSource =>
            _server.EnableMirroring<TSource>(
                _ => throw new InvalidOperationException("No pictures here."), () => _world.Reach, signSaysSeen: null);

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
        // Back in after what came before, which kept other windows out.
        DrawnAndHalfASecondLater();
        var main = new MainWindow(_window);
        var handle = new WindowInteropHelper(main).EnsureHandle();
        // Offering mirroring alone keeps it out of nothing.
        Assert.Equal(0u, AffinityOf(handle));

        _window.AskToMirror();
        Assert.Null(_window.Notice);
        Assert.Equal(WindowPage.MirrorQuestion, _window.Page);
        // WDA_EXCLUDEFROMCAPTURE, winuser.h.
        Assert.Equal(0x11u, AffinityOf(handle));
        DrawnAndHalfASecondLater();
        Assert.Equal(0x11u, AffinityOf(handle));

        _window.AnswerMirroring(show: false);
        DrawnAndHalfASecondLater();
        // The first look finds that the question is gone, and only what is drawn after it counts.
        DrawnAndHalfASecondLater();
        Assert.Equal(0u, AffinityOf(handle));

        _window.AskToMirror();
        Assert.Equal(WindowPage.MirrorQuestion, _window.Page);
        Assert.False(main.IsVisible);
        main.IsQuitting = true;
        main.Close();

        void DrawnAndHalfASecondLater()
        {
            _window.Captures.Frame(isOnScreen: true);
            _window.Captures.Frame(isOnScreen: true);
            _world.NowMicros += 500 * World.Ms;
            _server.Tick();
            _window.Refresh();
        }
    }

    /// <summary>A release has no page for Safari, so its question names none.</summary>
    private void OnlyADevelopmentBuildNamesATestPage()
    {
        var named = new PageRenderer(_window).Render("mirror-question-test-page")
            .Where(text => text.Contains("test", StringComparison.OrdinalIgnoreCase));
#if DEBUG
        Assert.Equal(
            "This test page isn't protected against someone who tampers with your network. They could see everything and control this PC too.",
            Assert.Single(named));
#else
        Assert.Empty(named);
#endif
    }

    /// <summary>Windows wouldn't keep the memory out of crash reports. The pen works, and there is no button.</summary>
    private void SaysThatMirroringIsOff()
    {
        const string off = "Mirroring is off, because Windows wouldn't keep pictures out of its crash reports. The pen works.";
        using var server = new SessionServer(_store, _world, _world, _world, _world);
        using var connection = new Connection(server, _store, _world, _network.Parts(server), _ => { });
        var posted = new Queue<Action>();
        WindowModel? window = null;
        AgentWiring.TurnOnMirroring<ScreenPictures>(
            default, server, _ => throw new InvalidOperationException("No pictures here."), () => _world.Reach,
            posted.Enqueue, () => window!);
        // As the program does it: the window comes after the wiring.
        window = new WindowModel(server, _store, _world, connection, Guard());
        var client = new TestClient([.. Enumerable.Repeat((byte)7, 16)], new byte[32]);
        _clients.Add(client);
        _world.Activate(server, client);
        client.Send(server, seq => new Message.Hello(seq, 0, 0, ClientKind.Native, default, 1024, 768));
        window.Refresh();
        Assert.True(window.IsConnected);
        posted.Dequeue()();

        var texts = DrawEverywhere(
            "home-mirroring-off", (width, height) => new PageRenderer(window, width, height));

        Assert.Contains(off, texts);
        Assert.Contains("Pause", texts);
        Assert.DoesNotContain("Show my screen on it", texts);
    }

    /// <summary>The sign's window exists here, but nothing shows it.</summary>
    private static void SignStaysOnTheMainMonitor(MirrorSign sign)
    {
        var window = new WindowInteropHelper(sign).EnsureHandle();
        // Kept out of captures before it is ever shown, so it is in no picture for the iPad: WDA_EXCLUDEFROMCAPTURE.
        Assert.Equal(0x11u, AffinityOf(window));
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

    // In the middle of its top edge.
    private static void IsOnTheMainMonitor(nint window)
    {
        var now = SignWindow.EdgesOf(window)!.Value;
        Assert.Equal(
            SignPlace.Middle.CornerIn(SignWindow.Room()!.Value, new SignSize(now.Width, now.Height, now.Width)),
            (now.Left, now.Top));
    }

    private void ClosingTheSignIsAStop(MirrorSign sign)
    {
        sign.Close();
        Drain();

        Assert.False(_server.IsMirroring);
        Assert.False(_window.IsMirroring);
        Assert.True(_window.IsConnected);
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

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Edges(int Left, int Top, int Right, int Bottom);

    // The maintainer's words of 2026-12-29, for the real screen.
    private static readonly string[] WhatTheQuestionSays =
    [
        "Whoever holds it sees your main monitor live: other programs, messages, and passwords wherever they can be read. They can also control this PC, click and type.",
        "Ctrl+Alt+P stops it at once. It pauses after 10 minutes without a touch. For 10 more minutes, a touch on the iPad starts it again without asking you.",
        "In a call or a recording, people don't see the sign that an iPad is watching. Tell them.",
        "Windows is asked to keep Umbrapen's own window out, but promises nothing.",
    ];

    /// <summary>That it is the real screen has to be seen without scrolling, also in the smallest window.</summary>
    private void TheQuestionSaysFirstWhatIsShown()
    {
        // MinWidth and MinHeight of the window, less Windows' own frame and title bar.
        var page = new PageRenderer(_window, width: 344, height: 480);
        _ = page.Render("mirror-question-smallest");
        var texts = page.All<TextBlock>().Where(text => text.Text.Length > 0).ToList();
        var title = texts.FindIndex(text => text.Text == "Show your screen on this iPad?");
        // In this order, right after the name, and nothing between.
        Assert.Equal(
            ["It calls itself:", "iPad", .. WhatTheQuestionSays],
            texts.Skip(title + 1).Take(2 + WhatTheQuestionSays.Length).Select(text => text.Text));
        var shown = texts[title + 3];
        Assert.Equal(FontWeights.SemiBold, shown.FontWeight);
        // A screen reader hears the same words.
        Assert.Equal(WhatTheQuestionSays[0], new TextBlockAutomationPeer(shown).GetName());
        // Not in the muted colour.
        Assert.Equal(((SolidColorBrush)texts[title].Foreground).Color, ((SolidColorBrush)shown.Foreground).Color);
        var scroller = page.All<ScrollViewer>().Single(viewer => shown.IsDescendantOf(viewer));
        Assert.Equal(0, scroller.VerticalOffset);
        Assert.InRange(page.BottomOf(shown), 1, page.BottomOf(scroller));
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

    /// <summary>Runs what waits for this thread.</summary>
    private static void Drain() =>
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

    /// <summary>Lets a window's timer run until it has done its work.</summary>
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

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    /// <summary>What belongs to drawing is chosen on the iPad (ADR 0014), so no row leads to such a page here.</summary>
    private void TheFirstPageLeadsToTheseOnly()
    {
        var renderer = new PageRenderer(_window);
        _ = renderer.Render("home-rows");
        var rows = Assert.Single(renderer.All<StackPanel>(), panel => panel.Name == "Rows");

        Assert.Equal(
            [
                "iPads",
#if DEBUG
                "Measurements",
#endif
                "Report a problem",
                "Privacy",
            ],
            rows.Children.OfType<Button>().Select(row => row.Content));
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

    private PenGuard Guard() => new(_world, () => _server.Status.LastPenInputUs);

    /// <summary>A few tenths of a second go by in the window.</summary>
    private void Refresh()
    {
        while (_posted.TryDequeue(out var action))
            action();
        _window.Refresh();
    }

#if DEBUG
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
#endif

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
