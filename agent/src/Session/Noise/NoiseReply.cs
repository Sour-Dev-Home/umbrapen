namespace Umbrapen.Session.Noise;

/// <summary>The responder's side of a finished handshake. Whoever drops a handshake disposes it, with its keys.</summary>
/// <param name="initPayload">What the initiator's message carried. It may be a replay: act on nothing yet.</param>
/// <param name="message">The bytes to send back.</param>
/// <param name="keys">The keys, which the initiator has only once it reads the reply.</param>
internal sealed class NoiseReply(byte[] initPayload, byte[] message, NoiseKeys keys) : IDisposable
{
    public byte[] InitPayload { get; } = initPayload;

    public byte[] Message { get; } = message;

    public NoiseKeys Keys { get; } = keys;

    public void Dispose() => Keys.Dispose();
}
