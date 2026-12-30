using System.ComponentModel;
using Umbrapen.Core.Pen;

namespace Umbrapen.Injection;

/// <summary>Sends pen states to Windows as a pen. Not thread-safe: one caller at a time.</summary>
public sealed class SyntheticPointerSink : IPenSink
{
    private readonly Func<IPenDevice> _open;
    private PenSequence _sequence;
    private IPenDevice? _device;

    /// <summary>The tool this device was last used as, or null for a new one.</summary>
    private bool? _isErasing;
    private bool _disposed;

    /// <exception cref="Win32Exception">Windows refused to create the pen device.</exception>
    public SyntheticPointerSink(PenRegion region)
        : this(region, () => new SyntheticPenDevice())
    {
    }

    internal SyntheticPointerSink(PenRegion region, Func<IPenDevice> open)
    {
        _sequence = new PenSequence(region);
        _open = open;
        _device = open();
    }

    /// <summary>How many states Windows refused.</summary>
    public int Failures { get; private set; }

    /// <summary>The Windows error code of the last refusal, or 0.</summary>
    public int LastError { get; private set; }

    /// <inheritdoc/>
    /// <exception cref="Win32Exception">The device had to be replaced, and Windows refused to create one.</exception>
    public bool Apply(in PenState state)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        TakeTool(state);
        // An iPad without hover never sends one, and two things need it (docs/reference/target-apps.md). Windows
        // delivers an eraser only when the pen hovered inverted before it touched; otherwise it arrives as the tip.
        // And Krita lost strokes that touched without hovering when the pen was new, or the drawing was. The agent can't
        // know when a drawing is new, so every stroke hovers. Some hovered a moment before too (StrokeFollower.Holding.cs),
        // and hover again here: so it was tried.
        var hoversFirst = _sequence.StartsTouching(state);
        if ((!hoversFirst || TrySend(state with { Contact = PenContact.Hover })) && TrySend(state))
            return true;

        Failures++;
        // Windows may or may not hold a contact now, even a refused first one. Unless it accepts an Up, only removing
        // the device is certain to end it.
        if (_sequence.TryNext(default, out var lift) && lift.Flags.HasFlag(PointerFlags.Up) && TrySend(default))
            return false;
        RemoveDevice();
        return false;
    }

    public bool Lift() => _disposed || Apply(default);

    /// <summary>
    /// The last limit before Windows moves with the monitor. The old device goes, and the next use opens a new one:
    /// whether Windows needs that after a change of its monitors is unknown [NEEDS VERIFICATION].
    /// </summary>
    public void Follow(PenRegion monitor)
    {
        if (_disposed)
            return;
        RemoveDevice();
        _sequence = new PenSequence(monitor);
    }

    public void Dispose()
    {
        Lift();
        _disposed = true;
        _device?.Dispose();
    }

    /// <summary>
    /// Gives the other tool a pen of its own. For a while after an eraser stroke, Windows delivers the same device's
    /// tip as an eraser, whatever it is sent (docs/reference/target-apps.md).
    /// </summary>
    private void TakeTool(in PenState state)
    {
        if (state.Contact == PenContact.OutOfRange)
            return;
        var isErasing = (state.Buttons & PenButtons.Eraser) != 0;
        if (_isErasing == isErasing)
            return;
        if (_isErasing is not null)
        {
            // If Windows refuses the lift, removing the device ends the contact.
            TrySend(default);
            RemoveDevice();
        }

        // Before the tool is noted: if Windows gives no device, the next one is new too.
        _device ??= _open();
        _isErasing = isErasing;
    }

    private void RemoveDevice()
    {
        _device?.Dispose();
        _device = null;
        _isErasing = null;
        _sequence.Reset();
    }

    private bool TrySend(in PenState state)
    {
        if (!_sequence.TryNext(state, out var frame))
            return true;
        _device ??= _open();
        var error = _device.Inject(frame);
        if (error != 0)
        {
            LastError = error;
            return false;
        }

        _sequence.Accept(frame);
        return true;
    }
}
