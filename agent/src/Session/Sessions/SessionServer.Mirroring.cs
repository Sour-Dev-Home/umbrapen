#if DEBUG
using System.Security.Cryptography;
using Umbrapen.Core.Delay;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// The server's part in mirroring (ADR 0016, step 3), in development builds only. The window asks the question; only
/// a yes to the one that is open makes an offer. No message of the iPad opens, answers or extends anything.
/// </summary>
internal sealed partial class SessionServer
{
    private volatile Mirroring? _mirroring;

    // Written under the lock. Like a pairing, it keeps the pen away, so that the pen can't answer.
    private volatile MirrorQuestion? _mirrorQuestion;

    // Ends that are waiting for the server's lock: what is offered meanwhile is marked at once.
    private int _stopsWaiting;

    // How often StopPictures was called. A yes to a question from before a stop is worth nothing.
    private int _stops;

    // The device removed last. It stays: a removed key id never comes back, because every pairing makes a new one.
    private byte[]? _removed;

    // What the pen can reach now. Asked without the server's lock.
    private Func<MirrorScope?> _reach = () => null;

    /// <summary>Makes the source of pictures for an agreed drawing area, or null while mirroring is off.</summary>
    public Func<MirrorScope, IPictureSource>? Pictures { get; private set; }

    /// <summary>The monitor and the drawing area that the pen reaches now, or null when that can't be shown.</summary>
    public MirrorScope? Reach => _reach();

    public MirrorTimings? MirrorTimings { get; private set; }

    /// <summary>The running mirroring. Read without the server's lock.</summary>
    public Mirroring? CurrentMirroring => _mirroring;

    /// <summary>Told when mirroring stopped because of a failure, or null. Called on mirroring's own thread.</summary>
    public Action<Exception>? MirrorFailed { get; private set; }

    /// <summary>Told when a source of pictures lost its access, or null. Called on mirroring's own thread.</summary>
    public Action<PictureLoss>? PicturesLost { get; private set; }

    /// <summary>Makes what paces the sending of pictures, one for each connection; null waits in milliseconds.</summary>
    public Func<WaitHandle>? MirrorTurns { get; private set; }

    /// <summary>What the pictures show, in the source's own words, for the question.</summary>
    public string WhatPicturesShow { get; private set; } = "";

    /// <param name="pictures">Makes a source for the agreed drawing area.</param>
    /// <param name="reach">What the pen can reach now, or null when that can't be shown. From any thread.</param>
    /// <param name="timings">Where the times go, or null.</param>
    /// <param name="failed">Told when a failure stopped mirroring, or null.</param>
    /// <param name="turns">Paces the sending; null waits in milliseconds.</param>
    /// <param name="lost">Told when a source lost its access, or null.</param>
    public void EnableMirroring<TSource>(
        Func<MirrorScope, TSource> pictures, Func<MirrorScope?> reach, MirrorTimings? timings = null,
        Action<Exception>? failed = null, Func<WaitHandle>? turns = null, Action<PictureLoss>? lost = null)
        where TSource : class, INamedPictureSource
    {
        lock (_turn)
        {
            (Pictures, _reach, MirrorTimings) = (pictures, reach, timings);
            (MirrorFailed, MirrorTurns, PicturesLost) = (failed, turns, lost);
            WhatPicturesShow = TSource.WhatItShows;
        }
    }

