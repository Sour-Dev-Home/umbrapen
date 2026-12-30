using System.Net;
using System.Security.Cryptography;
using Umbrapen.Core;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// The server's part in mirroring (ADR 0016, step 3). The window asks the question; only a yes to the one that is open
/// makes an offer. No message of the iPad opens or answers anything. A touch on it only keeps a yes that is still good from
/// pausing. Without <see cref="EnableMirroring"/>, which the program calls once at its start, there is no question.
/// </summary>
internal sealed partial class SessionServer
{
    // A picture connection that fails again and again isn't offered more often.
    private const long OfferEveryUs = 1_000_000;

    // How long the next offer waits for the lost connection's place. Up to 2.4 s were seen on an overloaded PC, and one
    // that hangs must not keep the pictures away.
    private const long PlaceIsBackWithinUs = 3_000_000;

    // Many times what an answer takes on a Wi-Fi network that the pen is usable on.
    private const long FirstAnswersWithinUs = 1_000_000;

    // How long after the pen a newer backdrop waits: longer than between two strokes. A first guess.
    private const long PenBusyUs = 1_000_000;

    // The user's yes. It outlives the connection below, which is replaced after a drop. Both are written under the lock.
    private volatile MirrorAgreement? _agreement;
    private volatile Mirroring? _mirroring;
    private long _offeredUs;

    // The mirroring lost last, whose connection may still count among those of its address, and when. Under the lock.
    private Mirroring? _lost;
    private long _lostUs;

    // A session that a second one with the same key replaced a moment ago, and when it was asked if it is still there.
    // It can do nothing but answer. Under the lock.
    private Active? _first;
    private long _firstAskedUs;

    // Written under the lock. Like a pairing, it keeps the pen away, so that the pen can't answer.
    private volatile MirrorQuestion? _mirrorQuestion;

    // Ends that are waiting for the server's lock: what is offered meanwhile is marked at once.
    private int _stopsWaiting;

    // How often StopPictures was called. A yes to a question from before a stop is worth nothing.
    private int _stops;

    // The device removed last. It stays: a removed key id never comes back, because every pairing makes a new one.
    private byte[]? _removed;

    // What the pen can reach now. Asked without the server's lock.
    private Func<MonitorLook> _look = () => default;

    private Action<bool>? _monitorChanged;

    /// <summary>Makes the source of pictures for an agreed monitor, or null while mirroring is off.</summary>
    public Func<MirrorScope, IPictureSource>? Pictures { get; private set; }

    /// <summary>The monitor that the pen reaches now, or null when that can't be shown.</summary>
    public MirrorScope? Reach => _look().Reach;

    /// <summary>The newest offer or picture connection. Read without the server's lock.</summary>
    public Mirroring? CurrentMirroring => _mirroring;

    /// <summary>
    /// The offer that a connection from this address may try to take, or null: only one that still waits, and only from where
    /// the open pen session's last valid packet came. The address proves nothing. It keeps strangers from learning that
    /// mirroring starts and from taking places; the offer's key alone opens the pictures. Without the server's lock: any
    /// stranger can cause this call.
    /// </summary>
    public Mirroring? OfferFor(IPAddress sender)
    {
        // MustStop, because a tick that finds the offer over may be late or missing.
        return _mirroring is { CanBind: true } mirroring && !mirroring.MustStop(clock.NowMicros)
            && Volatile.Read(ref _active) is { } active && !IsOver(active) && sender.Equals(active.Peer.RemoteAddress)
                ? mirroring
                : null;
    }

    /// <summary>Told when mirroring stopped because of a failure, or null. Called on mirroring's own thread.</summary>
    public Action<Exception>? MirrorFailed { get; private set; }

    /// <summary>
    /// Told when a source of pictures lost its access, or when the monitor couldn't be read, or null. From any thread, so it
    /// must neither wait nor throw.
    /// </summary>
    public Action<PictureLoss>? PicturesLost { get; private set; }

    /// <summary>Makes what paces the sending of pictures, one for each connection; null waits in milliseconds.</summary>
    public Func<WaitHandle>? MirrorTurns { get; private set; }

    /// <summary>
    /// Whether the sign says now that the iPad sees the screen, or null without a sign. Nothing is captured before it
    /// does. Called on mirroring's own thread, and it must not wait.
    /// </summary>
    public Func<bool>? SignSaysSeen { get; private set; }

