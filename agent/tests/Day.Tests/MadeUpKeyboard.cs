using Umbrapen.Core.Keys;

namespace Umbrapen.Day.Tests;

/// <summary>Windows' side of the keyboard for one run of the program, which presses nothing.</summary>
/// <param name="judge">Who hears of a key that goes the same way twice.</param>
/// <param name="mayPress">Judges a press. A key may always go up.</param>
internal sealed class MadeUpKeyboard(Judge judge, Action mayPress) : IKeyboard
{
    private readonly HashSet<ushort> _down = [];

    /// <summary>How often keys were pressed.</summary>
    public int Presses { get; private set; }

    /// <summary>Of the next keys, Windows takes only this many, once. Negative means all.</summary>
    public int TakesOnly { get; set; } = -1;

    public bool IsAnyDown => _down.Count > 0;

    public bool IsModifierHeld() => false;

    public int Send(ReadOnlySpan<KeyStroke> strokes)
    {
        var taken = TakesOnly < 0 ? strokes.Length : Math.Min(TakesOnly, strokes.Length);
        TakesOnly = -1;
        if (!strokes[0].IsUp)
        {
            Presses++;
            mayPress();
        }

        foreach (var key in strokes[..taken])
        {
            if (!(key.IsUp ? _down.Remove(key.VirtualKey) : _down.Add(key.VirtualKey)))
                judge.Broke(Rule.OneUndoForATap, "A key went the same way twice");
        }

        return taken;
    }
}
