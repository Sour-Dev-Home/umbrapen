#if DEBUG
using System.Security.Cryptography;
using Umbrapen.Core.Delay;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// The server's part in mirroring (ADR 0016, step 2), in development builds only. There is no question on the PC yet:
/// a start option stands in for it, so one offer is made per start of the program and never another.
/// </summary>
internal sealed partial class SessionServer
{
    private volatile Mirroring? _mirroring;
    private bool _isOffered;

    // Ends that are waiting for the server's lock: what is offered meanwhile is marked at once.
    private int _stopsWaiting;

    // The device removed last. It stays: a removed key id never comes back, because every pairing makes a new one.
    private byte[]? _removed;

    /// <summary>Where pictures come from, or null while mirroring is off.</summary>
    public Func<IPictureSource>? Pictures { get; private set; }

    public MirrorTimings? MirrorTimings { get; private set; }

    /// <summary>The running mirroring. Read without the server's lock.</summary>
    public Mirroring? CurrentMirroring => _mirroring;

    /// <summary>Told when mirroring stopped because of a failure, or null. Called on mirroring's own thread.</summary>
    public Action<Exception>? MirrorFailed { get; private set; }

    /// <summary>Makes what paces the sending of pictures, one for each connection; null waits in milliseconds.</summary>
    public Func<WaitHandle>? MirrorTurns { get; private set; }

    public void EnableMirroring(
        Func<IPictureSource> pictures, MirrorTimings? timings = null, Action<Exception>? failed = null,
        Func<WaitHandle>? turns = null)
    {
        lock (_turn)
            (Pictures, MirrorTimings, MirrorFailed, MirrorTurns) = (pictures, timings, failed, turns);
    }

    /// <summary>To the open pen session only, after its Hello, and only while the pen may draw.</summary>
    partial void OfferMirroring(Active active, long nowUs)
    {
        if (Pictures is null || _isOffered || _withheldTurns > 0 || HasMissedTicks(nowUs)
            || _pairing is not null || nowUs <= _code?.ValidUntilUs)
        {
            return;
        }

        _isOffered = true;
        var mirroring = Mirroring.Create(clock, MirrorTimings, out var agentKey, out var clientKey, active.KeyId);
        try
        {
            var offer = active.Link.Send(
                seq => new Message.MirrorOffer(seq, mirroring.Number, agentKey, clientKey));
            if (offer is null)
            {
                mirroring.End();
                return;
            }

            _mirroring = mirroring;
            // A full fence, as the increment is on the other side: either the end sees this mirroring, or this sees it.
            Interlocked.MemoryBarrier();
            if (Volatile.Read(ref _stopsWaiting) > 0 || active.KeyId.AsSpan().SequenceEqual(Volatile.Read(ref _removed)))
                mirroring.Mark();
            active.Peer.Send(offer);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(agentKey);
            CryptographicOperations.ZeroMemory(clientKey);
        }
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

    partial void EndMirroring()
    {
        _mirroring?.End();
        _mirroring = null;
    }

    partial void LookAtMirroring(long nowUs)
    {
        if (_mirroring is { } mirroring && (mirroring.IsEnded || mirroring.IsOver(nowUs)))
            EndMirroring();
    }
}
#endif
