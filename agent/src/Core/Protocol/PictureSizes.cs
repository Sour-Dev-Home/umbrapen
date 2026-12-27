#if DEBUG
namespace Umbrapen.Core.Protocol;

/// <summary>
/// The sizes of the packets to a client that takes tiles (spec-v0 §5, "Sizes"; ADR 0023). They are few, so that a packet's
/// size hardly tells what changed on the screen. In development builds only, as mirroring is.
/// </summary>
public static class PictureSizes
{
    /// <summary>What sealing adds: the packet's header and its tag.</summary>
    public const int SealBytes = 29;

    /// <summary>
    /// The largest JPEG of a picture, for every client: with the longer header it just fills the largest packet.
    /// </summary>
    public const int MaxJpegBytes = PictureCodec.MaxBytes - PictureCodec.CanvasHeaderBytes;

    private const int Smallest = 8_000;
    private const int Step = 64_000;

    /// <summary>How long this content must be with its padding, so that its sealed packet has one of the sizes.</summary>
    /// <param name="content">Its bytes without padding, at most <see cref="PictureCodec.MaxBytes"/>.</param>
    public static int Padded(int content)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(content, PictureCodec.MaxBytes);
        var needed = content + SealBytes;
        var size = Smallest;
        while (size < needed)
            size += Math.Min(size, Step);
        // The last step is a shorter one.
        return Math.Min(size, PictureCodec.MaxBytes + SealBytes) - SealBytes;
    }
}
#endif
