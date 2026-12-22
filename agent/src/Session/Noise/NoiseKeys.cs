namespace Umbrapen.Session.Noise;

/// <summary>What a finished handshake gives: one key per direction. Both start at counter 0.</summary>
internal sealed class NoiseKeys : IDisposable
{
    private readonly byte[] _handshakeHash;

    internal NoiseKeys(SealingKey fromInitiator, SealingKey fromResponder, byte[] handshakeHash) =>
        (FromInitiator, FromResponder, _handshakeHash) = (fromInitiator, fromResponder, handshakeHash);

    public SealingKey FromInitiator { get; }

    public SealingKey FromResponder { get; }

    /// <summary>The same on both sides, and different for every handshake. Not secret.</summary>
    public ReadOnlySpan<byte> HandshakeHash => _handshakeHash;

    public void Dispose()
    {
        FromInitiator.Dispose();
        FromResponder.Dispose();
    }
}
