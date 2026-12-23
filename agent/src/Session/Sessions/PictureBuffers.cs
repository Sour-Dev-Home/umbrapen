#if DEBUG
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;

namespace Umbrapen.Session.Sessions;

/// <summary>The two buffers that every picture of one mirroring passes through. Only the sending thread uses them.</summary>
internal sealed class PictureBuffers
{
    /// <summary>The picture before it is sealed.</summary>
    public byte[] Inside { get; } = new byte[PictureCodec.MaxBytes];

    public byte[] Packet { get; } = new byte[PictureChannel.MaxFromAgentBytes];

    /// <summary>Leaves nothing of the last pictures in memory. By the thread that made them, when it is done.</summary>
    public void Clear()
    {
        Array.Clear(Inside);
        Array.Clear(Packet);
    }
}
#endif
