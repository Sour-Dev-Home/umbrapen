using System.Buffers.Binary;
using System.Security.Cryptography;
using Umbrapen.Core;
using Umbrapen.Core.Delay;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Pairing;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// Decides which device controls the pen (spec-v0 §5, "Session lifetime"). The transport hands it every packet and a
/// timer calls <see cref="Tick"/>. One lock covers a packet from decryption to injection, so that ending a session
/// waits for the packet being handled and nothing is injected after it.
/// </summary>
internal sealed class SessionServer(
    IDeviceKeys devices, IPenInput pen, IPairingPrompt prompt, IClock clock, DelayStats? delay = null)
    : IDisposable
{
    private const ushort MaxRateHz = 240;
    private const ushort ContactTimeoutMs = 100;
    private const ushort RangeTimeoutMs = 250;

    private readonly Lock _turn = new();
    private readonly HalfOpenHandshakes _halfOpen = new();
    private readonly KeyExchangeLimiter _exchanges = new(clock.NowMicros);
    private Active? _active;
    private PairingCode? _code;
    private PairingSession? _pairing;
    private bool _paused;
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
        lock (_turn)
        {
            if (_disposed || _paused)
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

    /// <summary>Sends pings and ends a session that is over. Called at least every 100 ms.</summary>
    public void Tick()
    {
        lock (_turn)
        {
            var nowUs = clock.NowMicros;
            EndIfOver(nowUs);
            SendDue(nowUs);
            // An expired code goes, so that its secret doesn't stay in memory. A device that used it may still wait.
            if (_pairing is null && _code?.StateOf(_code.KeyId, nowUs) == PairingCodeState.None)
                DropCode();
        }
    }

    /// <summary>Makes a new QR code. An earlier one stops working, and a pairing that is under way ends.</summary>
    /// <exception cref="InvalidOperationException">The server is paused, so no device could use the code.</exception>
    public QrSecret ShowPairingCode()
    {
        lock (_turn)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_paused)
                throw new InvalidOperationException("Resume before pairing.");
            DropCode();
            _pairingFailed = false;
            _code = new PairingCode(clock.NowMicros);
            return new QrSecret(_code.KeyId.ToArray(), _code.Secret.ToArray());
        }
    }

    /// <summary>The pairing window was closed: its code stops working, and a pairing that is under way ends.</summary>
    public void HidePairingCode()
    {
        lock (_turn)
            DropCode();
    }

    /// <summary>The user's answer. It does nothing when the request is no longer the open one.</summary>
    public void AnswerPairing(PairingRequest request, bool allow)
    {
        lock (_turn)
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

    /// <summary>What the server is doing now.</summary>
    public ServerStatus Status
    {
        get
        {
            lock (_turn)
            {
                return new ServerStatus(
                    _paused, _active?.KeyId.ToArray(), Step(clock.NowMicros), pen.LastInputUs, _pairingFailed);
            }
        }
    }

    /// <summary>
    /// Lifts the pen, ends every session and the pairing code, and ignores all packets until <see cref="Resume"/>.
    /// When it throws, because lifting the pen failed, the server is paused all the same.
    /// </summary>
    public void Pause()
    {
        lock (_turn)
        {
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
        lock (_turn)
            _paused = false;
    }

    /// <summary>
    /// Ends the pen session, when there is one. The device may connect again at once: to prevent that, use
    /// <see cref="Pause"/>.
    /// </summary>
    public void Disconnect(ByeReason reason)
    {
        lock (_turn)
            End(reason);
    }

    /// <summary>
    /// Ends whatever a removed device has open. The caller deletes its key first, so that it can't come back.
    /// </summary>
    public void Remove(ReadOnlySpan<byte> keyId)
    {
        lock (_turn)
        {
            _halfOpen.Discard(keyId);
            if (_active is { } active && keyId.SequenceEqual(active.KeyId))
                End(ByeReason.DeviceRemoved);
        }
    }

    public void Dispose()
    {
        lock (_turn)
        {
            _disposed = true;
            try
            {
                End(ByeReason.Finished);
            }
            finally
            {
                DropCode();
                _halfOpen.Dispose();
            }
        }
    }

    private PairingStep Step(long nowUs) => _pairing switch
    {
        { Allowed: null } => PairingStep.Question,
        not null => PairingStep.Saving,
        null => _code?.StateOf(_code.KeyId, nowUs) == PairingCodeState.Valid ? PairingStep.Code : PairingStep.None,
    };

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
            active.Peer = from;
            Handle(active, message, reply, nowUs);
            return true;
        }

        if (_pairing is { } pairing && pairing.Link.SessionId == sessionId)
        {
            if (!pairing.Link.TryReceive(datagram, nowUs, out var message, out var reply))
                return false;
            from.Accepted();
            pairing.Peer = from;
            HandlePairing(pairing, message, reply);
            return true;
        }

        return _halfOpen.TryFind(sessionId, nowUs, out var channel) && TryOpenFirst(datagram, channel, from, nowUs);
    }

    private bool TryOpenFirst(ReadOnlySpan<byte> datagram, SecureChannel channel, IPeer from, long nowUs)
    {
        var link = new SessionLink(channel, nowUs);
        if (!link.TryReceive(datagram, nowUs, out var message, out var reply))
            return false;

        from.Accepted();
        var keyId = _halfOpen.KeyIdOf(channel);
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

        try
        {
            End(ByeReason.None);
        }
        finally
        {
            _active = next;
        }

        // At once, because no input is accepted before the client's clock is known.
        SendDue(nowUs);
        Handle(next, message, reply, nowUs);
    }

    private void Handle(Active active, Message? message, byte[]? reply, long nowUs)
    {
        if (reply is not null)
            active.Peer.Send(reply);
        // A list of what is allowed, so that a new kind of input is dropped too. A Hello can only raise the pen.
        if (_pairing is not null && message is not (Message.Hello or Message.Bye))
            return;

        switch (message)
        {
            case Message.Hello:
                pen.Handle(message, nowUs);
                var ack = active.Link.Send(seq =>
                    new Message.HelloAck(seq, 0, MaxRateHz, ContactTimeoutMs, RangeTimeoutMs));
                if (ack is not null)
                    active.Peer.Send(ack);
                break;
            case Message.PenFrame frame:
                if (active.Link.IsFresh(frame.SentUs, nowUs, out var ageUs))
                    pen.Handle(message, nowUs, ageUs, _arrival with { ClockErrorUs = active.Link.ClockErrorUs });
                else
                    pen.Skip(frame);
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
            End(ByeReason.None);
        if (_pairing is { } pairing && pairing.IsOver(nowUs))
            EndPairing(ByeReason.PairingDenied);
    }

    private void SendDue(long nowUs)
    {
        if (_active is { } active && active.Link.DuePing(nowUs) is { } ping)
            active.Peer.Send(ping);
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
        Finish(pairing.Link, pairing.Peer, reason);
    }

    /// <summary>The only way a pen session ends. The pen is lifted before anything else happens.</summary>
    private void End(ByeReason reason)
    {
        if (_active is not { } active)
            return;
        _active = null;
        try
        {
            pen.End();
        }
        finally
        {
            Finish(active.Link, active.Peer, reason);
        }
    }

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

        /// <summary>Where the last valid packet came from.</summary>
        public IPeer Peer { get; set; } = peer;
    }
}
