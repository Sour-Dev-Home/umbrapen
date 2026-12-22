namespace Umbrapen.Injection;

/// <summary>PEN_FLAG values (raw-sources/ms-pointer-flags-and-injection-sequence.md).</summary>
[Flags]
internal enum PenFlags : uint
{
    None = 0,
    Barrel = 0x1,
    Inverted = 0x2,
    Eraser = 0x4,
}
