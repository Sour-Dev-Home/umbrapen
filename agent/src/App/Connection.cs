using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Media;
using Umbrapen.Core;
using Umbrapen.Platform;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App;

/// <summary>
/// Opens the agent's port for "Add iPad", for the iPad that a pause sent away, or for 10 minutes for the iPads that are
/// already paired, and closes it as soon as nothing needs it (ADR 0012 and 0018). Any thread may use it.
/// </summary>
/// <param name="server">The session server.</param>
/// <param name="store">The paired devices.</param>
/// <param name="clock">The server's clock.</param>
/// <param name="parts">The network, the firewall and the listener.</param>
/// <param name="onLost">
/// Told when the port closed while it was needed, or couldn't open after a pause or at the start. It must not wait.
/// </param>
internal sealed partial class Connection(
    SessionServer server, DeviceStore store, IClock clock, ConnectionParts parts, Action<ConnectionProblem> onLost)
    : IDisposable
{
    /// <summary>
    /// How long an iPad that lost its connection or said goodbye may be gone before the port closes (ADR 0012), as long
    /// as nothing takes the pen away: as long as <see cref="WaitingUs"/>.
    /// </summary>
    internal const long LostPatienceUs = 600_000_000;

    /// <summary>
    /// The time that a lock or a sleep doesn't end: the first part of the one above, and all that an iPad has that a
    /// pause sent away (ADR 0012) or that was just paired and hasn't connected yet.
    /// </summary>
    internal const long PatienceUs = 120_000_000;

    /// <summary>
    /// How old the last finished look may be for the port to take a new connection. The app looks once a second, and only a
    /// look ends a wait or notices another network. It asks Windows, which may not answer for long.
    /// </summary>
    internal const long WatchedForUs = 5_000_000;

    private readonly Lock _turn = new();
    private readonly PauseRequests _pauses = new();
    /// <summary>When the last look that found the port in order began: what it found is from then on.</summary>
    private long _watchedAtUs;
    // Both in one, so that whoever reads the count without the lock never sees a port twice.
    private volatile Ports _ports = new(null, new RefusedSenders(0, 0));
    /// <summary>Where the port is open, or was last: an iPad can come back to that address only.</summary>
    private NetworkAdapter? _adapter;
    private HashSet<string> _knownKeys = [];
    /// <summary>When those were read. A key that is new since then was paired after it.</summary>
    private long _knownSinceUs;
    /// <summary>The iPads that were here or are to come, for which the port stays open for a while.</summary>
    private readonly Dictionary<string, Expected> _expected = [];
    /// <summary>When it last looked whether the port is needed, and the server's count of departures then.</summary>
    private (long AtUs, long Departures) _lastLook;
    private bool _disposed;

    private OpenPort? Port => _ports.Open;

    /// <summary>Whether an iPad could connect now.</summary>
    public bool IsOpen => Port is not null;

    /// <summary>Whether the port is open and still can't take connections. It never waits.</summary>
    public bool IsBroken => Port?.IsBroken() == true;

    /// <summary>Whether the port is open and lets nobody new in, because Windows takes long to answer. It never waits.</summary>
    public bool IsHeldUp => IsOpen && !IsWatched();

    /// <summary>Whom the port has refused since Umbrapen started. It never waits.</summary>
    public RefusedSenders Refused => _ports.Refused;

    /// <summary>Listens, unless something speaks against it, and makes a new QR code.</summary>
    /// <exception cref="InvalidOperationException">The pen is paused.</exception>
    public PairingStart StartPairing()
    {
        lock (_turn)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _lastEnd = WaitEnd.None;
            var (isStopAsked, returning) = _pauses.Take();
            // Before anything new, so that a device from before the pause no longer keeps the port open.
            if (isStopAsked)
                Close();
            if (Open() is { } problem)
            {
                Close();
                _pauses.Forget();
                return new PairingStart.Refused(problem);
            }

            if (returning is not null)
                WaitOnlyFor(returning);
            KnowKeys(Keys());
            // From here on it is about the new iPad, and the port closes as it always did for one.
            if (_waiting is { } waiting)
                _ = IsLetInBy(waiting, server.Status);
            _waiting = null;
            // Under the same lock, so that no Tick finds the port open and without a code.
            return new PairingStart.Ready(NewCode(Port!.At));
        }
    }

    /// <summary>A new code as a finished picture. Of its secret only that and the server's own copy are left.</summary>
    private ImageSource NewCode(IPEndPoint port)
    {
        var secret = server.ShowPairingCode();
        try
        {
            return parts.DrawCode(port, secret);
        }
        catch
        {
            // Nobody sees this code, so nobody may pair with it. The next look closes the port.
            server.HidePairingCode();
            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret.Secret);
        }
    }

    /// <summary>
    /// Does what a pause or its end asked for, and closes the port when nothing needs it any more or when the network is
    /// no longer the same.
    /// </summary>
    public void Tick()
    {
        lock (_turn)
        {
            if (_disposed)
                return;
            var nowUs = clock.NowMicros;
            var (isStopAsked, returning) = _pauses.Take();
            // Pause() takes no lock, so the look before this one may have noted the end of the time after it.
            if (isStopAsked || returning is not null)
                _lastEnd = WaitEnd.None;
            if (isStopAsked)
                Close();
            if (returning is not null)
            {
                // Also after a pause so short that the port stayed open.
                _waiting = null;
                LetReturn(returning);
            }

            FollowWaiting();
            if (Port is null)
                return;
            if (!IsNeeded())
            {
                // Before Close, which forgets the wait. Not for a pause, or when the last iPad was removed.
                if (_waiting is { UntilUs: { } until } && clock.NowMicros >= until
                    && !server.Status.IsPaused && Keys().Count > 0)
                {
                    _lastEnd = WaitEnd.TimeOver;
                }

                // Asked for while the pen is off after a lock, so its time hasn't begun: this port was from before the
                // click, and a later look opens a new one.
                var asked = _waiting is { UntilUs: null } && !server.Status.IsPaused ? _waiting : null;
                // None: an iPad that is cut here, or that connects in this moment, keeps its key.
                Close(ByeReason.None);
                _waiting = asked;
                _pauses.Forget();
                return;
            }

            var isSame = false;
            try
            {
                isSame = Find() is HomeNetwork.Found found && found.Adapter == _adapter;
            }
            finally
            {
                // Also when Windows fails in a way that nobody expected: the caller hears about that error.
                if (!isSame)
                {
                    var hasWaited = _waiting is not null;
                    Close();
                    _pauses.Forget();
                    onLost(hasWaited ? ConnectionProblem.NetworkChangedWhileWaiting : ConnectionProblem.NetworkChanged);
                }
            }

            Volatile.Write(ref _watchedAtUs, nowUs);
        }
    }

    /// <summary>
    /// Whether the port may take a new connection or begin a session now: only while the looks go on. Without them nothing
    /// would end a wait after a lock, and an iPad that came then would keep the pen. It never waits, also not for a look
    /// that hangs.
    /// </summary>
    private bool IsWatched() => clock.NowMicros - Volatile.Read(ref _watchedAtUs) <= WatchedForUs;

    /// <summary>Makes the next <see cref="Tick"/> close the port. Never waits. Call it after pausing the server.</summary>
    /// <param name="connectedKeyId">The iPad that was connected just before, which may come back.</param>
    public void Pause(byte[]? connectedKeyId)
    {
        _lastEnd = WaitEnd.None;
        _pauses.Pause(connectedKeyId is null ? null : Convert.ToHexString(connectedKeyId));
    }

    /// <summary>
    /// Makes the next <see cref="Tick"/> open the port again, when a pause sent an iPad away. Never waits. Call it after
    /// resuming the server.
    /// </summary>
    public void Resume() => _pauses.Resume();

    public void Dispose()
    {
        lock (_turn)
        {
            _disposed = true;
            Close();
        }
    }

    /// <summary>Opens the port for an iPad that is still paired, on the address that it knows.</summary>
    private void LetReturn(string key)
    {
        // Paused again already: that pause brings its own answer.
        if (server.Status.IsPaused)
            return;
        if (!Keys().Contains(key))
        {
            _pauses.Forget();
            return;
        }

        if (Open(_adapter, keepsBroken: true) is { } problem)
        {
            Close();
            _pauses.Forget();
            onLost(problem);
            return;
        }

        WaitOnlyFor(key);
    }

    /// <summary>Gives this iPad the full time after a pause, and no other from before it.</summary>
    private void WaitOnlyFor(string key)
    {
        _expected.Clear();
        _expected[key] = new Expected(clock.NowMicros);
        _isAwaiting = true;
        KnowKeys(Keys());
    }

    private void KnowKeys(HashSet<string> keys) => (_knownKeys, _knownSinceUs) = (keys, clock.NowMicros);

    private bool IsNeeded()
    {
        var status = server.Status;
        if (status.IsPaused)
            return false;
        var nowUs = clock.NowMicros;
        var look = _lastLook;
        // Without a tick it hasn't found a sleep yet, so the next look still has to.
        if (!status.HasMissedTicks)
            _lastLook = (nowUs, status.Departures);
        var keys = Keys();
        // A device that was just paired connects a moment later, so a new key counts as seen. Not now: the PC may have slept
        // since it was paired.
        foreach (var added in keys.Except(_knownKeys))
            _expected[added] = new Expected(_knownSinceUs);
        KnowKeys(keys);
        // Before a removed iPad is forgotten: another one may have come in its time, before it was removed.
        var wasLetIn = status.Start is { } began && IsLetInWithoutWait(began);
        foreach (var removed in _expected.Keys.Except(keys).ToList())
            _expected.Remove(removed);
        if (status.ConnectedKeyId is { } connected)
        {
            // It came since FollowWaiting looked. The next look finds out whether the wait still held by then.
            if (_waiting is not null)
                return true;
            if (!wasLetIn && status is { Pairing: PairingStep.None, Start: { } start })
            {
                // Not when only a code was cancelled or an iPad's time ran out in that second: nothing to explain.
                if (start.Departures != look.Departures || start.InDoubtBeforeUs > look.AtUs)
                    SayInterrupted(status);
                return false;
            }

            _pauses.Forget();
            // It may be a session from before a sleep, which must not count as seen now. The look after the tick knows.
            if (status.HasMissedTicks)
                return true;
            // With the pen taken away, as on a locked PC, only the short time follows.
            _expected[Convert.ToHexString(connected)] =
                new Expected(nowUs, status.IsWithheld ? null : status.Withholdings);
        }

        var isAwaiting = IsAnyExpected(keys, nowUs);
        _isAwaiting = isAwaiting;
        return status.Pairing != PairingStep.None || (keys.Count > 0 && nowUs < WaitsUntilUs) || isAwaiting;
    }

    /// <summary>
    /// Whether an iPad's time still ran then. A removed one can't come back, so nothing waits for it.
    /// </summary>
    private bool IsAnyExpected(HashSet<string> keys, long atUs)
    {
        var status = server.Status;
        return _expected.Any(one => keys.Contains(one.Key)
            && (atUs < one.Value.SeenUs + PatienceUs
                // Every lock, sleep and gap is counted, so the longer time never comes back.
                || (!status.IsWithheld && status.Withholdings == one.Value.Withholdings
                    && atUs < one.Value.SeenUs + LostPatienceUs)));
    }

    /// <summary>
    /// Whether the port was open for this session when it began, other than for a wait: for a code, or because an
    /// iPad's time still ran (ADR 0012), also one that was removed since the last look. After a sleep the port is still
    /// open until the next look.
    /// </summary>
    private bool IsLetInWithoutWait(SessionStart start) =>
        start.HadCode || _expected.Values.Any(one => start.AtUs < one.SeenUs + PatienceUs
            // A gap that no tick has ended yet isn't counted then, but it shows.
            || (start.Withholdings == one.Withholdings && start.InDoubtBeforeUs <= one.SeenUs
                && start.AtUs < one.SeenUs + LostPatienceUs));

    /// <param name="only">The one adapter that will do, or null for any.</param>
    /// <param name="keepsBroken">Whether an open port stays also when it takes no connections.</param>
    private ConnectionProblem? Open(NetworkAdapter? only = null, bool keepsBroken = false)
    {
        var nowUs = clock.NowMicros;
        var network = Find();
        if (network is not HomeNetwork.Found { Adapter: var adapter })
            return Explain(network);
        if (only is not null && adapter != only)
            return ConnectionProblem.NetworkChanged;
        // A click opens a new port when this one takes no connections: a dead one never recovers by itself. The end of a
        // pause doesn't, because closing would tell the iPad to forget its key.
        if (Port is { } port && adapter == _adapter && (keepsBroken || !port.IsBroken()))
            return null;

        Close();
        if (AskFirewall() is { } problem)
            return problem;
        try
        {
            _lastLook = (clock.NowMicros, server.Status.Departures);
            // This look at the network and the firewall counts too, or the port would refuse everybody until the next one.
            Volatile.Write(ref _watchedAtUs, nowUs);
            (_ports, _adapter) = (_ports with { Open = parts.Listen(adapter, IsWatched) }, adapter);
        }
        // The last two are a DLL that is damaged or of another version. FileLoadException is an IOException too, so this
        // comes first.
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException or FileLoadException
            or BadImageFormatException)
        {
            return ConnectionProblem.MissingFile;
        }
        catch (Exception error) when (error is IOException or SocketException)
        {
            return ConnectionProblem.PortTaken;
        }
        catch (ArgumentException)
        {
            // An address or a subnet that the listener refuses.
            return ConnectionProblem.NoNetwork;
        }

        // The network may have changed in the meantime.
        return Find() == network ? null : ConnectionProblem.NetworkChanged;
    }

    /// <summary>The network. When Windows can't say, the port stays closed: better than on the wrong one.</summary>
    private HomeNetwork Find()
    {
        try
        {
            return parts.FindNetwork();
        }
        catch (Exception error) when (IsFromWindows(error))
        {
            return new HomeNetwork.Unclear();
        }
    }

    private ConnectionProblem? AskFirewall()
    {
        try
        {
            return parts.AskFirewall() switch
            {
                FirewallAccess.Allowed => null,
                FirewallAccess.OtherRules => ConnectionProblem.FirewallOther,
                FirewallAccess.OtherRulesInStore => ConnectionProblem.FirewallOtherInStore,
                FirewallAccess.MissingInStore => ConnectionProblem.FirewallMissingInStore,
                _ => ConnectionProblem.FirewallMissing,
            };
        }
        catch (Exception error) when (IsFromWindows(error))
        {
            return ConnectionProblem.FirewallUnclear;
        }
    }

    /// <summary>.NET turns a COM call's "access denied" into its own kind of exception.</summary>
    private static bool IsFromWindows(Exception error) =>
        error is COMException or UnauthorizedAccessException or NetworkInformationException;

    private static ConnectionProblem Explain(HomeNetwork network) => network switch
    {
        HomeNetwork.NotPrivate => ConnectionProblem.NotPrivate,
        HomeNetwork.Several => ConnectionProblem.SeveralNetworks,
        HomeNetwork.InTheWay => ConnectionProblem.OtherNetworkInTheWay,
        HomeNetwork.NotHome => ConnectionProblem.NotHomeNetwork,
        HomeNetwork.Unclear => ConnectionProblem.NetworkUnclear,
        _ => ConnectionProblem.NoNetwork,
    };

    /// <summary>Also ends the pen session and the pairing. That can take the listener 2 s.</summary>
    private void Close(ByeReason reason = ByeReason.Finished)
    {
        var ports = _ports;
        _ports = new Ports(null, ports.Refused);
        _waiting = null;
        _expected.Clear();
        _isAwaiting = false;
        ports.Open?.Close(reason);
    }

    /// <param name="SeenUs">When it was here last, or began to be expected.</param>
    /// <param name="Withholdings">
    /// What the server had counted then, for an iPad that was connected with the pen free. Its time is the longer one
    /// while the count is the same. Null: only the short one.
    /// </param>
    private readonly record struct Expected(long SeenUs, long? Withholdings = null);

    /// <param name="Open">The open port, or null.</param>
    /// <param name="RefusedBefore">Whom the ports before it refused.</param>
    private sealed record Ports(OpenPort? Open, RefusedSenders RefusedBefore)
    {
        public RefusedSenders Refused => Open is null ? RefusedBefore : RefusedBefore + Open.Refused();
    }

    private HashSet<string> Keys() => [.. store.Devices.Select(d => Convert.ToHexString(d.KeyId.Span))];
}
