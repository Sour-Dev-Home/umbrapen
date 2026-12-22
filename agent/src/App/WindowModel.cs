using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using Umbrapen.Core;
using Umbrapen.Core.Delay;
using Umbrapen.Platform;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App;

/// <summary>What the window and the tray icon show, and what their buttons do. Used by the window's thread only.</summary>
internal sealed class WindowModel : INotifyPropertyChanged
{
    private const long SecondUs = 1_000_000;
    private const long TooSoonUs = 500_000;

    // The window can't tell the pen's click from the mouse's, but the pen's comes right after input. PenHint names it.
    private const long PenStillUs = 2_000_000;
    // Adding and allowing don't work while paused. Removing does, and a pause stops a pen someone else holds.
    private const string PutItDown = "The pen was just used. Put it down, wait two seconds, then try again.";
    private const string PauseFirst = "The pen was just used. Press Pause, wait two seconds, then try again.";
    private const string Shortcut = "Ctrl+Alt+P";

    private readonly SessionServer _server;
    private readonly DeviceStore _store;
    private readonly IClock _clock;
    private readonly Connection _connection;
    private readonly DelayStats? _delay;
    private PairingRequest? _question;
    private long _askedUs;
    private long _codeMadeUs;
    private int _devicesBefore;

    // When adding a device last kept the window's thread busy.
    private long _busyFromUs;
    private long _busyToUs;