    /// <summary>
    /// Whether the pen touches, or did anything a moment ago. Then the next picture of the view shouldn't wait behind a
    /// newer backdrop. Fingers that move the view don't count. Without any lock.
    /// </summary>
    public bool IsPenBusy => pen.Pressing01 is not null
        || (pen.LastInputUs is { } lastUs && clock.NowMicros - lastUs < PenBusyUs);

    /// <summary>What the pictures show, in the source's own words, for the question.</summary>
    public string WhatPicturesShow { get; private set; } = "";

    /// <summary>What the source of pictures needs as the last call on each of its threads.</summary>
    public Action? EndPictureThread { get; private set; }

    /// <param name="pictures">Makes a source for the agreed monitor.</param>
    /// <param name="look">Looks at the monitor that the pen can reach now. From any thread, and it may wait for Windows.</param>
    /// <param name="signSaysSeen">
    /// Whether the sign says that the iPad sees the screen. Null doesn't wait for one, so it has no default: only a test
    /// may leave the sign out.
    /// </param>
    /// <param name="failed">Told when a failure stopped mirroring, or null.</param>
    /// <param name="turns">Paces the sending; null waits in milliseconds.</param>
    /// <param name="lost">Told when a source lost its access, or null.</param>
    /// <param name="monitorChanged">
    /// Told when another monitor ended the pictures while the iPad was connected, or null. Whether the iPad had shown one.
    /// From any thread, perhaps under the server's lock, so it must neither wait nor throw.
    /// </param>
    public void EnableMirroring<TSource>(
        Func<MirrorScope, TSource> pictures, Func<MonitorLook> look, Func<bool>? signSaysSeen,
        Action<Exception>? failed = null, Func<WaitHandle>? turns = null, Action<PictureLoss>? lost = null,
        Action<bool>? monitorChanged = null)
        where TSource : class, INamedPictureSource
    {
        lock (_turn)
        {
            (Pictures, _look, _monitorChanged) = (pictures, look, monitorChanged);
            (MirrorFailed, MirrorTurns, PicturesLost, SignSaysSeen) = (failed, turns, lost, signSaysSeen);
            (WhatPicturesShow, EndPictureThread) = (TSource.WhatItShows, TSource.EndThread);
        }
    }

    /// <summary>
    /// Whether the iPad may be receiving pictures, or may get some again without a question: until the user's yes is over
    /// and the connection is cut. Read without the server's lock.
    /// </summary>
    public bool IsMirroring => IsMirroringAgreed || _mirroring is { Ended.IsCancellationRequested: false };

    /// <summary>Whether the user's yes still counts. Read without the server's lock.</summary>
    public bool IsMirroringAgreed => _agreement is { IsEnded: false };

    /// <summary>What the mirroring is doing. Read without the server's lock.</summary>
    public MirrorState MirrorState =>
        _agreement?.StateAt(clock.NowMicros, _mirroring is { IsConnected: true }) ?? MirrorState.None;

    /// <summary>Whether the question is open. Read without the server's lock.</summary>
    public bool IsAskingToMirror => _mirrorQuestion is not null;

    /// <summary>
    /// The user wants to show the monitor to the connected iPad: takes the pen away and opens the question. Null when
    /// that can't be now. When the pen can't be lifted it throws, and no question is open.
    /// </summary>
    public MirrorQuestion? AskToMirror()
    {
        if (Reach is not { } reach)
            return null;
        using (TakeTurn())
        {
            var stops = Volatile.Read(ref _stops);
            var nowUs = clock.NowMicros;
            EndIfOver(nowUs);
            LookAtMirroring(nowUs);
            if (_mirrorQuestion is not null || _agreement is not null || !MayMirror(nowUs))
                return null;
            pen.Interrupt();
            return _mirrorQuestion = new MirrorQuestion(
                _active!.Link.SessionId, reach, nowUs + MirrorQuestion.LastsUs, stops);
        }
    }

