namespace Umbrapen.Session.Sessions;

/// <summary>
/// Limits the key exchanges, which cost real work under the pen's lock (spec-v0 §5), per key id and overall. The
/// server asks only for a packet of a known key id whose tag is right, so junk uses nothing up, and a repeat that it
/// answers from memory never gets here. Not safe to use from several threads: the server takes turns.
/// </summary>
internal sealed class KeyExchangeLimiter(long nowUs)
{
    // Measured (the explicit test HandshakeCostTests in Network.Tests): an answered handshake holds the lock for about
    // 0.2 ms, so 50 a second is about 1% of it. A real device needs one per connection.
    private const int Burst = 40;
    private const int PerSecond = 50;
    private const int BurstPerKey = 8;
    private const int PerKeyPerSecond = 4; // The client resends every 250 ms (spec-v0 §5).

    // Only paired devices and pairing codes get here. With more of them, the one unused for longest starts again full.
    private const int MaxKeys = 32;

    private readonly Dictionary<UInt128, (TokenBucket Bucket, long UsedUs)> _keys = [];
    private TokenBucket _all = new(Burst, PerSecond, nowUs);

    public bool TryTake(UInt128 keyId, long nowUs)
    {
        if (!_keys.TryGetValue(keyId, out var key))
        {
            if (_keys.Count >= MaxKeys)
                _keys.Remove(_keys.MinBy(k => k.Value.UsedUs).Key);
            key = (new TokenBucket(BurstPerKey, PerKeyPerSecond, nowUs), nowUs);
        }

        // Both are asked first, so that a refusal by one takes nothing from the other.
        var allowed = key.Bucket.Has(nowUs) && _all.Has(nowUs);
        if (allowed)
        {
            key.Bucket.Take();
            _all.Take();
        }

        _keys[keyId] = (key.Bucket, nowUs);
        return allowed;
    }
}
