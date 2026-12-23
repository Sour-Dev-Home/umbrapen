#if DEBUG
using System.Runtime.InteropServices;

namespace Umbrapen.Platform.Capture;

/// <summary>
/// DXGI_OUTDUPL_FRAME_INFO, dxgi1_2.h: what Windows says about a picture of the desktop. The pointer's place and shape
/// are never read: the first version leaves the pointer to Windows (ADR 0016).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FrameInfo
{
    /// <summary>0 when only the mouse pointer changed.</summary>
    public long LastPresentTime;
    public long LastMouseUpdateTime;
    public uint AccumulatedFrames;
    public int RectsCoalesced;

    /// <summary>Not 0 when there may be content that Windows blacked out.</summary>
    public int ProtectedContentMaskedOut;
    public int PointerX;
    public int PointerY;
    public int PointerVisible;
    public uint TotalMetadataBufferSize;
    public uint PointerShapeBufferSize;
}
#endif