    /// <summary>
    /// The user's answer. True when the monitor is now offered to the iPad. A yes counts only for the open question,
    /// while the same session is open, the pen reaches nothing but what the question named, and nothing speaks against
    /// mirroring.
    /// </summary>
    public bool AnswerMirroring(MirrorQuestion question, bool show)
    {
        var isAsAgreed = show && question.Agreed.Covers(Reach);
        using (TakeTurn())
        {
            if (_mirrorQuestion != question)
                return false;
            _mirrorQuestion = null;
            if (!isAsAgreed)
                return false;
            var nowUs = clock.NowMicros;
            EndIfOver(nowUs);
            if (nowUs >= question.UntilUs || !MayMirror(nowUs) || _active!.Link.SessionId != question.SessionId)
                return false;
            MirrorAgreement agreement = null!;
            agreement = new MirrorAgreement(
                _active.KeyId, question.Agreed, question.Stops, nowUs,
                why => SayScreenEnd(why, agreement.HasShown));
            // Before anything can end it.
            Happened?.Invoke(LogEvent.ScreenStarted);
            _agreement = agreement;
            return OfferMirroring(_active, agreement, nowUs);
        }
    }

    /// <summary>
    /// The last look at the screen before a picture is given on: whether the agreement still covers it and the PC isn't
    /// locked. Otherwise the pictures end, and this one isn't sent. The tick looks only ten times a second. On
    /// mirroring's own thread, without the server's lock.
    /// </summary>
    public void LookBeforePicture()
    {
        var isOpen = false;
        try
        {
            LookAtScreen();
            isOpen = desktop.IsOpen;
        }
        finally
        {
            if (!isOpen)
                EndPicturesNow(LogEvent.ScreenLocked);
        }
    }

    /// <summary>
    /// The sign was found in its place just now. Without that for 3 s, mirroring ends, also while it is paused or the
    /// iPad is away. It never waits.
    /// </summary>
    public void SignSeen() => _agreement?.SignSeen(clock.NowMicros);

    // A yes outlives a lost connection by up to a minute. What the PC does then, such as being locked, isn't said: the
    // lost connection already tells why the pictures went. Nor is an end that is found only when the PC wakes. From any
    // thread, perhaps without the lock.
    private void SayScreenEnd(LogEvent why, bool hasShown)
    {
        var isAboutThePC = why is LogEvent.ScreenLocked or LogEvent.ScreenSleep or LogEvent.ScreenMonitorChanged
            or LogEvent.ScreenSignGone;
        var active = Volatile.Read(ref _active);
        var isSaid = active is null ? !isAboutThePC && !_isAsleep : !IsOver(active);
        if (!isSaid)
            return;
        Happened?.Invoke(why);
        if (why == LogEvent.ScreenMonitorChanged)
            _monitorChanged?.Invoke(hasShown);
    }

    // To the open pen session only, after its Hello, and only while the pen may draw. A used code is no code any more:
    // it can't pair, and its secret is erased.
    private bool MayMirror(long nowUs) =>
        Pictures is not null && !_disposed && !_paused && _active is { SaidHello: true }
        && _withheldTurns == 0 && !HasMissedTicks(nowUs) && desktop.IsOpen && _pairing is null
        && _code?.ValidUntilUs is null;

    /// <summary>One more picture connection for the same yes, with keys of its own.</summary>
    private bool OfferMirroring(Active active, MirrorAgreement agreement, long nowUs)
    {
        _offeredUs = nowUs;
        var mirroring = Mirroring.Create(
            clock, agreement, out var agentKey, out var clientKey, active.TakesTiles == true);
        try
        {
            Measure(mirroring);
            var offer = active.Link.Send(
                seq => new Message.MirrorOffer(seq, mirroring.Number, agentKey, clientKey));
            if (offer is null)
            {
                mirroring.Stop();
                return false;
            }

            _mirroring = mirroring;
            // A full fence, as the increment is on the other side: either the end sees this mirroring, or this sees it.
            Interlocked.MemoryBarrier();
            // A stop has nothing more to do, while the others still come here to lift the pen first.
            if (Volatile.Read(ref _stops) != agreement.Stops)
            {
                mirroring.Stop(LogEvent.ScreenStopped);
            }
            else if (agreement.IsEnded || Volatile.Read(ref _stopsWaiting) > 0
                || active.KeyId.AsSpan().SequenceEqual(Volatile.Read(ref _removed)))
            {
                agreement.End(LogEvent.ScreenStopped);
                mirroring.Mark();
            }

            active.Peer.Send(offer);
            return !mirroring.IsEnded;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(agentKey);
            CryptographicOperations.ZeroMemory(clientKey);
        }
    }

