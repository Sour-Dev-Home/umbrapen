namespace Umbrapen.Core.Pen;

[Flags]
public enum PenButtons
{
    None = 0,
    Barrel = 1 << 0,
    Eraser = 1 << 1,
}
