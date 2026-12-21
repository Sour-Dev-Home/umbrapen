namespace Umbrapen.Core.Protocol;

/// <summary>A double-tap sends only <see cref="Ended"/>.</summary>
public enum ButtonPhase
{
    Unknown = 0,
    Began = 1,
    Ended = 2,
}
