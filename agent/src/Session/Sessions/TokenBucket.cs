namespace Umbrapen.Session.Sessions;

/// <summary>Allows a burst, then a steady rate. It starts full. Not safe to use from several threads.</summary>
internal struct TokenBucket(int burst, int perSecond, long nowUs)
{
    private double _tokens = burst;
    private long _atUs = nowUs;

    public bool Has(long nowUs)
    {
        _tokens = Math.Min(burst, _tokens + ((nowUs - _atUs) * (double)perSecond / 1_000_000));
        _atUs = nowUs;
        return _tokens >= 1;
    }

    /// <summary>Only after <see cref="Has"/> said yes.</summary>
    public void Take() => _tokens--;
}
