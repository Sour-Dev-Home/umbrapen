namespace Umbrapen.Core.Protocol;

/// <summary>Which pen gesture a <see cref="Message.ButtonEvent"/> reports.</summary>
public enum ButtonKind
{
    Unknown = 0,
    DoubleTap = 1,
    Squeeze = 2,
}
