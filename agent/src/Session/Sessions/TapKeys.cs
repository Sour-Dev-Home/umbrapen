using Umbrapen.Core;
using Umbrapen.Core.Keys;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// Turns finger taps (ADR 0013) and the iPad's buttons (ADR 0014) into undo and redo, and remembers the keys that are
/// still to be released. The server calls it under its lock; only <see cref="IsOn"/>, <see cref="AreToolsOn"/>,
/// <see cref="CountedWhileOff"/> and <see cref="LastSentUs"/> may be used from any thread. One for the agent, so that its limits outlive every session. What the server drops never
/// reaches it.
/// </summary>
/// <param name="keyboard">The PC's keyboard.</param>
/// <param name="clock">The server's clock.</param>
internal sealed class TapKeys(IKeyboard keyboard, IClock clock)
{
    private const long MinGapUs = 100_000;
    private const long WindowUs = 10_000_000;
    private const int MaxInWindow = 40;

    // Instead of a time in _lastSentUs.
    private const long Never = long.MinValue;
    private const long Now = long.MaxValue;

    // Virtual-key codes (raw-sources/ms-keyboard-state-and-keys.md). "Z" by its code, never by its place, which is Y on
    // a German keyboard and W on a French one.
    private const ushort Control = 0x11;
    private const ushort Shift = 0x10;
    private const ushort Z = 0x5A;

    private static readonly KeyStroke[] Undo = [new(Control, false), new(Z, false), new(Z, true), new(Control, true)];

    private static readonly KeyStroke[] Redo =
        [new(Control, false), new(Shift, false), new(Z, false), new(Z, true), new(Shift, true), new(Control, true)];

    // When the last taps that counted arrived, oldest first.
    private readonly Queue<long> _counted = new();

    // Releases of keys that Windows took the press of.
    private KeyStroke[] _owed = [];

    private long? _receivedUs;
    private uint? _lastSeq;
    private volatile bool _isOn;
    private volatile bool _areToolsOn;
    private volatile int _countedWhileOff;
    private long _lastSentUs = Never;

    /// <summary>The user's switch. While it is off, a tap that would have counted is only counted.</summary>
    public bool IsOn { get => _isOn; set => _isOn = value; }

    /// <summary>The user's other switch, for the buttons on the iPad.</summary>
    public bool AreToolsOn { get => _areToolsOn; set => _areToolsOn = value; }

    /// <summary>How many taps would have counted while the switch was off, since the start.</summary>
    public int CountedWhileOff => _countedWhileOff;

    /// <summary>When the keys of a tap were last sent, or null. While they are being sent, that is now.</summary>
    public long? LastSentUs => Interlocked.Read(ref _lastSentUs) switch
    {
        Never => null,
        Now => clock.NowMicros,
        var us => us,
    };

    /// <summary>A finger tap that the server lets through. A tap that isn't acted on now is gone.</summary>
    /// <param name="tap">A two-finger or three-finger tap.</param>
    /// <param name="isInTime">Whether it can be dated and isn't too old.</param>
    /// <param name="pen">Asked whether a stroke is open.</param>
    /// <param name="nowUs">When the server took it.</param>
    public void Tap(Message.ButtonEvent tap, bool isInTime, IPenInput pen, long nowUs)
    {
        var keys = tap.Kind == ButtonKind.TwoFingerTap ? Undo : Redo;
        if (!Counts(tap.Seq, isInTime, pen, nowUs))
            return;
        if (IsOn)
            Send(keys);
        else
            _countedWhileOff++;
    }

    /// <summary>A button on the iPad that the server lets through, under the same rules as a tap (ADR 0014).</summary>
    public void Tool(Message.ToolEvent tool, bool isInTime, IPenInput pen, long nowUs)
    {
        var keys = tool.Tool == ToolId.Undo ? Undo : Redo;
        if (Counts(tool.Seq, isInTime, pen, nowUs) && AreToolsOn)
            Send(keys);
    }

    /// <summary>
    /// Whether a press may be acted on, if its switch is on. One order and one pair of limits for taps and buttons.
    /// </summary>
    private bool Counts(uint seq, bool isInTime, IPenInput pen, long nowUs)
    {
        // From the newest press received, counted or not.
        var isTooSoon = _receivedUs is { } received && nowUs - received < MinGapUs;
        _receivedUs = nowUs;
        if (_lastSeq is { } last && !SequenceNumber.IsNewer(seq, last))
            return false;
        _lastSeq = seq;
        while (_counted.TryPeek(out var us) && nowUs - us >= WindowUs)
            _counted.Dequeue();
        // The keyboard last, so that as little as possible lies between the check and the keys.
        if (!isInTime || isTooSoon || _counted.Count >= MaxInWindow || _owed.Length > 0 || pen.IsStrokeOpen
            || keyboard.IsModifierHeld())
        {
            return false;
        }

        _counted.Enqueue(nowUs);
        return true;
    }

    /// <summary>The pen session ended. The limits and what is owed stay.</summary>
    public void EndSession() => _lastSeq = null;

    /// <summary>Sends the releases that are owed, never a press.</summary>
    public void Retry()
    {
        if (_owed.Length > 0)
            _owed = _owed[Math.Clamp(keyboard.Send(_owed), 0, _owed.Length)..];
    }

    private void Send(KeyStroke[] keys)
    {
        // A key can reach the window before the call returns, however long it takes.
        Interlocked.Exchange(ref _lastSentUs, Now);
        int taken;
        try
        {
            // [NEEDS VERIFICATION] That the strokes Windows took, when not all, are the first ones: its page says only
            // that they are inserted serially.
            taken = keyboard.Send(keys);
        }
        finally
        {
            Interlocked.Exchange(ref _lastSentUs, clock.NowMicros);
        }

        _owed = [.. keys.Where((key, i) =>
            key.IsUp && i >= taken && Array.IndexOf(keys, key with { IsUp = false }) < taken)];
    }
}
