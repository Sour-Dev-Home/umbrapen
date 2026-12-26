namespace Umbrapen.App;

/// <summary>What keeps an iPad out although the port is open, the more important the higher.</summary>
internal enum KeptOut
{
    None,

    /// <summary>A device on another network was turned away. It may be the iPad.</summary>
    FromOutside,

    /// <summary>Windows keeps failing to give connections (S3b).</summary>
    Broken,
}