    /// <param name="server">The session server.</param>
    /// <param name="store">The paired devices.</param>
    /// <param name="clock">The server's clock, for the countdown.</param>
    /// <param name="connection">Opens the port that the QR code leads to.</param>
    /// <param name="delay">The pen's delay figures. Null in a release, which measures nothing.</param>
    public WindowModel(
        SessionServer server, DeviceStore store, IClock clock, Connection connection, DelayStats? delay = null)
    {
        (_server, _store, _clock, _connection, _delay) = (server, store, clock, connection, delay);
        if (store.WasUnreadable)
            Notice = "The list of paired iPads couldn't be read. Please pair your iPad again.";
        Refresh();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public WindowPage Page
    {
        get;
        private set
        {
            if (value != field)
                PenHint = null;
            Set(ref field, value);
        }
    }

    /// <summary>The text of the QR code, only while it is shown.</summary>
    public string? CodeText { get; private set => Set(ref field, value); }

    public int SecondsLeft { get; private set => Set(ref field, value); }

    /// <summary>The name of the device that is being paired. Anyone can choose any name.</summary>
    public string DeviceName { get; private set => Set(ref field, value); } = "";

    public bool IsPaused { get; private set => Set(ref field, value); }

    /// <summary>Whether a device has the pen.</summary>
    public bool IsConnected { get; private set => Set(ref field, value); }

    /// <summary>Paused, connected or waiting, in words.</summary>
    public string Status { get; private set => Set(ref field, value); } = "";

    /// <summary>Something the user must know, or nothing.</summary>
    public string? Notice
    {
        get;
        private set
        {
            Set(ref field, value);
            if (value is null)
                OffersNetworkSettings = false;
        }
    }

    /// <summary>Whether Windows' network settings can solve what the notice says.</summary>
    public bool OffersNetworkSettings { get; private set => Set(ref field, value); }

    /// <summary>The shortcut that pauses the pen, or nothing when another program has it.</summary>
    public string? PauseShortcut { get; private set => Set(ref field, value); }

    /// <summary>Why the last click did nothing, or nothing.</summary>
    public string? PenHint { get; private set => Set(ref field, value); }

    public IReadOnlyList<DeviceRow> Devices { get; private set => Set(ref field, value); } = [];

    /// <summary>The delay figures, or nothing when there are none.</summary>
    public string? DelayText { get; private set => Set(ref field, value); }

    /// <summary>Catches up with the server and the clock. Called a few times a second.</summary>
    public void Refresh()
    {
        var status = _server.Status;
        var devices = _store.Devices;
        var connected = devices.FirstOrDefault(d => d.KeyId.Span.SequenceEqual(status.ConnectedKeyId));

        IsPaused = status.IsPaused;
        IsConnected = connected is not null;
        var names = Distinct(devices);
        DeviceRow[] rows = [.. devices.Select((d, i) => new DeviceRow(d.KeyId, names[i], Detail(d, d == connected)))];
        Status = status.IsPaused ? "Paused"
            // The device chose its name, so our own word comes first.
            : connected is not null ? $"Connected: {names[devices.TakeWhile(d => d != connected).Count()]}"
            : _connection.IsOpen ? "Waiting for your iPad"
            : "Not connected";
        if (!rows.SequenceEqual(Devices))
            Devices = rows;
        if (PenHint is not null && !IsPenInUse(status.LastPenInputUs))
            PenHint = null;
        FollowPairing(status, devices.Count);
        if (_delay is not null)
            DelayText = DelayLine.Write(_delay.Summarise());
    }

    /// <summary>
    /// Shows a new QR code, or why no iPad could use it. Not while paused, when no device could use it either.
    /// </summary>
    public void AddDevice()
    {
        Refresh();
        // Before the check, so that no input falls between the two.
        var fromUs = _clock.NowMicros;
        if (IsPaused || !MayChangeAccess(PutItDown))
            return;
        Notice = null;
        _question = null;
        // On another thread: while Windows answers this one, it could let the pause shortcut in halfway.
        var start = Task.Run(_connection.StartPairing).GetAwaiter().GetResult();
        (_busyFromUs, _busyToUs) = (fromUs, _clock.NowMicros);
        switch (start)
        {
            case PairingStart.Ready ready:
                _codeMadeUs = _clock.NowMicros;
                CodeText = ready.Link;
                Page = WindowPage.Code;
                break;
            case PairingStart.Refused refused:
                Explain(refused.Why);
                break;
        }

        Refresh();
    }

    /// <summary>No iPad can connect: ends the pairing and says what the user can do.</summary>
    public void Explain(ConnectionProblem problem)
    {
        GoHome();
        Report(ProblemTexts.Of(problem));
        OffersNetworkSettings = problem == ConnectionProblem.NotPrivate;
    }

    /// <summary>Leaves pairing, whatever its step, and goes back to the start.</summary>
    public void GoHome()
    {
        _question = null;
        CodeText = null;
        PenHint = null;
        _server.HidePairingCode();
        Page = WindowPage.Home;
    }

    /// <summary>
    /// The user's answer to the question that is shown. A yes right after it appeared doesn't count: that click was
    /// meant for the page before.
    /// </summary>
    public void Answer(bool allow)
    {
        if (_question is not { } question || (allow && _clock.NowMicros - _askedUs < TooSoonUs))
            return;
        if (allow && !MayChangeAccess(PutItDown))
            return;
        _question = null;
        _devicesBefore = _store.Devices.Count;
        _server.AnswerPairing(question, allow);
        if (allow)
            Page = WindowPage.Saving;
        else
            GoHome();
    }

    /// <summary>The window came back to the front, so a click or key may have been meant for another program.</summary>
    public void Reappeared() => _askedUs = _clock.NowMicros;

    public void SetPaused(bool paused)
    {
        Notice = null;
        if (paused)
        {
            var connected = _server.Status.ConnectedKeyId;
            GoHome();
            EndSession(_server.Pause);
            _connection.Pause(connected);
        }
        else
        {
            _server.Resume();
            _connection.Resume();
        }

        Refresh();
    }

    /// <summary>
    /// Whether a click may take a device's access away now. Otherwise <see cref="PenHint"/> says why not.
    /// </summary>
    public bool MayRemove() => MayChangeAccess(PauseFirst);

    /// <summary>
    /// Deletes the device's key, then ends its session, unless the click may be the pen's. The user has said yes by
    /// now, so a refusal is a notice.
    /// </summary>
    public void Remove(DeviceRow device)
    {
        if (IsPenInUse(_server.Status.LastPenInputUs))
        {
            PenHint = null;
            Notice = $"{device.Name} was NOT removed, because the pen was just used. Press Pause, wait two seconds, then try again.";
            return;
        }

        PenHint = null;
        Notice = null;
        var isSaved = _store.Remove(device.KeyId.Span);
        EndSession(() => _server.Remove(device.KeyId.Span));
        if (!isSaved)
            Notice = $"{device.Name} is removed, but only until a restart: the list couldn't be saved. Please pair it and remove it again.";
        Refresh();
    }

    /// <summary>Tells the user which shortcut pauses the pen, or that there is none.</summary>
    public void SetPauseShortcut(bool works)
    {
        PauseShortcut = works ? Shortcut : null;
        if (!works)
            Report($"Another program uses {Shortcut}, so that shortcut doesn't pause the pen.");
    }

    /// <summary>Shows something the user must know, after what is already shown.</summary>
    public void Report(string notice) => Notice = Notice is null ? notice : $"{Notice}\n\n{notice}";

    /// <summary>A device asks to be paired.</summary>
    public void Ask(PairingRequest request)
    {
        // The user may have left the code in the meantime. The server has ended the pairing then.
        if (Page != WindowPage.Code)
            return;
        _question = request;
        _askedUs = _clock.NowMicros;
        CodeText = null;
        DeviceName = request.DeviceName;
        Page = WindowPage.Question;
    }

    /// <summary>The device no longer waits for an answer.</summary>
    public void Close(PairingRequest request)
    {
        if (_question != request)
            return;
        _question = null;
        Page = WindowPage.Failed;
    }

    // The click may come from a paired iPad's pen, and only someone at the PC may decide who has access.
    private bool MayChangeAccess(string hint)
    {
        PenHint = IsPenInUse(_server.Status.LastPenInputUs) ? hint : null;
        return PenHint is null;
    }

    private bool IsPenInUse(long? lastUs)
    {
        var nowUs = _clock.NowMicros;
        // A click made while the window's thread was busy is handled only afterwards, however long that took. So the
        // pen's input from that time stays recent for as long again.
        return lastUs is { } us
            && (nowUs - us < PenStillUs || (us >= _busyFromUs && nowUs - _busyToUs < _busyToUs - _busyFromUs));
    }

    /// <summary>The devices' names, with a number after one that an earlier device already shows.</summary>
    private static List<string> Distinct(IReadOnlyList<PairedDevice> devices)
    {
        var names = new List<string>();
        foreach (var device in devices)
        {
            var name = device.Name;
            for (var number = 2; names.Contains(name); number++)
                name = $"{device.Name} ({number})";
            names.Add(name);
        }

        return names;
    }

    private static string Detail(PairedDevice device, bool isConnected) => isConnected
        ? "Connected"
        : $"Paired {device.PairedAt.ToLocalTime().ToString("d", CultureInfo.CurrentCulture)}";

    private void FollowPairing(ServerStatus status, int devices)
    {
        var step = status.Pairing;
        if (Page == WindowPage.Code)
        {
            var leftUs = _codeMadeUs + PairingCode.LifetimeUs - _clock.NowMicros;
            SecondsLeft = (int)Math.Max(0, (leftUs + SecondUs - 1) / SecondUs);
            if (step == PairingStep.None)
            {
                CodeText = null;
                Page = status.PairingFailed ? WindowPage.Failed : WindowPage.Expired;
            }
        }
        else if (Page == WindowPage.Saving && step == PairingStep.None)
        {
            Page = devices > _devicesBefore ? WindowPage.Paired : WindowPage.Failed;
        }
    }

    /// <summary>Ends sessions through the server, which does so even when lifting the pen fails.</summary>
    private void EndSession(Action end)
    {
        try
        {
            end();
        }
#pragma warning disable CA1031 // Whatever the pen threw, the session is over, and the watchdog tries the lift again.
        catch (Exception)
#pragma warning restore CA1031
        {
            Notice = "Windows didn't let go of the pen at once. If the pointer is stuck, restart Umbrapen.";
        }
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string name = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
