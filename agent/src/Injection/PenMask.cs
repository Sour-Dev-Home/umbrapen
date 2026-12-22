namespace Umbrapen.Injection;

/// <summary>PEN_MASK values (raw-sources/ms-pointer-flags-and-injection-sequence.md): which fields are valid.</summary>
[Flags]
internal enum PenMask : uint
{
    None = 0,
    Pressure = 0x1,
    TiltX = 0x4,
    TiltY = 0x8,
}
