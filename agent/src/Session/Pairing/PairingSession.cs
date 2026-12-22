using System.Security.Cryptography;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Noise;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Pairing;

/// <summary>
/// A device that proved it saw the QR code: first it waits for the user, then it gets its own key (spec-v0 §5,
/// "Pairing", steps 3 to 5). Not safe to use from several threads: the server takes turns.
/// </summary>
internal sealed class PairingSession(SessionLink link, IPeer peer, PairingRequest request, long nowUs)
{
    private const long AnswerWithinUs = 60_000_000;
    private const long SendKeyForUs = 5_000_000;
    private const long SendKeyEveryUs = 250_000;

    private long _deadlineUs = nowUs + AnswerWithinUs;
    private long _nextKeyUs;

    public SessionLink Link { get; } = link;

    /// <summary>Where the last valid packet came from.</summary>
    public IPeer Peer { get; set; } = peer;

    public PairingRequest Request { get; } = request;

    /// <summary>The device's own key id and key. Null until the user allowed it.</summary>
    public (byte[] KeyId, byte[] Key)? Allowed { get; private set; }

    public bool IsOver(long nowUs) => Link.MustEnd(nowUs) || nowUs > _deadlineUs;

    public void Allow(long nowUs)
    {
        Allowed = (
            RandomNumberGenerator.GetBytes(Datagram.KeyIdBytes), RandomNumberGenerator.GetBytes(SealingKey.KeyBytes));
        _deadlineUs = nowUs + SendKeyForUs;
        _nextKeyUs = nowUs;
    }

    /// <summary>The next copy of the key when one is due, otherwise null.</summary>
    public byte[]? DueKey(long nowUs)
    {
        if (Allowed is not { } own || nowUs < _nextKeyUs)
            return null;
        _nextKeyUs = nowUs + SendKeyEveryUs;
        return Link.Send(seq => new Message.PairingKey(seq, own.KeyId, own.Key));
    }

    /// <summary>True when the client says that it stored the key it was given.</summary>
    public bool IsConfirmedBy(Message.PairingKeyAck ack) =>
        Allowed is { } own && ack.KeyId.Span.SequenceEqual(own.KeyId);
}
