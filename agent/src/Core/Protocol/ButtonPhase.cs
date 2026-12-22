namespace Umbrapen.Core.Protocol;

/// <summary>
/// Only a squeeze sends <see cref="Began"/>; a tap of any kind, and the undo and redo buttons, have just an end.
/// </summary>
public enum ButtonPhase
{
    Unknown = 0,
    Began = 1,
    Ended = 2,
}
