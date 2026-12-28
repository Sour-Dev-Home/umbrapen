using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Pen;

/// <summary>
/// Finds the strokes that arrived but weren't drawn from their start, for the event log and <c>--log-lost-strokes</c>.
/// It tells an enum or a count and nothing of the stroke itself. From any thread: its lock is never held while something
/// waits.
/// </summary>
/// <param name="lost">Told once for each lost stroke, when it is over. Must not wait or throw.</param>
/// <param name="fine">
/// Told at the end of a session that had any stroke how many were drawn from their start, also when none was. The same
/// holds.
/// </param>
public sealed class StrokeWatch(Action<StrokeLoss, LostPart> lost, Action<int> fine)
{
    // Longer than a pause of the network that a stroke survives, so that "nothing drawn" isn't said too soon.
    private const long SilenceUs = 1_000_000;

    private readonly Lock _turn = new();

    // The newest frame seen, also one that was dropped, and its stroke.
    private uint? _lastSeq;
    private ushort? _stroke;
    private long _lastUs;

    // Of that stroke. It keeps its number once it is over, so that a repeated end doesn't count again.
    private bool _isOver;
    private bool _hasBegun;
    private bool _isFine;
    private bool _isDrawn;

    // Its start arrived and waits for its time, so a later frame that is dropped meanwhile is no loss.
    private bool _isWaiting;
    private StrokeLoss _loss;

    private int _fineStrokes;

    /// <summary>A frame that never reached the pen.</summary>
    public void Miss(Message.PenFrame frame, StrokeLoss why, long nowUs)
    {
        lock (_turn)
        {
            foreach (ref readonly var sample in frame.Real.Span)
            {
                if (IsOfStroke(frame, sample.Phase, nowUs))
                    Lose(why);
                // One whose start still waits isn't over: Follow says what becomes of it.
                if (!_isWaiting)
                    EndAt(sample.Phase, frame);
            }
        }
    }

    /// <summary>
    /// A sample that the follower keeps for a moment. <see cref="Follow"/> says later what became of it.
    /// </summary>
    public void Wait(Message.PenFrame frame, PenPhase phase, long nowUs)
    {
        lock (_turn)
            _isWaiting |= IsOfStroke(frame, phase, nowUs);
    }

    /// <summary>A sample that the follower looked at.</summary>
    /// <param name="frame">The sample's frame.</param>
    /// <param name="phase">What the Pencil did.</param>
    /// <param name="draws">Whether the touch was hard enough to draw.</param>
    /// <param name="why">Why it wasn't drawn, or None. A touch that is too light has no reason.</param>
    /// <param name="nowUs">Now.</param>
    public void Follow(Message.PenFrame frame, PenPhase phase, bool draws, StrokeLoss why, long nowUs)
    {
        lock (_turn)
        {
            if (IsOfStroke(frame, phase, nowUs))
            {
                _isWaiting = false;
                if (why != StrokeLoss.None)
                    Lose(why);
                else
                    Take(phase, draws);
            }

            EndAt(phase, frame);
        }
    }

    /// <summary>Finds a stroke whose end never came. Called often.</summary>
    public void Tick(long nowUs)
    {
        lock (_turn)
        {
            if (nowUs - _lastUs >= SilenceUs)
                Finish();
        }
    }

    /// <summary>The session is over.</summary>
    public void End()
    {
        lock (_turn)
        {
            var hadStrokes = _stroke is not null;
            var fineStrokes = _fineStrokes;
            try
            {
                Finish();
            }
            finally
            {
                // Forgotten before the count is told, whatever becomes of that.
                (_lastSeq, _stroke, _fineStrokes) = (null, null, 0);
                if (hadStrokes)
                    fine(fineStrokes);
            }
        }
    }

    /// <summary>
    /// Whether the sample is a touch of the stroke under way, which it may begin. An end whose stroke was never seen
    /// begins one too: all of its touches were lost on the way.
    /// </summary>
    private bool IsOfStroke(Message.PenFrame frame, PenPhase phase, long nowUs)
    {
        var isTouch = phase is PenPhase.Down or PenPhase.Move;
        if (!isTouch && !IsEnd(phase))
            return false;
        if (_lastSeq is not { } last || SequenceNumber.IsNewer(frame.Seq, last))
            _lastSeq = frame.Seq;
        else if (frame.Seq != last && frame.Stroke != _stroke)
            return false; // Late, and of an earlier stroke.
        if (frame.Stroke != _stroke)
        {
            Finish();
            _stroke = frame.Stroke;
            (_isOver, _hasBegun, _isFine, _isDrawn, _isWaiting, _loss) =
                (false, false, false, false, false, StrokeLoss.None);
            if (!isTouch)
                _loss = StrokeLoss.StartNotReceived;
        }

        _lastUs = nowUs;
        return isTouch && !_isOver;
    }

    private void Take(PenPhase phase, bool draws)
    {
        _hasBegun |= phase == PenPhase.Down;
        if (!draws)
            return;
        _isDrawn = true;
        if (_isFine || _loss != StrokeLoss.None)
            return;
        if (_hasBegun)
        {
            _isFine = true;
            _fineStrokes++;
        }
        else
        {
            _loss = StrokeLoss.StartNotReceived;
        }
    }

    // The first reason counts, and what happens after the start is no loss.
    private void Lose(StrokeLoss why)
    {
        if (!_isFine && !_isWaiting && _loss == StrokeLoss.None)
            _loss = why;
    }

    private void EndAt(PenPhase phase, Message.PenFrame frame)
    {
        if (IsEnd(phase) && frame.Stroke == _stroke)
            Finish();
    }

    private void Finish()
    {
        if (_stroke is null || _isOver)
            return;
        _isOver = true;
        if (_loss != StrokeLoss.None)
            lost(_loss, _isDrawn ? LostPart.Start : LostPart.All);
    }

    private static bool IsEnd(PenPhase phase) => phase is PenPhase.Up or PenPhase.Cancel;
}
