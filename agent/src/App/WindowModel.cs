using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using Umbrapen.Core;
using Umbrapen.Platform;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App;

/// <summary>What the window and the tray icon show, and what their buttons do. Used by the window's thread only.</summary>
internal sealed partial class WindowModel : INotifyPropertyChanged, IReportHost
{
    private const long SecondUs = 1_000_000;
    private const long TooSoonUs = 500_000;

    // Adding and allowing don't work while paused. Removing does, and a pause stops a pen someone else holds.
    private const string PauseHere = "Press Pause, wait two seconds, then try again.";
    // On the list of iPads, which has no such button.
    private const string PauseBack = "Go back and press Pause, wait two seconds, then come here again.";
    private const string Shortcut = "Ctrl+Alt+P";
    private const string OthersMaySee =
        "Others may see this code: stop sharing or recording your screen, and don't let anyone else scan it.";

    private readonly SessionServer _server;
    private readonly DeviceStore _store;
    private readonly IClock _clock;
    private readonly Connection _connection;
    private PairingRequest? _question;
    private long _askedUs;
    private long _codeMadeUs;
    private IReadOnlyList<PairedDevice> _devicesBefore = [];
    private PairedDevice? _newDevice;

    /// <param name="server">The session server.</param>
    /// <param name="store">The paired devices.</param>
    /// <param name="clock">The server's clock, for the countdown.</param>
    /// <param name="connection">Opens the port that the QR code leads to.</param>
    /// <param name="pen">The pen page.</param>
    /// <param name="delay">The delay table. Null in a release, which measures nothing.</param>
    /// <param name="problemReport">The report about a problem. Null only in tests, where its button does nothing then.</param>
    public WindowModel(
        SessionServer server, DeviceStore store, IClock clock, Connection connection, PenModel pen,
#if DEBUG
        DelayModel? delay = null,
#endif
        ReportModel? problemReport = null)
    {
        (_server, _store, _clock, _connection, Pen) = (server, store, clock, connection, pen);
#if DEBUG
        Delay = delay;
#endif
        ProblemReport = problemReport;
        Captures = new CaptureRule(clock);
        if (store.WasUnreadable)
            Notice = "The list of paired iPads couldn't be read. Please pair your iPad again.";
        if (pen.WasUnreadable)
        {
            Report("The pen settings couldn't be read, so Umbrapen is using the standard ones, "
                + "with finger taps and the iPad's buttons off.");
        }

        Refresh();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public PenModel Pen { get; }

    /// <summary>When the window is left out of screenshots, recordings and screen shares.</summary>
    public CaptureRule Captures { get; }

    /// <summary>That others may see the code, because Windows wouldn't keep the window out, or nothing.</summary>
    public string? SeenByOthersText { get; private set => Set(ref field, value); }

    /// <summary>The report about a problem, or null.</summary>
    public ReportModel? ProblemReport { get; }

    /// <summary>Shows the whole report. Nothing else happens to it before that.</summary>
    public void OpenReport()
    {
        if (ProblemReport is null)
            return;
        var fromUs = _clock.NowMicros;
        try
        {
            // Before the page, so that it never shows an older one.
            ProblemReport.Read();
        }
        finally
        {
            Pen.Guard.WasBusy(fromUs);
        }

        Page = WindowPage.Report;
    }

    public void CloseReport() => GoHome();

    /// <summary>
    /// Copies the report, or only a part of it. The pen may do that too: it changes nothing on the PC but the clipboard.
    /// </summary>
    /// <returns>Whether it worked.</returns>
    public bool CopyReport(string? part = null)
    {
        var isCopied = false;
        UseClipboard(() => isCopied = ProblemReport?.Copy(part) == true);
        return isCopied;
    }

    /// <summary>The clipboard's text for the person's words in the report, or "".</summary>
    public string PasteIntoReport()
    {
        var text = "";
        UseClipboard(() => text = ProblemReport?.Paste() ?? "");
        return text;
    }

    // While another program has the clipboard, Windows keeps this waiting, and a click made in that time is handled only
    // afterwards.
    private void UseClipboard(Action use)
    {
        var fromUs = _clock.NowMicros;
        try
        {
            use();
        }
        finally
        {
            Pen.Guard.WasBusy(fromUs);
        }
    }

    /// <summary>Deletes the event log, unless the click may be the pen's.</summary>
    public void DeleteLog()
    {
        // Before the check, so that no input falls between the two.
        var fromUs = _clock.NowMicros;
        if (ProblemReport is null || !MayChangeAccess(PenGuard.PutItDown))
            return;
        try
        {
            ProblemReport.DeleteLog();
        }
        finally
        {
            Pen.Guard.WasBusy(fromUs);
        }
    }

    public WindowPage Page
    {
        get;
        private set
        {
            if (value != field)
            {
                PenHint = null;
                // Before the change: the window must be kept out before what comes is in it.
                Captures.Shows(value);
            }

            IsPaperPage = IsOnPaper(value);
            // Before the change, so that a screen reader hears nothing of it on the page that comes.
            if (field is WindowPage.Code or WindowPage.Expired && value is not (WindowPage.Code or WindowPage.Expired))
                LeaveCode();
            Set(ref field, value);
            SeenByOthersText = Captures.IsRefused ? OthersMaySee : null;
            // What was said beside the code may be why it ran out, now in the words of that page.
            if (value == WindowPage.Expired)
                Say(_keptOut);
        }
    }

    /// <summary>The text of the QR code, only while it is shown.</summary>
    public string? CodeText { get; private set => Set(ref field, value); }

    public int SecondsLeft { get; private set => Set(ref field, value); }

    /// <summary><see cref="SecondsLeft"/> in words.</summary>
    public string? CountdownText { get; private set => Set(ref field, value); }

    /// <summary>The name of the device that is being paired. Anyone can choose any name.</summary>
    public string DeviceName { get; private set => Set(ref field, value); } = "";

    public bool IsPaused { get; private set => Set(ref field, value); }

    /// <summary>Whether a device has the pen.</summary>
    public bool IsConnected { get; private set => Set(ref field, value); }

    /// <summary>Paused, connected or waiting, in words.</summary>
    public string Status { get; private set => Set(ref field, value); } = "";

    /// <summary>Why the pen does nothing although nobody paused it, or nothing.</summary>
    public string? PenOffText { get; private set => Set(ref field, value); }

    /// <summary>What the pen page says about saving, for the first page: the choice may not survive a restart.</summary>
    public string? SaveText { get; private set => Set(ref field, value); }

    /// <summary>Whether a change of this property is news for someone who doesn't see the window.</summary>
    public bool Tells(string? property) => property switch
    {
        nameof(Notice) => Notice is not null,
        nameof(SaveText) => SaveText is not null,
        // Not for a stranger who was turned away, who could make Windows show messages, and not for other words alone.
        nameof(KeptOutText) => _keptOut == KeptOut.Broken && _isNews,
        _ => false,
    };

    /// <summary>Something the user must know, or nothing.</summary>
    public string? Notice
    {
        get;
        private set
        {
            Set(ref field, value);
            if (value is null)
                OffersNetworkSettings = false;
            else
                Noticed?.Invoke();
        }
    }

    /// <summary>
    /// There is something to tell, also when it says the same as before. Not when a notice only goes away.
    /// </summary>
    public event Action? Noticed;

    /// <summary>Whether Windows' network settings can solve what the notice says.</summary>
    public bool OffersNetworkSettings { get; private set => Set(ref field, value); }

    /// <summary>The shortcut that pauses the pen, or nothing when another program has it.</summary>
    public string? PauseShortcut { get; private set => Set(ref field, value); }

    /// <summary>Why the last click did nothing, or nothing.</summary>
    public string? PenHint { get; private set => Set(ref field, value); }

    public IReadOnlyList<DeviceRow> Devices { get; private set => Set(ref field, value); } = [];

#if DEBUG
    /// <summary>The delay table. A release measures nothing and has none.</summary>
    public DelayModel? Delay { get; }

    /// <summary>Saves the delay table in the app's own folder, unless the click may be the pen's.</summary>
    public void SaveDelay() => UnlessPen(table => table.Save());

    /// <summary>Shows that folder, unless the click may be the pen's: in Explorer, files can be changed.</summary>
    public void OpenDelayFolder() => UnlessPen(table => table.OpenFolder());

    private void UnlessPen(Action<DelayModel> click)
    {
        // Before the check, so that no input falls between the two.
        var fromUs = _clock.NowMicros;
        if (Delay is null || !MayChangeAccess(PenGuard.PutItDown))
            return;
        try
        {
            click(Delay);
        }
        finally
        {
            Pen.Guard.WasBusy(fromUs);
        }
    }
#endif

    /// <summary>Catches up with the server and the clock. Called a few times a second.</summary>
    public void Refresh()
    {
        var status = _server.Status;
        var devices = _store.Devices;
        var connected = devices.FirstOrDefault(d => d.KeyId.Span.SequenceEqual(status.ConnectedKeyId));

        IsPaused = status.IsPaused;
        IsConnected = connected is not null;
        PenOffText = WhyOff(status);
        var names = Distinct(devices);
        DeviceRow[] rows = [.. devices.Select((d, i) => new DeviceRow(d.KeyId, names[i], Detail(d, d == connected)))];
        var connectedName = connected is null ? null : names[devices.TakeWhile(d => d != connected).Count()];
        Status = status.IsPaused ? "Paused"
            // The device chose its name, so our own word comes first.
            : connectedName is not null ? $"Connected: {connectedName}"
            : _connection.IsOpen || _connection.IsWaiting ? "Waiting for your iPad"
            : "Not connected";
        if (!rows.SequenceEqual(Devices))
            Devices = rows;
        FollowWaiting();
        FollowHome(connectedName);
        if (PenHint is not null && !Pen.Guard.IsPenInUse())
            PenHint = null;
        Pen.Refresh();
        SaveText = Pen.Problem;
        FollowPairing(status, devices);
        FollowKeptOut();
        FollowMirroring();
        Captures.Tick();
#if DEBUG
        Delay?.Refresh();
#endif
        // Not another iPad: while that one has the pen, the new one is turned away, and the user should see this page.
        if (Page == WindowPage.Paired && _newDevice!.KeyId.Span.SequenceEqual(status.ConnectedKeyId))
            Page = WindowPage.Home;
    }

    /// <summary>
    /// Shows a new QR code, or why no iPad could use it. Not while paused, when no device could use it either, and not
    /// right after "Show the code" took the place of "Go on".
    /// </summary>
    public void AddDevice()
    {
        // Before Refresh, as in ConnectDevice. In the other states "Add iPad" stands beside the button that changed.
        if (Page == WindowPage.Home && Home == HomeState.Add && IsButtonNew)
            return;
        Refresh();
        // Before the check, so that no input falls between the two.
        var fromUs = _clock.NowMicros;
        if (IsPaused || !MayChangeAccess(PenGuard.PutItDown))
            return;
        Notice = null;
        BeginToLetIn();
        _question = null;
        CancelMirrorQuestion();
        // First: a code must never be on a mirrored screen, and what comes next waits for the server.
        _server.StopPictures(LogEvent.ScreenForCode);
        // On another thread: while Windows answers this one, it could let the pause shortcut in halfway.
        var start = Task.Run(_connection.StartPairing).GetAwaiter().GetResult();
        Pen.Guard.WasBusy(fromUs);
        switch (start)
        {
            case PairingStart.Ready ready:
                _codeMadeUs = _clock.NowMicros;
                _sessionsBefore = _server.Status.Sessions;
                // The page first: it keeps the window out of captures before the code is in the window.
                Page = WindowPage.Code;
                CodeText = ready.Link;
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
        _server.Happened?.Invoke(ProblemTexts.EventOf(problem));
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
        CancelMirrorQuestion();
        _server.HidePairingCode();
        // After the code: it must not stay usable while the pen is told the last choice.
        Pen.Leave();
        Page = WindowPage.Home;
        // A notice from the list of iPads goes with the user, to where the button is.
        if (Notice?.Contains(PauseBack, StringComparison.Ordinal) == true)
            Notice = Notice.Replace(PauseBack, PauseHere, StringComparison.Ordinal);
    }

    /// <summary>
    /// The user's answer to the question that is shown. A yes right after it appeared doesn't count: that click was
    /// meant for the page before.
    /// </summary>
    public void Answer(bool allow)
    {
        if (_question is not { } question || (allow && _clock.NowMicros - _askedUs < TooSoonUs))
            return;
        if (allow && !MayChangeAccess(PenGuard.PutItDown))
            return;
        _question = null;
        _devicesBefore = [.. _store.Devices];
        _server.AnswerPairing(question, allow);
        if (allow)
            Page = WindowPage.Saving;
        else
            GoHome();
    }

    /// <summary>The window came back to the front, so a click or key may have been meant for another program.</summary>
    public void Reappeared()
    {
        _askedUs = _clock.NowMicros;
        FollowMirroring();
    }

    /// <summary>
    /// The first page's "Pause" or "Go on". A click on "Go on" right after it took the place of "Pause" was meant for that
    /// one. A pause always counts, because a lost one could do harm.
    /// </summary>
    public void PressPause()
    {
        if (IsPaused && IsButtonNew)
            return;
        SetPaused(!IsPaused);
    }

    public void SetPaused(bool paused)
    {
        Notice = null;
        if (paused)
        {
            // Asked before the pause, which ends the session. It waits for nothing.
            var connected = _server.Status.ConnectedKeyId;
            // The pen first, before anything that the page does when it is left.
            EndSession(_server.Pause);
            GoHome();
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
    /// Whether a click may take a device's access away now. Otherwise <see cref="PenHint"/> says why not, and what that
    /// device is shown ends all the same: a pen that never rests, or that hangs, can't keep the pictures going. A yes
    /// ends them whoever is removed, because the confirmation is a window of Windows' own, which can't be kept out of
    /// them.
    /// </summary>
    public bool MayRemove(DeviceRow? device = null)
    {
        if (MayChangeAccess($"The pen was just used. {HowToPause}"))
        {
            _server.StopPictures(LogEvent.ScreenRemoved);
            return true;
        }

        StopPicturesOf(device);
        return false;
    }

    private string HowToPause => Page == WindowPage.Devices ? PauseBack : PauseHere;

    private void StopPicturesOf(DeviceRow? device)
    {
        if (device is not null && device.KeyId.Span.SequenceEqual(_server.Status.ConnectedKeyId))
            _server.StopPictures(LogEvent.ScreenRemoved);
    }

    /// <summary>
    /// Deletes the device's key, then ends its session, unless the click may be the pen's. The user has said yes by
    /// now, so a refusal is a notice.
    /// </summary>
    public void Remove(DeviceRow device)
    {
        if (Pen.Guard.IsPenInUse())
        {
            StopPicturesOf(device);
            PenHint = null;
            Notice = $"{device.Name} was NOT removed, because the pen was just used. {HowToPause}";
            return;
        }

        PenHint = null;
        Notice = null;
        // Before the list, which may wait for the disk (ADR 0016, "Ending").
        _server.Removing(device.KeyId.Span);
        var isSaved = _store.Remove(device.KeyId.Span);
        EndSession(() => _server.Remove(device.KeyId.Span));
        if (!isSaved)
            Notice = $"{device.Name} is removed, but only until a restart: the list couldn't be saved. Please pair it and remove it again.";
        else if (_store.IsOldListLeft)
            Report("The iPad is removed, but an old copy of the list couldn't be deleted.");
        Refresh();
    }

    /// <summary>Tells the user which shortcut pauses the pen, or that there is none.</summary>
    public void SetPauseShortcut(bool works)
    {
        PauseShortcut = works ? Shortcut : null;
        if (!works)
            Report($"Another program uses {Shortcut}, so that shortcut doesn't pause the pen.");
    }

    /// <summary>
    /// Shows something the user must know, above what is already shown: a small window shows only the start.
    /// </summary>
    public void Report(string notice) => Notice = Notice is null ? notice : $"{notice}\n\n{Notice}";

    /// <summary>A device asks to be paired.</summary>
    public void Ask(PairingRequest request)
    {
        // Whoever left the code has ended the pairing. Only its time can have run out while this was on its way, and a
        // question that nobody sees must not hold the pen. The answer is for this request alone.
        if (Page != WindowPage.Code)
        {
            _server.AnswerPairing(request, allow: false);
            return;
        }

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
        PenHint = Pen.Guard.IsPenInUse() ? hint : null;
        return PenHint is null;
    }

    /// <summary>The devices' names, with a number after one that an earlier device already shows.</summary>
    private static List<string> Distinct(IReadOnlyList<PairedDevice> devices)
    {
        var names = new List<string>();
        foreach (var device in devices)
        {
            // Cleaned again: the file may hold a name from before today's rules. The file itself stays.
            var own = DeviceNameText.Clean(device.Name);
            var name = own;
            // After a name written from right to left, "(2)" would be drawn in pieces around it. This mark, which is
            // not seen, holds it behind the name. Cleaning takes such marks out of names, so none can fake it.
            var mark = own.Any(IsRightToLeft) ? "\u200E" : "";
            for (var number = 2; names.Contains(name); number++)
                name = $"{own}{mark} ({number})";
            names.Add(name);
        }

        return names;
    }

    // Hebrew, Arabic and their neighbours in Unicode, and the first halves (high surrogates) of the old scripts written that way.
    private static bool IsRightToLeft(char c) =>
        c is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFC'
            or '\uD802' or '\uD803' or '\uD83A' or '\uD83B';

    // One reason at a time. A pause is the user's own and is shown as the status, and no promise of the pen's return
    // holds during it. Then a locked PC says the most, and a stall outlasts whatever the last tick left.
    internal static string? WhyOff(ServerStatus status) => status switch
    {
        { IsPaused: true } => null,
        { IsDesktopClosed: true } => "The pen is off: Windows looks locked, or didn't say.",
        { IsStalled: true } => "The pen is off: Umbrapen has fallen behind. If this stays, restart it.",
        { IsAwaitingSleep: true } =>
            "The pen is off: the PC was about to sleep. It comes back within about a minute.",
        _ => null,
    };

    private static string Detail(PairedDevice device, bool isConnected)
    {
        if (isConnected)
            return "Connected";
        var paired = device.PairedAt.ToLocalTime().DateTime;
        // Some calendars cover few years (Saudi Arabia's: 1900 to 2077) and throw outside them.
        var calendar = CultureInfo.CurrentCulture.DateTimeFormat.Calendar;
        var culture = paired >= calendar.MinSupportedDateTime && paired <= calendar.MaxSupportedDateTime
            ? CultureInfo.CurrentCulture
            : CultureInfo.InvariantCulture;
        return $"Paired {paired.ToString("d", culture)}";
    }

    private void FollowPairing(ServerStatus status, IReadOnlyList<PairedDevice> devices)
    {
        var step = status.Pairing;
        FollowBack(status);
        if (Page == WindowPage.Code)
        {
            var leftUs = _codeMadeUs + PairingCode.LifetimeUs - _clock.NowMicros;
            SecondsLeft = (int)Math.Max(0, (leftUs + SecondUs - 1) / SecondUs);
            CountdownText = $"Works for another {SecondsLeft} {(SecondsLeft == 1 ? "second" : "seconds")}";
            if (step == PairingStep.None)
            {
                CodeText = null;
                Page = status.PairingFailed ? WindowPage.Failed
                    // The code has done its work.
                    : IsBack ? WindowPage.Home
                    : WindowPage.Expired;
            }
        }
        else if (Page == WindowPage.Saving && step == PairingStep.None)
        {
            _newDevice = devices.FirstOrDefault(d => !_devicesBefore.Any(b => b.KeyId.Span.SequenceEqual(d.KeyId.Span)));
            Page = _newDevice is not null ? WindowPage.Paired : WindowPage.Failed;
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

    // Mirroring exists in development builds only (WindowModel.Mirroring.cs). In a release these calls are gone.
    partial void FollowMirroring();

    partial void CancelMirrorQuestion();

    private void Set<T>(ref T field, T value, [CallerMemberName] string name = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
