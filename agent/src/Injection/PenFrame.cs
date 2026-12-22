namespace Umbrapen.Injection;

/// <summary>One pen input exactly as it goes to Windows.</summary>
internal readonly record struct PenFrame(
    PointerFlags Flags, int X, int Y, uint Pressure, int TiltXDeg, int TiltYDeg, PenFlags PenFlags);
