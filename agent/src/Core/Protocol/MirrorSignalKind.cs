namespace Umbrapen.Core.Protocol;

/// <summary>What the iPad tells about a mirroring with a <see cref="Message.MirrorSignal"/> (ADR 0016).</summary>
public enum MirrorSignalKind
{
    Unknown = 0,

    /// <summary>A finger or the Pencil touches the glass.</summary>
    Touch = 1,

    /// <summary>The user stopped the mirroring there, or the page was hidden.</summary>
    Stop = 2,
}
