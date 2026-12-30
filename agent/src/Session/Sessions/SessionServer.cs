using System.Buffers.Binary;
using System.Security.Cryptography;
using Umbrapen.Core;
using Umbrapen.Core.Delay;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Pairing;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// Decides which device controls the pen (spec-v0 §5, "Session lifetime"). The transport hands it every packet and a
/// timer calls <see cref="Tick"/>. One lock covers a packet from decryption to injection, so that ending a session
/// waits for the packet being handled and nothing is injected after it.
/// </summary>
internal sealed partial class SessionServer(
    IDeviceKeys devices, IPenInput pen, IPairingPrompt prompt, IClock clock, IDesktop desktop, DelayStats? delay = null,
    TapKeys? taps = null)
    : IDisposable
{
    private const ushort MaxRateHz = 240;
    private const ushort ContactTimeoutMs = 100;
    private const ushort RangeTimeoutMs = 250;

    // A second of ticks: what Windows says about the desktop can still be from before a lock. Ticks and not time, so
    // that a sleep doesn't use them up.
    private const int SettleTurns = 10;

    // A minute. A wake normally ends the wait sooner, by its message or by the gap in the ticks. The limit stays because
    // no page read says that a sleep which Windows gives up sends either, and then the pen would be off for ever.
    private const int SuspendTurns = 600;

    // Ticks come every 100 ms, so after this long without one the PC may have slept, and no message need have said so.
    // The clock counts sleep (IClock).
    private const long LongestTickGapUs = 1_000_000;

    // Many ticks' time: a PC that woke up has ticked long before.
    private const long StallShownAfterUs = 1_000_000;

    private readonly Lock _turn = new();
    private readonly HalfOpenHandshakes _halfOpen = new();
    private readonly KeyExchangeLimiter _exchanges = new(clock.NowMicros);
    private readonly ProvenPeers _proven = new();
    private Active? _active;
    private PairingCode? _code;
    private PairingSession? _pairing;
    private bool _paused;

    // For how many more ticks the desktop must be open before the pen may draw. The user's pause is separate.
    private int _withheldTurns = desktop.IsOpen ? 0 : WithheldFromTheStart(pen);
    private long _withholdings;
    private long _departures;
    private long _inDoubtBeforeUs = long.MinValue;
    private long _sessions;
    private long _lastTickUs = clock.NowMicros;

    // How many ticks in a row found the desktop closed, counted up to SettleTurns.
    private int _closedTurns;
    private bool _disposed;

    // Of the packet being handled.
    private Arrival _arrival;

    // Outlives the code, which the closing port drops, until there is a new one.
    private bool _pairingFailed;

    /// <summary>Packets that no session or handshake could use, for diagnostics.</summary>
    public long DroppedPackets { get; private set; }

    /// <summary>Valid packets of ended sessions whose message couldn't be read, for diagnostics.</summary>
    public long UnreadableMessages { get; private set; }

    /// <summary>Handles one received packet. Never throws because of what is in it.</summary>
    /// <param name="datagram">The packet.</param>
    /// <param name="from">Where it came from.</param>
    /// <param name="readUs">When the transport read it, for the delay figures. Null means now.</param>
    public void Receive(ReadOnlySpan<byte> datagram, IPeer from, long? readUs = null)
    {
        // Only for the delay figures: how long the lock kept the packet waiting.
        var queuedUs = clock.NowMicros;
        using (TakeTurn())
        {
            // A packet can have waited here while its connection was closed: no session may begin on that one.
            if (_disposed || _paused || from.IsClosed)
                return;
            // Read inside the lock: a packet that waited for its turn is that much older.
            var nowUs = clock.NowMicros;
            _arrival = new Arrival(readUs ?? queuedUs, nowUs - queuedUs, 0);
            EndIfOver(nowUs);
            var used = Datagram.TryReadInit(datagram, out var init)
                ? TryAnswer(datagram, init, from, nowUs)
                : Datagram.TryReadSealed(datagram, out var packet) && TryOpen(datagram, packet.SessionId, from, nowUs);
            if (!used)
                DroppedPackets++;
        }
    }

    /// <summary>
    /// Looks at the main monitor and the desktop, sends pings and ends a session that is over. Called at least every
    /// 100 ms.
    /// </summary>
    public void Tick()
    {
        PenRegion? monitor = null;
        try
        {
            monitor = ReadMonitor();
        }
        finally
        {
            // Whatever failed above: the pen still needs its look at the desktop.
            using (TakeTurn())
            {
                try
                {
                    // Before anything is sent, so that this tick already tells the iPad its new view.
                    FollowMonitor(monitor);
                }
                finally
                {
                    TickInTurn();
                }
            }
        }
    }

    private void TickInTurn()
    {
        try
        {
            FollowClock();
            FollowDesktop();
        }
        finally
        {
            try
            {
                var nowUs = clock.NowMicros;
                EndIfOver(nowUs);
                LookAtMirroring(nowUs);
                SendDue(nowUs);
                // An expired code goes, so that its secret doesn't stay in memory. A device that used it may still
                // wait.
                if (_pairing is null && _code?.StateOf(_code.KeyId, nowUs) == PairingCodeState.None)
                    DropCode();
            }
            finally
            {
                // Whatever failed above, also while paused and without a session.
                taps?.Retry();
            }
        }
    }

    /// <summary>Makes a new QR code. An earlier one stops working, and a pairing that is under way ends.</summary>
    /// <exception cref="InvalidOperationException">The server is paused, so no device could use the code.</exception>
    public QrSecret ShowPairingCode()
    {
        using (TakeTurn())
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_paused)
                throw new InvalidOperationException("Resume before pairing.");
            // Before the code exists: it must never be on a mirrored screen (ADR 0016).
            EndMirroring(LogEvent.ScreenForCode);
            DropCode();
            _pairingFailed = false;
            _code = new PairingCode(clock.NowMicros);
            return new QrSecret(_code.KeyId.ToArray(), _code.Secret.ToArray());
        }
    }

    /// <summary>
    /// The pairing window was closed: its code stops working, and a pairing that is under way ends. Never call it while
    /// another thread is in <see cref="ShowPairingCode"/>. Without a code or a pairing it doesn't wait for the server,
    /// so it never does while pictures run.
    /// </summary>
    public void HidePairingCode()
    {
        if (_published.Value is { CodeUntilUs: null, Pairing: PairingStep.None })
            return;
        using (TakeTurn())
            DropCode();
    }

    /// <summary>
    /// Forgets the code also when it was used: a handshake made with it then gets no answer, not even that it was used.
    /// A pairing that is under way ends.
    /// </summary>
    public void ForgetPairingCode()
    {
        using (TakeTurn())
            DropCode();
    }

    /// <summary>The user's answer. It does nothing when the request is no longer the open one.</summary>
    public void AnswerPairing(PairingRequest request, bool allow)
    {
        using (TakeTurn())
        {
            var nowUs = clock.NowMicros;
            EndIfOver(nowUs);
            if (_pairing is not { Allowed: null } pairing || pairing.Request != request)
                return;
            if (!allow)
            {
                EndPairing(ByeReason.PairingDenied);
                return;
            }

            // First, so that a window that reports "no" while it closes can't undo it.
            pairing.Allow(nowUs);
            prompt.Close(request);
            SendDue(nowUs);
        }
    }

    /// <summary>
    /// Lifts the pen, ends every session and the pairing code, and ignores all packets until <see cref="Resume"/>.
    /// When it throws, because lifting the pen failed, the server is paused all the same.
    /// </summary>
    public void Pause()
    {
        StopPicturesNow(LogEvent.ScreenPaused);
        using (TakeTurn())
        {
            PicturesStopHasTheLock();
            if (!_paused)
                Happened?.Invoke(LogEvent.Paused);
            _paused = true;
            try
            {
                End(ByeReason.Paused);
            }
            finally
            {
                DropCode();
            }
        }
    }

    public void Resume()
    {
        using (TakeTurn())
        {
            if (_paused)
                Happened?.Invoke(LogEvent.Resumed);
            _paused = false;
        }
    }

    /// <summary>
    /// The PC was locked or given to another user, or nobody knows what changed: takes the pen away and ends the pairing
    /// code. The pen comes back once the desktop has stayed open for <see cref="SettleTurns"/> ticks.
    /// </summary>
    public void SessionChanged() => ChangeSession(isDeparture: true);

    /// <summary>
    /// The PC was unlocked: the same, but nobody has left with it. The lock before it counts by its own message or by a
    /// tick that found the desktop closed. Only a lock and an unlock that both fall between two ticks, with the message
    /// of the lock lost, go uncounted.
    /// </summary>
    public void Unlocked() => ChangeSession(isDeparture: false);

    private void ChangeSession(bool isDeparture)
    {
        StopPicturesNow(LogEvent.ScreenLocked);
        using (TakeTurn())
        {
            PicturesStopHasTheLock();
            if (isDeparture)
                _departures++;
            Withhold(Math.Max(_withheldTurns, SettleTurns), LogEvent.PenOffLocked);
        }
    }

    /// <summary>The PC is about to sleep. The desktop still looks open until it does, so the wait is longer.</summary>
    public void Suspending()
    {
        StopPicturesNow(LogEvent.ScreenSleep);
        using (TakeTurn())
        {
            PicturesStopHasTheLock();
            FallAsleep();
            _departures++;
            Withhold(SuspendTurns, LogEvent.PenOffSleep);
        }
    }

    /// <summary>The PC woke up, whether or not somebody is there: the usual wait begins.</summary>
    public void Resumed()
    {
        StopPicturesNow(LogEvent.ScreenSleep);
        using (TakeTurn())
        {
            PicturesStopHasTheLock();
            WakeUp();
            Withhold(SettleTurns, LogEvent.PenOffSleep);
        }
    }

    /// <summary>
    /// Ends the pen session, when there is one. The device may connect again at once: to prevent that, use
    /// <see cref="Pause"/>.
    /// </summary>
    public void Disconnect(ByeReason reason)
    {
        StopPicturesNow(ScreenEndOf(reason));
        using (TakeTurn())
        {
            PicturesStopHasTheLock();
            End(reason);
        }
    }

    /// <summary>Ends what the iPad is shown, at once and from any thread. It never waits, and the pen goes on.</summary>
    public void StopPictures() => StopPictures(LogEvent.ScreenStopped);

    /// <summary>The same, and says why for the event log.</summary>
    public void StopPictures(LogEvent why) => EndPicturesNow(why);

    /// <summary>
    /// A device is about to be removed: ends what it is shown, at once. Call it before its key is deleted, which can
    /// wait for the disk, and <see cref="Remove"/> after that.
    /// </summary>
    public void Removing(ReadOnlySpan<byte> keyId) => StopPicturesOf(keyId);

    /// <summary>
    /// The monitor may have changed: ends the pictures at once if the user didn't agree to what the
    /// pen reaches now. Never waits for the server's lock.
    /// </summary>
    public void ScreenChanged() => LookAtScreen();

    /// <summary>
    /// Ends whatever a removed device has open, and closes every connection that has proven to hold its key. The caller
    /// deletes the key first, so that it can't come back.
    /// </summary>
    public void Remove(ReadOnlySpan<byte> keyId)
    {
        StopPicturesOf(keyId);
        using (TakeTurn())
        {
            Happened?.Invoke(LogEvent.Removed);
            _halfOpen.Discard(keyId);
            try
            {
                if (_active is { } active && keyId.SequenceEqual(active.KeyId))
                    End(ByeReason.DeviceRemoved);
            }
            finally
            {
                // After the goodbye, and also when the pen couldn't be lifted.
                _proven.Close(keyId);
            }
        }
    }

    /// <summary>
    /// The transport's word that a connection is over and brings no packet any more. Every connection needs it, or it is
    /// remembered for good. It never waits for the server, and a session that ran there may go on over another one.
    /// </summary>
    public void Ended(IPeer connection) => _proven.Forget(connection);

    /// <summary>How many proofs of open connections are remembered, for tests.</summary>
    internal int Proofs => _proven.Count;

    /// <summary>
    /// The program quits. A connected device hears that the PC is back soon, so that it keeps its key for a while; a
    /// pairing that isn't finished is refused (ADR 0018).
    /// </summary>
    public void Dispose()
    {
        StopPicturesNow(LogEvent.ScreenClosed);
        using (TakeTurn())
        {
            PicturesStopHasTheLock();
            _disposed = true;
            try
            {
                End(ByeReason.BackSoon);
            }
            finally
            {
                // The last try for keys that are still down.
                taps?.Retry();
                DropCode();
                _halfOpen.Dispose();
            }
        }
    }

    /// <summary>
    /// A stroke that is under way when the server starts withheld must not go on once the desktop is open, also when no
    /// tick ever finds it closed.
    /// </summary>
    private static int WithheldFromTheStart(IPenInput pen)
    {
        pen.Interrupt();
        return SettleTurns;
    }

    private bool HasMissedTicks(long nowUs) => nowUs - _lastTickUs > LongestTickGapUs;

    /// <summary>
    /// Finds a sleep that no message told of, and ticks that stalled. Either ends the long wait of a sleep: the usual one
    /// begins.
    /// </summary>
    private void FollowClock()
    {
        var nowUs = clock.NowMicros;
        var missed = HasMissedTicks(nowUs);
        _lastTickUs = nowUs;
        if (!missed)
            return;
        _inDoubtBeforeUs = nowUs - LongestTickGapUs;
        WakeUp();
        Withhold(SettleTurns, LogEvent.PenOffGap);
    }

    /// <summary>
    /// Finds a lock that no message told of, and another desktop, such as an administrator prompt's. Under the lock, so
    /// that no input gets in while Windows hasn't answered.
    /// </summary>
    private void FollowDesktop()
    {
        bool isOpen;
        try
        {
            isOpen = desktop.IsOpen;
        }
        catch
        {
            // It may be locked: nothing is shown on a guess.
            EndPicturesNow(LogEvent.ScreenLocked);
            throw;
        }

        if (!isOpen)
        {
            _closedTurns = Math.Min(_closedTurns + 1, SettleTurns);
            _departures++;
            Withhold(Math.Max(_withheldTurns, SettleTurns), LogEvent.PenOffLocked);
            return;
        }

        _closedTurns = 0;
        if (_withheldTurns > 0)
            _withheldTurns--;
        if (_withheldTurns == 0)
            SayPenBack();
    }

    /// <summary>
    /// Takes the pen away, and the pairing and its code, which someone else could see or answer. The pen session stays.
    /// </summary>
    private void Withhold(int turns, LogEvent why)
    {
        var screenEnd = why == LogEvent.PenOffLocked ? LogEvent.ScreenLocked : LogEvent.ScreenSleep;
        // First, so that it holds even when the lift fails. The pen then tries again by itself.
        _withheldTurns = turns;
        _withholdings++;
        MarkMirroringEnded(isDrop: false, screenEnd);
        SayPenOff(why);
        try
        {
            pen.Interrupt();
        }
        finally
        {
            EndMirroring(screenEnd);
            DropCode();
        }
    }

    private bool TryAnswer(ReadOnlySpan<byte> datagram, in InitPacket init, IPeer from, long nowUs)
    {
        if (_halfOpen.TryGetReply(datagram, nowUs, out var reply))
        {
            from.Send(reply);
            return true;
        }

        var code = _code?.StateOf(init.KeyId, nowUs) ?? PairingCodeState.None;
        if (code == PairingCodeState.Used)
        {
            from.Send(Datagram.Refused(init.KeyId, RefusalReason.CodeAlreadyUsed));
            return true;
        }

        var key = code == PairingCodeState.Valid ? _code!.Secret.ToArray() : null;
        if (key is null && !devices.TryGetKey(init.KeyId, out key))
            return false;
        var id = BinaryPrimitives.ReadUInt128LittleEndian(init.KeyId);
        try
        {
            if (init.Suite != Datagram.Suite1)
            {
                reply = Datagram.Refused(init.KeyId, RefusalReason.UpdateRequired);
            }
            else if (Handshake.TryAnswer(
                init, key, NewSessionId(nowUs), out reply, out var channel, () => _exchanges.TryTake(id, nowUs)))
            {
                _halfOpen.Add(datagram, reply, channel, nowUs);
            }
            else
            {
                return false;
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }

        from.Send(reply);
        return true;
    }

    private uint NewSessionId(long nowUs)
    {
        while (true)
        {
            var id = BitConverter.ToUInt32(RandomNumberGenerator.GetBytes(sizeof(uint)));
            if (_active?.Link.SessionId != id && _pairing?.Link.SessionId != id
                && !_halfOpen.TryFind(id, nowUs, out _))
            {
                return id;
            }
        }
    }

    private bool TryOpen(ReadOnlySpan<byte> datagram, uint sessionId, IPeer from, long nowUs)
    {
        if (_active is { } active && active.Link.SessionId == sessionId)
        {
            if (!active.Link.TryReceive(datagram, nowUs, out var message, out var reply))
                return false;
            from.Accepted();
            if (active.Peer != from)
                _proven.Add(active.KeyId, from);
            active.Peer = from;
            HearAfterSleep();
            Handle(active, message, reply, nowUs);
            return true;
        }

        if (_pairing is { } pairing && pairing.Link.SessionId == sessionId)
        {
            if (!pairing.Link.TryReceive(datagram, nowUs, out var message, out var reply))
                return false;
            from.Accepted();
            // The code goes only after its pairing (DropCode).
            if (pairing.Peer != from)
                _proven.Add(_code!.KeyId.ToArray(), from);
            pairing.Peer = from;
            HandlePairing(pairing, message, reply);
            return true;
        }

        var isHeard = false;
        HearFirst(datagram, sessionId, nowUs, ref isHeard);
        return isHeard
            || (_halfOpen.TryFind(sessionId, nowUs, out var channel) && TryOpenFirst(datagram, channel, from, nowUs));
    }

    private bool TryOpenFirst(ReadOnlySpan<byte> datagram, SecureChannel channel, IPeer from, long nowUs)
    {
        var link = new SessionLink(channel, nowUs);
        if (!link.TryReceive(datagram, nowUs, out var message, out var reply))
            return false;

        from.Accepted();
        var keyId = _halfOpen.KeyIdOf(channel);
        // Before anything that can fail or refuse it, such as "busy". It can be a code's too.
        _proven.Add(keyId, from);
        // The connection may be from before the looks stopped, and nothing would end a session that begins now. No answer:
        // the handshake stays half-open, so that a later packet begins it. A running session isn't touched.
        if (!from.MayBeginSession)
            return true;
        if (_code is { } code && code.KeyId.SequenceEqual(keyId))
        {
            // Only a name makes a pairing session active. Until then the handshake stays half-open.
            if (message is Message.DeviceName name && code.TrySpend(nowUs))
                StartPairing(link, channel, name, from, nowUs);
            return true;
        }

        _halfOpen.Take(channel);
        Activate(new Active(link, keyId, from), message, reply, nowUs);
        return true;
    }

    /// <summary>
    /// The code is spent, so every other handshake made with it goes. The pen is taken away before the user is asked,
    /// and stays away while the pairing lasts: a paired device must not press Allow for another one. When it can't be
    /// lifted, nobody is asked and the pairing is over.
    /// </summary>
    private void StartPairing(
        SessionLink link, SecureChannel channel, Message.DeviceName name, IPeer from, long nowUs)
    {
        _halfOpen.Take(channel);
        _halfOpen.Discard(_code!.KeyId);
        try
        {
            // Also without a pen session: one may start during the question, and an earlier lift may have failed.
            pen.Interrupt();
        }
        catch
        {
            _pairingFailed = true;
            Finish(link, from, ByeReason.PairingDenied);
            throw;
        }

        _pairing = new PairingSession(link, from, new PairingRequest(DeviceNameText.Clean(name.Name)), nowUs);
        prompt.Ask(_pairing.Request);
        SendDue(nowUs);
    }

    /// <summary>Everything else is ignored here, pen input above all.</summary>
    private void HandlePairing(PairingSession pairing, Message? message, byte[]? reply)
    {
        if (reply is not null)
            pairing.Peer.Send(reply);

        if (message is Message.Bye)
        {
            EndPairing(ByeReason.None);
        }
        else if (message is Message.PairingKeyAck ack && pairing.IsConfirmedBy(ack))
        {
            var (keyId, key) = pairing.Allowed!.Value;
            var saved = devices.TryAdd(keyId, key, pairing.Request.DeviceName);
            // Whoever had the code belongs to this device from now on, and goes with it.
            if (saved)
                _proven.Rename(_code!.KeyId, keyId);
            EndPairing(saved ? ByeReason.Finished : ByeReason.PairingDenied);
        }
    }

    /// <summary>The client has proven itself with a first valid packet.</summary>
    private void Activate(Active next, Message? message, byte[]? reply, long nowUs)
    {
        if (_active is { } current && !next.KeyId.AsSpan().SequenceEqual(current.KeyId))
        {
            Finish(next.Link, next.Peer, ByeReason.Busy);
            return;
        }

        // Before the first tick after a sleep, only the clock shows it.
        var missed = HasMissedTicks(nowUs);
        next.Start = _active?.Start ?? new SessionStart(
            nowUs, _departures, _withholdings, missed ? nowUs - LongestTickGapUs : _inDoubtBeforeUs,
            // The next tick after a sleep drops the code.
            HadCode: !missed && (_pairing is not null || nowUs <= _code?.ValidUntilUs));
        EndMirroringOfOthers(next.KeyId);
        try
        {
            // The same iPad again: its old connection was lost, or this is a second one with its key.
            End(ByeReason.None, isDrop: true, replacedUs: nowUs);
        }
        finally
        {
            (_isAsleep, _hasWoken) = (false, false);
            _active = next;
            _sessions++;
            SayConnected();
        }

        // At once, because no input is accepted before the client's clock is known.
        SendDue(nowUs);
        Handle(next, message, reply, nowUs);
    }

    private void Handle(Active active, Message? message, byte[]? reply, long nowUs)
    {
        if (reply is not null)
            active.Peer.Send(reply);
        if (message is Message.PenFrame heard)
            active.Hear(heard);
        // A list of what is allowed, so that a new kind of input is dropped too. A Hello can only raise the pen.
        var isHeld = _withheldTurns > 0 || HasMissedTicks(nowUs) || _pairing is not null;
        HoldForMirrorQuestion(ref isHeld);
        var penWaits = isHeld;
        FollowMirroring(active, message, nowUs, ref isHeld);
        if (isHeld && message is not (Message.Hello or Message.Bye))
        {
            NoteHeld(message, penWaits, nowUs);
            return;
        }

        switch (message)
        {
            case Message.ButtonEvent { Kind: ButtonKind.TwoFingerTap or ButtonKind.ThreeFingerTap } tap:
                // Asked again, because the message of a lock or an administrator prompt can be late. A tiny race
                // remains (ADR 0013).
                if (desktop.IsOpen)
                    taps?.Tap(tap, active.Link.IsFresh(tap.TimeUs, nowUs), pen, nowUs);
                break;
            case Message.ToolEvent tool:
                if (desktop.IsOpen)
                    taps?.Tool(tool, active.Link.IsFresh(tool.TimeUs, nowUs), pen, nowUs);
                break;
            case Message.Hello hello:
                pen.Handle(message, nowUs);
                // Before the answer, after which the page sends pen frames: they need the view's number.
                TellView(active);
                // Nothing may come between this and the answer.
                TellOwnAddress(active, hello);
                var ack = active.Link.Send(seq =>
                    new Message.HelloAck(seq, 0, MaxRateHz, ContactTimeoutMs, RangeTimeoutMs));
                if (ack is not null)
                    active.Peer.Send(ack);
                NoteTiles(active, hello);
                active.SaidHello = true;
                break;
            case Message.PenFrame frame:
                if (!active.Link.IsFresh(frame.SentUs, nowUs, out var ageUs))
                {
                    pen.Skip(frame);
                    NoteNotFresh(active, frame, ageUs, nowUs);
                    break;
                }

                pen.Handle(message, nowUs, ageUs, _arrival with { ClockErrorUs = active.Link.ClockErrorUs });
                TouchMirroring(frame, nowUs);
                TellViewAgain(active, frame);
                break;
            case Message.WantedView wanted:
                Move(active, wanted, nowUs);
                break;
            case Message.ButtonEvent button when active.Link.IsFresh(button.TimeUs, nowUs):
            case Message.EstimateUpdate when active.Link.KnowsClock(nowUs):
                pen.Handle(message, nowUs);
                break;
            case Message.Bye:
                End(ByeReason.None);
                break;
            case Message.Diagnostics report:
                // Figures only, and only where they are measured. The pen never sees it.
                delay?.Add(report);
                break;
            default:
                break; // Old input, or a message that has no place in a pen session.
        }
    }

    private void EndIfOver(long nowUs)
    {
        if (_active is { } active && active.Link.MustEnd(nowUs))
            End(ByeReason.None, isDrop: true);
        if (_pairing is { } pairing && pairing.IsOver(nowUs))
            EndPairing(ByeReason.PairingDenied);
    }

    private void SendDue(long nowUs)
    {
        if (_active is { } active)
        {
            if (active.Link.DuePing(nowUs) is { } ping)
                active.Peer.Send(ping);
            TellChangedView(active);
        }

        if (_pairing is not { } pairing)
            return;
        if (pairing.Link.DuePing(nowUs) is { } pairingPing)
            pairing.Peer.Send(pairingPing);
        if (pairing.DueKey(nowUs) is { } key)
            pairing.Peer.Send(key);
    }

    /// <summary>Ends the pairing that is under way, if any, and everything else that belongs to the code.</summary>
    private void DropCode()
    {
        // Not "finished": a device that already has its key would think that the PC saved it.
        EndPairing(ByeReason.PairingDenied);
        if (_code is not { } code)
            return;
        _halfOpen.Discard(code.KeyId);
        code.Dispose();
        _code = null;
    }

    /// <summary>The only way a pairing session ends. The code stays spent.</summary>
    private void EndPairing(ByeReason reason)
    {
        if (_pairing is not { } pairing)
            return;
        _pairing = null;
        if (pairing.Allowed is { } own)
            CryptographicOperations.ZeroMemory(own.Key);
        else
            prompt.Close(pairing.Request);
        Happened?.Invoke(reason == ByeReason.Finished ? LogEvent.Paired : LogEvent.PairingEnded);
        Finish(pairing.Link, pairing.Peer, reason);
    }

    /// <summary>
    /// The only way a pen session ends. The pen is lifted before anything else happens. After a drop, and only then,
    /// mirroring may go on when the same iPad comes back; every other end ends it. Those that can come while there is no
    /// session end it before they get here.
    /// </summary>
    /// <param name="reason">What the device is told, or None for nothing.</param>
    /// <param name="isDrop">Whether the connection may only have been lost.</param>
    /// <param name="replacedUs">When another session with the same key took over, or null.</param>
    private void End(ByeReason reason, bool isDrop = false, long? replacedUs = null)
    {
        if (_active is not { } active)
            return;
        // A packet can be handled before the first tick after a sleep.
        if (HasMissedTicks(clock.NowMicros))
            WakeUp();
        // After that: IsQuietFor reads them the other way round, without the lock.
        Volatile.Write(ref _active, null);
        // Without an iPad the log doesn't say when somebody unlocked the PC.
        _saidPenOff = false;
        taps?.EndSession();
        // Mark, lift, cut: in this order, and the last also when the lift throws (ADR 0016, "Ending").
        MarkMirroringEnded(isDrop, ScreenEndOf(reason));
        try
        {
            pen.End();
        }
        finally
        {
            SayEnd(active, reason, isDrop);
            if (isDrop)
                LoseMirroring();
            else
                EndMirroring(ScreenEndOf(reason));
            var isKept = false;
            if (replacedUs is { } nowUs)
                AskFirst(active, nowUs, ref isKept);
            if (!isKept)
                Finish(active.Link, active.Peer, reason);
        }
    }

    // For the record of lost strokes (SessionServer.Watching.cs).
    partial void NoteHeld(Message? message, bool penWaits, long nowUs);

    partial void NoteNotFresh(Active active, Message.PenFrame frame, long ageUs, long nowUs);

    // Mirroring (SessionServer.Mirroring.cs). While nothing turned it on there is no yes, and these change nothing.
    partial void HoldForMirrorQuestion(ref bool isHeld);

    partial void TouchMirroring(Message.PenFrame frame, long nowUs);

    // Why it ends is for the event log only. The first reason counts.
    partial void EndPicturesNow(LogEvent why);

    partial void MarkMirroringEnded(bool isDrop, LogEvent why);

    partial void LoseMirroring();

    partial void EndMirroringOfOthers(byte[] keyId);

    // Whether the session that another one replaced is still there. Kept, it can only answer that.
    partial void AskFirst(Active first, long nowUs, ref bool isKept);

    partial void HearFirst(ReadOnlySpan<byte> datagram, uint sessionId, long nowUs, ref bool isHeard);

    // Before anything reaches the pen: a touch wakes paused pictures, and does nothing else then.
    partial void FollowMirroring(Active active, Message? message, long nowUs, ref bool isHeld);

    // Whether pictures may go in tiles to this client.
    static partial void NoteTiles(Active active, Message.Hello hello);

    // Around the wait for the lock, which a hung injection may hold: the mark comes first (ADR 0016, "Ending").
    partial void StopPicturesNow(LogEvent why);

    partial void PicturesStopHasTheLock();

    partial void StopPicturesOf(ReadOnlySpan<byte> keyId);

    // Before the server's lock is taken: Windows may be slow to say how its monitors are.
    partial void LookAtScreen();

    partial void EndMirroring(LogEvent why);

    partial void LookAtMirroring(long nowUs);

    private void Finish(SessionLink link, IPeer peer, ByeReason reason)
    {
        if (reason != ByeReason.None && link.Send(seq => new Message.Bye(seq, (byte)reason)) is { } bye)
            peer.Send(bye);
        UnreadableMessages += link.UnreadableMessages;
        link.Dispose();
    }

    private sealed class Active(SessionLink link, byte[] keyId, IPeer peer)
    {
        public SessionLink Link { get; } = link;

        public byte[] KeyId { get; } = keyId;

        /// <summary>Set before the session is the open one.</summary>
        public SessionStart Start { get; set; }

        private volatile IPeer _peer = peer;

        /// <summary>Where the last valid packet came from. Written under the lock, and read without it too.</summary>
        public IPeer Peer
        {
            get => _peer;
            set => _peer = value;
        }

        /// <summary>Whether the device said how large its surface is.</summary>
        public bool SaidHello { get; set; }

        /// <summary>Whether it takes pictures in tiles, or null before it said so.</summary>
        public bool? TakesTiles { get; set; }

        /// <summary>The view that the device was last told of.</summary>
        public PenView? ToldView { get; set; }

        /// <summary>When that was, on the agent's clock.</summary>
        public long ToldUs { get; set; }

        /// <summary>The number of the newest <c>WantedView</c> that was looked at.</summary>
        public uint? LastWish { get; set; }

        /// <summary>
        /// Whether the newest pen frame ended with the Pencil on the glass, whatever became of the frame. For the event
        /// log.
        /// </summary>
        public bool IsTouching { get; private set; }

        private uint? _lastFrame;

        public void Hear(Message.PenFrame frame)
        {
            if (frame.Real.IsEmpty || (_lastFrame is { } last && !SequenceNumber.IsNewer(frame.Seq, last)))
                return;
            _lastFrame = frame.Seq;
            IsTouching = frame.Real.Span[^1].Phase is PenPhase.Down or PenPhase.Move;
        }
    }
}
