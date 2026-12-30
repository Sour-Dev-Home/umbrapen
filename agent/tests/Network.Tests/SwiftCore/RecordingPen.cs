using Umbrapen.Core.Pen;

namespace Umbrapen.Network.Tests.SwiftCore;

/// <summary>In place of Windows' pen: nothing is injected.</summary>
internal sealed class RecordingPen : IPenSink
{
    private bool _isTouching;

    /// <summary>What each contact drew, from its first state to the last one before the pen rose.</summary>
    public List<List<(int X, int Y, uint Pressure)>> Strokes { get; } = [];

    /// <summary>Whether the pen is away from the screen.</summary>
    public bool IsLifted { get; private set; } = true;

    public bool Apply(in PenState state)
    {
        IsLifted = false;
        var touches = state.Contact == PenContact.Contact;
        if (touches && !_isTouching)
            Strokes.Add([]);
        if (touches)
            Strokes[^1].Add((state.X, state.Y, state.Pressure));
        _isTouching = touches;
        return true;
    }

    public bool Lift()
    {
        (_isTouching, IsLifted) = (false, true);
        return true;
    }

    public void Follow(PenRegion monitor) => throw new NotSupportedException("No monitor changes here.");

    public void Dispose()
    {
    }
}
