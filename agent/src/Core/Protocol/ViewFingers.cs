namespace Umbrapen.Core.Protocol;

/// <summary>
/// The <c>fingers</c> of a <c>ShownView</c> (spec-v0 §3): with how many fingers the user lets the iPad move the view.
/// Unknown bits are kept.
/// </summary>
[Flags]
public enum ViewFingers
{
    None = 0,

    /// <summary>One finger moves it.</summary>
    One = 1 << 0,

    /// <summary>Two fingers zoom and move it.</summary>
    Two = 1 << 1,
}
