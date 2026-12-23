using Umbrapen.Core.Keys;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>A keyboard that presses nothing and counts how often it was asked to.</summary>
internal sealed class CountingKeyboard : IKeyboard
{
    public int Sent { get; private set; }

    public bool IsModifierHeld() => false;

    public int Send(ReadOnlySpan<KeyStroke> strokes)
    {
        Sent++;
        return strokes.Length;
    }
}
