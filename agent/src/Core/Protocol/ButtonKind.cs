namespace Umbrapen.Core.Protocol;

/// <summary>Which gesture, of the pen or of fingers, a <see cref="Message.ButtonEvent"/> reports.</summary>
public enum ButtonKind
{
    Unknown = 0,
    DoubleTap = 1,
    Squeeze = 2,
    TwoFingerTap = 3,
    ThreeFingerTap = 4,
}