    // For the figures. Gone from a release (SessionServer.MirrorMeasuring.cs).
    partial void Measure(Mirroring mirroring);

    // The first Hello of a session decides for all of it (spec-v0 §5, "Tiles").
    static partial void NoteTiles(Active active, Message.Hello hello) => active.TakesTiles ??= hello.CanTakeTiles;

    partial void HoldForMirrorQuestion(ref bool isHeld) => isHeld |= _mirrorQuestion is not null;

    /// <summary>
    /// After a pen frame that reached the pen. Only putting the pen down counts, if the agent followed it and Windows
    /// took it, also when it was too light to draw: no hovering, and no pen that is left lying on the glass. A finger's
    /// touch comes as a <see cref="Message.MirrorSignal"/>.
    /// </summary>
    partial void TouchMirroring(Message.PenFrame frame, long nowUs)
    {
        if (_agreement is { } agreement && PutsPenDown(frame) && pen.LastContactUs == nowUs)
            agreement.Touched(nowUs, nowUs);
    }

    /// <summary>
    /// What the iPad says about mirroring, and the pen that touches while it is paused. As long as the user can't see
    /// where the pen would land, nothing gets past here: the touch that wakes the pictures does nothing else.
    /// </summary>
    partial void FollowMirroring(Active active, Message? message, long nowUs, ref bool isHeld)
    {
        if (_agreement is not { } agreement || agreement.IsOver(nowUs))
            return;
        switch (message)
        {
            case Message.MirrorSignal { Kind: MirrorSignalKind.Stop }:
                // However old: a stop is never wrong.
                EndPicturesNow(LogEvent.ScreenStoppedOnIPad);
                return;
            case Message.MirrorSignal signal when active.Link.IsFresh(signal.TimeUs, nowUs, out var ageUs):
                agreement.Touched(nowUs - Math.Max(0, ageUs), nowUs);
                return;
            case Message.PenFrame frame when !isHeld && agreement.IsPaused(nowUs) && PutsPenDown(frame)
                && active.Link.IsFresh(frame.SentUs, nowUs, out var ageUs):
                agreement.Touched(nowUs - Math.Max(0, ageUs), nowUs);
                break;
        }

        // The pictures' connection can have closed just now: the agreement hears of that only at the next tick. Before
        // the first picture that tick ends it, so there is nothing to hold for.
        var isJustLost = agreement.HasShown && _mirroring is not { IsEnded: false };
        if (!isJustLost && !agreement.HoldsInput(nowUs))
            return;
        isHeld = true;
        // The rest of a stroke that began in the dark must not draw once there is a picture.
        if (message is Message.PenFrame)
            pen.Interrupt();
    }

    private static bool PutsPenDown(Message.PenFrame frame)
    {
        foreach (ref readonly var sample in frame.Real.Span)
        {
            if (sample.Phase == PenPhase.Down)
                return true;
        }

        return false;
    }

    partial void EndPicturesNow(LogEvent why)
    {
        // A full fence, for an offer that is being made meanwhile, as in StopPicturesNow.
        Interlocked.Increment(ref _stops);
        _agreement?.End(why);
        _mirroring?.End();
    }

    partial void MarkMirroringEnded(bool isDrop, LogEvent why)
    {
        if (!isDrop)
            _agreement?.End(why);
        _mirroring?.Mark();
    }

    partial void StopPicturesNow(LogEvent why)
    {
        Interlocked.Increment(ref _stopsWaiting);
        _agreement?.End(why);
        _mirroring?.Mark();
    }

    partial void PicturesStopHasTheLock() => Interlocked.Decrement(ref _stopsWaiting);

    partial void StopPicturesOf(ReadOnlySpan<byte> keyId)
    {
        // A full fence, for an offer that is being made meanwhile, as in StopPicturesNow.
        Interlocked.Exchange(ref _removed, keyId.ToArray());
        if (_agreement is not { } agreement || !keyId.SequenceEqual(agreement.KeyId))
            return;
        agreement.End(LogEvent.ScreenRemoved);
        _mirroring?.Mark();
    }

    partial void LookAtScreen()
    {
        // Nobody has agreed to anything, so Windows isn't asked.
        if (_agreement is null && _mirrorQuestion is null)
            return;
        // A screen that can't be read is no agreed one either.
        MonitorLook now = default;
        try
        {
            now = _look();
        }
        finally
        {
            EndUnlessCovered(now);
        }
    }

