namespace Umbrapen.App;

/// <summary>
/// What the user's pauses ask of the port, and which iPad may come back after one (ADR 0012). Nothing here waits, so
/// the window's thread can call it while the port is closing.
/// </summary>
internal sealed class PauseRequests
{
    private readonly Lock _turn = new();
    private string? _returning;
    private bool _isStopAsked;
    private bool _isReturnAsked;

    /// <summary>The user paused: the port must close.</summary>
    /// <param name="connected">
    /// The key id of the iPad that was connected. Without one, an iPad that still hasn't come back from the last pause
    /// may do so after this one.
    /// </param>
    public void Pause(string? connected)
    {
        lock (_turn)
        {
            _returning = connected ?? _returning;
            _isStopAsked = true;
            _isReturnAsked = false;
        }
    }

    /// <summary>
    /// The user resumed. When an iPad may come back, a port that is still open stays open: closing it now would say
    /// goodbye to that iPad, which then forgets its key.
    /// </summary>
    public void Resume()
    {
        lock (_turn)
        {
            _isReturnAsked = _returning is not null;
            if (_isReturnAsked)
                _isStopAsked = false;
        }
    }

    /// <summary>What was asked since the last call: whether to close the port, and for which iPad to open it.</summary>
    public (bool Stop, string? Returning) Take()
    {
        lock (_turn)
        {
            var asked = (_isStopAsked, _isReturnAsked ? _returning : null);
            (_isStopAsked, _isReturnAsked) = (false, false);
            return asked;
        }
    }

    /// <summary>The iPad is back, or its time is over. A pause in the meantime keeps its own answer.</summary>
    public void Forget()
    {
        lock (_turn)
        {
            if (!_isStopAsked && !_isReturnAsked)
                _returning = null;
        }
    }
}
