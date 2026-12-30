using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Pen;

/// <summary>Which part of the monitor the iPad covers.</summary>
public sealed partial class StrokeFollower
{
    private AreaMapper? _mapper;

    // Volatile, so that the pictures and the window read it without a lock. Its last number outlives the session, so that
    // nothing from an earlier one passes for this one's.
    private volatile PenView? _view;
    private byte _lastViewNumber;

    private (uint Seq, float Width, float Height)? _surface;

    // Volatile too, and a class, so that a reader without the lock never gets half of two monitors.
    private volatile MonitorEdges _monitor = new(screen);

    /// <summary>What the iPad covers now, or null before its surface is known. From any thread.</summary>
    public PenView? View => _view;

    /// <summary>The monitor that the pen has now. From any thread.</summary>
    public PenRegion Monitor => _monitor.Region;

    /// <summary>
    /// The monitor has other edges: the pen leaves where it is, only a new Down touches again, and the view goes back to
    /// its start. When the lift fails it throws and the pen keeps the old edges, so that the caller can try again.
    /// Nothing happens after <see cref="LetGo"/>.
    /// </summary>
    public void Follow(PenRegion monitor)
    {
        if (_isLetGo || monitor == Monitor)
            return;
        // First: Windows ends a contact only where it last was, and a lift that throws leaves all as it is.
        Interrupt();
        sink.Follow(monitor);
        _monitor = new MonitorEdges(monitor);
        if (_surface is { } surface)
            Show(PenView.Start(monitor, (surface.Width, surface.Height)), isNewSurface: true);
    }

    /// <summary>Moves the view, as near to the wish as the monitor allows.</summary>
    public void ShowView(Message.WantedView wanted, long nowUs)
    {
        Settle();
        if (_surface is { } surface && !IsStrokeOpen(nowUs))
            Show(PenView.Nearest(Monitor, (surface.Width, surface.Height), wanted));
    }

    /// <summary>
    /// The client's surface size, unless a newer one was set before. Nothing moves before it is known, because it
    /// decides the scale.
    /// </summary>
    /// <param name="seq">The number of the message that says so.</param>
    /// <param name="width">The width, in the client's own unit.</param>
    /// <param name="height">The height, in the same unit.</param>
    /// <param name="hasOwnFeel">
    /// Whether the client changes the pressure itself (ADR 0017). The first call of a session decides it.
    /// </param>
    public void SetSurface(uint seq, float width, float height, bool hasOwnFeel = false)
    {
        Settle();
        if (_surface is { } last && !SequenceNumber.IsNewer(seq, last.Seq))
            return;
        var before = _surface;
        if (before is null)
            _hasOwnFeel = hasOwnFeel;
        _surface = (seq, width, height);
        if (before is { } old && _view is { } view)
        {
            if (old.Width != width || old.Height != height)
                Show(PenView.Turned(view.Shown, Monitor, (old.Width, old.Height), (width, height)), isNewSurface: true);
        }
        else
        {
            Show(PenView.Start(Monitor, (width, height)), isNewSurface: true);
        }
    }

    /// <summary>Lets the iPad cover this part of the monitor from now on. The same as before changes nothing.</summary>
    private void Show(PenRegion part, bool isNewSurface = false)
    {
        if (_surface is not { } surface || (!isNewSurface && _view?.Shown == part))
            return;
        // The place of a touch that waits is another pixel now too.
        var dropped = TakeHeld();
        // 0 means none on the wire.
        _lastViewNumber = _lastViewNumber == byte.MaxValue ? (byte)1 : (byte)(_lastViewNumber + 1);
        _mapper = new AreaMapper(part, surface.Width, surface.Height);
        _view = new PenView(_lastViewNumber, Monitor, part);
        try
        {
            // The same place on the surface is another pixel now, so a contact would draw a jump.
            Raise();
        }
        finally
        {
            NoteDropped(dropped, StrokeLoss.OlderView);
        }
    }

    private sealed record MonitorEdges(PenRegion Region);
}