    // What ends mirroring also answers an open question with no (ADR 0015).
    partial void EndMirroring(LogEvent why)
    {
        _mirrorQuestion = null;
        _agreement?.End(why);
        _agreement = null;
        _mirroring?.End();
        _mirroring = null;
        _lost = null;
        DropFirst();
    }

    /// <summary>
    /// A connection is gone, the pen's or the pictures'. The yes stays for the same iPad, for a minute at most, once
    /// it has shown a picture.
    /// </summary>
    partial void LoseMirroring()
    {
        if (_agreement is not { IsEnded: false, HasShown: true } agreement)
        {
            EndMirroring(LogEvent.ScreenNotShown);
            return;
        }

        agreement.Lost(clock.NowMicros);
        _mirrorQuestion = null;
        // While the iPad is away, this comes with every tick.
        if (_mirroring is not { } lost)
            return;
        lost.End();
        _mirroring = null;
        (_lost, _lostUs) = (lost, clock.NowMicros);
    }

    partial void EndMirroringOfOthers(byte[] keyId)
    {
        if (_agreement is { } agreement && !keyId.AsSpan().SequenceEqual(agreement.KeyId))
            EndMirroring(LogEvent.ScreenDisconnected);
    }

    /// <summary>
    /// A second session with the same key took over. The first one is asked whether it is still there: an iPad that lost
    /// its connection can't answer, and one that can shows that somebody else has its key. Until then nothing is
    /// offered.
    /// </summary>
    partial void AskFirst(Active first, long nowUs, ref bool isKept)
    {
        if (_agreement is null)
            return;
        // Nobody could tell which of three is the iPad, and no lost connection looks like that.
        if (_first is not null || first.Link.Send(seq => new Message.Ping(seq, (ulong)nowUs)) is not { } ping)
        {
            EndMirroring(LogEvent.ScreenTwice);
            return;
        }

        (_first, _firstAskedUs, isKept) = (first, nowUs, true);
        first.Peer.Send(ping);
    }

    /// <summary>A packet of the first session. Only its answer counts, and nothing in it is used.</summary>
    partial void HearFirst(ReadOnlySpan<byte> datagram, uint sessionId, long nowUs, ref bool isHeard)
    {
        if (_first is not { } first || first.Link.SessionId != sessionId)
            return;
        isHeard = first.Link.TryReceive(datagram, nowUs, out _, out _);
        // Not just any packet: one can have been on its way since before the connection was lost.
        if (isHeard && first.Link.AnsweredPingUs == (ulong)_firstAskedUs)
            EndMirroring(LogEvent.ScreenTwice);
    }

    private void DropFirst()
    {
        if (_first is not { } first)
            return;
        _first = null;
        Finish(first.Link, first.Peer, ByeReason.None);
    }

    partial void LookAtMirroring(long nowUs)
    {
        if (nowUs - _firstAskedUs >= FirstAnswersWithinUs)
            DropFirst();
        // Over its minute, or stopped since: a yes would be worth nothing.
        if (_mirrorQuestion is { } question
            && (nowUs >= question.UntilUs || Volatile.Read(ref _stops) != question.Stops))
        {
            _mirrorQuestion = null;
        }

        if (_agreement is not { } agreement)
            return;
        if (agreement.IsOver(nowUs))
        {
            EndMirroring(agreement.WhyOver(nowUs));
            return;
        }

        agreement.Ticked(nowUs);
        if (_mirroring is null || _mirroring.IsEnded || _mirroring.IsOver(nowUs))
        {
            LoseMirroring();
            GoOnMirroring(nowUs);
        }
    }

    /// <summary>The same iPad has a session: offers it the pictures again, without a question.</summary>
    private void GoOnMirroring(long nowUs)
    {
        // The iPad would be refused if dead connections hold the other places, and it doesn't ask twice. The next tick
        // looks again.
        if (_lost is { HoldsPlace: true } && nowUs - _lostUs < PlaceIsBackWithinUs)
            return;
        _lost = null;
        // Only for the iPad that the yes was for: another one's session has ended the yes.
        if (_agreement is { } agreement && _first is null && nowUs - _offeredUs >= OfferEveryUs && MayMirror(nowUs))
            OfferMirroring(_active!, agreement, nowUs);
    }
}
