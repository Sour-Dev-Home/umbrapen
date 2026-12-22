namespace Umbrapen.Injection;

/// <summary>The POINTER_FLAG values a pen sequence needs (raw-sources/ms-pointer-flags-and-injection-sequence.md).</summary>
[Flags]
internal enum PointerFlags : uint
{
    None = 0,
    InRange = 0x2,
    InContact = 0x4,
    Down = 0x1_0000,
    Update = 0x2_0000,
    Up = 0x4_0000,
}