    /// <summary>
    /// Whether the iPad may still be receiving pictures: until its connection is cut. Read without the server's lock.
    /// </summary>
    public bool IsMirroring => _mirroring is { Ended.IsCancellationRequested: false };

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
            if (_mirrorQuestion is not null || _mirroring is not null || !MayMirror(nowUs))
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
            return nowUs < question.UntilUs && MayMirror(nowUs) && _active!.Link.SessionId == question.SessionId
                && OfferMirroring(_active, question);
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
                EndPicturesNow();
        }
    }

    /// <summary>The sign was found in its place just now. Without that for 3 s, mirroring ends. It never waits.</summary>
    public void SignSeen() => _mirroring?.SignSeen(clock.NowMicros);

    // To the open pen session only, after its Hello, and only while the pen may draw. A used code is no code any more:
    // it can't pair, and its secret is erased.
    private bool MayMirror(long nowUs) =>
        Pictures is not null && !_disposed && !_paused && _active is { SaidHello: true }
        && _withheldTurns == 0 && !HasMissedTicks(nowUs) && desktop.IsOpen && _pairing is null
        && _code?.ValidUntilUs is null;

    private bool OfferMirroring(Active active, MirrorQuestion question)
    {
        var mirroring = Mirroring.Create(
            clock, MirrorTimings, question.Agreed, out var agentKey, out var clientKey, active.KeyId);
        try
        {
            var offer = active.Link.Send(
                seq => new Message.MirrorOffer(seq, mirroring.Number, agentKey, clientKey));
            if (offer is null)
            {
                mirroring.End();
                return false;
            }

            _mirroring = mirroring;
            // A full fence, as the increment is on the other side: either the end sees this mirroring, or this sees it.
            Interlocked.MemoryBarrier();
            // A stop has nothing more to do, while the others still come here to lift the pen first.
            if (Volatile.Read(ref _stops) != question.Stops)
            {
                mirroring.End();
            }
            else if (Volatile.Read(ref _stopsWaiting) > 0
                || active.KeyId.AsSpan().SequenceEqual(Volatile.Read(ref _removed)))
            {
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

    partial void HoldForMirrorQuestion(ref bool isHeld) => isHeld |= _mirrorQuestion is not null;

    /// <summary>
    /// After a pen frame. Only a touch that the agent followed and Windows took counts, also one too light to draw: no
    /// hovering, no finger, no button, no answer on either connection, and no pen that rests since before the question.
    /// </summary>
    partial void TouchMirroring(long nowUs)
    {
        if (_mirroring is { } mirroring && pen.LastContactUs == nowUs)
            mirroring.Touched(nowUs);
    }

    partial void EndPicturesNow()
    {
        // A full fence, for an offer that is being made meanwhile, as in StopPicturesNow.
        Interlocked.Increment(ref _stops);
        _mirroring?.End();
    }

    partial void MarkMirroringEnded() => _mirroring?.Mark();

    partial void StopPicturesNow()
    {
        Interlocked.Increment(ref _stopsWaiting);
        _mirroring?.Mark();
    }

    partial void PicturesStopHasTheLock() => Interlocked.Decrement(ref _stopsWaiting);

    partial void StopPicturesOf(ReadOnlySpan<byte> keyId)
    {
        // A full fence, for an offer that is being made meanwhile, as in StopPicturesNow.
        Interlocked.Exchange(ref _removed, keyId.ToArray());
        if (_mirroring is { } mirroring && keyId.SequenceEqual(mirroring.KeyId))
            mirroring.Mark();
    }

    partial void LookAtScreen()
    {
        if ((_mirroring?.Agreed ?? _mirrorQuestion?.Agreed) is not { } agreed)
            return;
        // A screen that can't be read counts as another one.
        var isAgreed = false;
        try
        {
            isAgreed = agreed.Covers(Reach);
        }
        finally
        {
            if (!isAgreed)
                EndPicturesNow();
        }
    }

    // What ends mirroring also answers an open question with no (ADR 0015).
    partial void EndMirroring()
    {
        _mirrorQuestion = null;
        _mirroring?.End();
        _mirroring = null;
    }

    partial void LookAtMirroring(long nowUs)
    {
        // Over its minute, or stopped since: a yes would be worth nothing.
        if (_mirrorQuestion is { } question
            && (nowUs >= question.UntilUs || Volatile.Read(ref _stops) != question.Stops))
        {
            _mirrorQuestion = null;
        }

        if (_mirroring is not { } mirroring)
            return;
        if (mirroring.IsEnded || mirroring.IsOver(nowUs))
            EndMirroring();
        else
            mirroring.Ticked(nowUs);
    }
}
#endif
