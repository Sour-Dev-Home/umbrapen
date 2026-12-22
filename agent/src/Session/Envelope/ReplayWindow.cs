namespace Umbrapen.Session.Envelope;

/// <summary>
/// Remembers which of the last 64 counters were accepted (spec-v0 §5). Ask with <see cref="IsNew"/> before decrypting,
/// and call <see cref="Accept"/> only after decryption succeeded, so a forged packet changes nothing.
/// </summary>
internal sealed class ReplayWindow
{
    private const int Size = 64; // The bits of _seen.

    private bool _started;
    private ulong _highest;
    private ulong _seen; // Bit n is set when _highest - n was accepted.

    public bool IsNew(ulong counter)
    {
        if (!_started || counter > _highest)
            return true;
        var age = _highest - counter;
        return age < Size && (_seen & (1ul << (int)age)) == 0;
    }

    /// <summary>Records a counter for which <see cref="IsNew"/> was true.</summary>
    public void Accept(ulong counter)
    {
        if (_started && counter <= _highest)
        {
            _seen |= 1ul << (int)(_highest - counter);
            return;
        }

        var jump = counter - _highest;
        _seen = _started && jump < Size ? (_seen << (int)jump) | 1 : 1;
        _highest = counter;
        _started = true;
    }
}
