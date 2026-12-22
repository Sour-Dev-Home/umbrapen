namespace Umbrapen.Core.Keys;

/// <summary>One press or release of a key, by its Windows virtual-key code.</summary>
public readonly record struct KeyStroke(ushort VirtualKey, bool IsUp);

/// <summary>The PC's keyboard, as far as a finger tap needs it (ADR 0013). Tests use a recording stand-in.</summary>
public interface IKeyboard
{
    /// <summary>Whether Ctrl, Shift, Alt or a Windows key is down now.</summary>
    bool IsModifierHeld();

    /// <summary>
    /// Sends the strokes in one call and says how many Windows took, counted from the first one. A full number doesn't
    /// prove that they arrived: Windows doesn't report a block by a program of higher integrity (UIPI).
    /// </summary>
    int Send(ReadOnlySpan<KeyStroke> strokes);
}
