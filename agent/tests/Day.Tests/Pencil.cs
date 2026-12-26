using Umbrapen.Core.Protocol;

namespace Umbrapen.Day.Tests;

/// <summary>
/// The Apple Pencil on one iPad: one frame every 10 ms, the end of a stroke three times, and a still pencil's place
/// again and again (spec-v0 §4, rules 3 and 4).
/// </summary>
/// <param name="lastStroke">The number that its strokes go on from.</param>
internal sealed class Pencil(Random random, ushort lastStroke = 0)
{
    private const int EndCopies = 3;

    private ushort _stroke = lastStroke;
    private int _framesLeft;
    private int _framesOfRest;
    private int _endsLeft;
    private int _hoversLeft;
    private bool _isBegun;
    private bool _isEraser;
    private float _x = 0.5f;
    private float _y = 0.5f;

    /// <summary>The number of the stroke that it draws, or drew last.</summary>
    public ushort Stroke => _stroke;

    public bool IsBusy => _framesLeft > 0 || _endsLeft > 0 || _hoversLeft > 0;

    /// <summary>Whether the pencil is on the glass.</summary>
    public bool Touches => _framesLeft > 0;

    /// <param name="frames">How long it draws, in hundredths of a second.</param>
    /// <param name="rest">How many more of them it is held still for.</param>
    /// <param name="hover">How many of them it is held above the glass afterwards.</param>
    public void Begin(int frames, int rest = 0, int hover = 0)
    {
        _stroke++;
        (_framesLeft, _framesOfRest, _endsLeft, _hoversLeft) = (frames + rest, rest, 0, hover);
        (_isBegun, _isEraser) = (false, random.Next(6) == 0);
    }

    public void Lift()
    {
        _framesLeft = Math.Min(_framesLeft, 1);
        _hoversLeft = 0;
    }

    /// <summary>The next frame, or null when the pencil lies on the table.</summary>
    public Func<uint, Message>? Next(ulong now, byte view)
    {
        if (NextPhase() is not { } phase)
            return null;
        if (phase == PenPhase.Move && _framesLeft > _framesOfRest)
        {
            _x = Math.Clamp(_x + ((random.NextSingle() - 0.5f) / 20), 0, 1);
            _y = Math.Clamp(_y + ((random.NextSingle() - 0.5f) / 20), 0, 1);
        }

        var pressure = phase is PenPhase.Down or PenPhase.Move ? 0.6f : 0;
        var sample = new PenSample(
            now, _x, _y, pressure, 1, 0.5f, float.NaN, phase, _isEraser ? SampleTraits.Eraser : SampleTraits.None, 0);
        var stroke = _stroke;
        return seq => new Message.PenFrame(
            seq, stroke, now, new[] { sample }, ReadOnlyMemory<PenSample>.Empty, view);
    }

    private PenPhase? NextPhase()
    {
        if (_framesLeft > 0)
        {
            _framesLeft--;
            if (_framesLeft == 0)
            {
                _endsLeft = EndCopies - 1;
                return PenPhase.Up;
            }

            var phase = _isBegun ? PenPhase.Move : PenPhase.Down;
            _isBegun = true;
            return phase;
        }

        if (_endsLeft > 0)
        {
            _endsLeft--;
            return PenPhase.Up;
        }

        if (_hoversLeft == 0)
            return null;
        _hoversLeft--;
        return _hoversLeft == 0 ? PenPhase.Leave : PenPhase.Hover;
    }
}
