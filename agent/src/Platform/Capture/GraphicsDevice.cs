#if DEBUG
using System.Runtime.InteropServices;
using Umbrapen.Core.Pen;

namespace Umbrapen.Platform.Capture;

/// <summary>What of D3D11_TEXTURE2D_DESC says whether a texture is a picture of the agreed monitor.</summary>
internal readonly record struct TextureShape(int Width, int Height, uint Format, uint Samples);

/// <summary>
/// The few calls to Direct3D 11 that copy a part of a texture and read it. No package: each call goes to its place in
/// the interface's table, counted in d3d11.h of the Windows SDK 10.0.26100.0. One thread uses it. Results are Windows'
/// own, 0 for success. In development builds only.
/// </summary>
internal sealed unsafe partial class GraphicsDevice : IDisposable
{
    /// <summary>DXGI_FORMAT_B8G8R8A8_UNORM, dxgiformat.h, which a picture of the desktop always has.</summary>
    public const uint Bgra8 = 87;

    /// <summary>D3D_DRIVER_TYPE_UNKNOWN, d3dcommon.h: the one that goes with a given adapter.</summary>
    public const uint OfAdapter = 0;

    /// <summary>D3D_DRIVER_TYPE_WARP, d3dcommon.h: Windows' own software device, which has no monitor. For tests.</summary>
    public const uint Software = 5;

    private const uint SdkVersion = 7; // D3D11_SDK_VERSION, d3d11.h
    private const uint OnCard = 0; // D3D11_USAGE_DEFAULT, d3d11.h, line 1219 of the same SDK
    private const uint Staging = 3; // D3D11_USAGE_STAGING, d3d11.h
    private const uint CpuReadsAndWrites = 0x2_0000 | 0x1_0000; // D3D11_CPU_ACCESS_READ and _WRITE, d3d11.h
    private const uint ReadAndWrite = 3; // D3D11_MAP_READ_WRITE, d3d11.h

    // Places in the tables, d3d11.h.
    private const int CreateTexture2D = 5; // ID3D11Device
    private const int MapSubresource = 14; // ID3D11DeviceContext
    private const int UnmapSubresource = 15;
    private const int CopySubresourceRegion = 46;
    private const int GetDesc = 10; // ID3D11Texture2D

    private nint _device;
    private nint _context;

    private GraphicsDevice(nint device, nint context) => (_device, _context) = (device, context);

    /// <summary>ID3D11Device.</summary>
    public nint Handle => _device;

    /// <summary>Null when Windows makes none.</summary>
    /// <param name="adapter">IDXGIAdapter, or 0 with <see cref="Software"/>.</param>
    /// <param name="driver">The kind of device.</param>
    public static GraphicsDevice? TryCreate(nint adapter, uint driver) =>
        D3D11CreateDevice(adapter, driver, 0, 0, 0, 0, SdkVersion, out var device, 0, out var context) == 0
            ? new GraphicsDevice(device, context)
            : null;

    /// <summary>Makes a texture in memory that the processor can read and clear.</summary>
    public int CreateReadable(int width, int height, out nint texture) =>
        Create(width, height, Staging, CpuReadsAndWrites, out texture);

    /// <summary>
    /// Makes a texture on the graphics card that only <see cref="CopyArea"/> reaches. What it holds at first, Windows leaves
    /// open.
    /// </summary>
    public int CreateOnCard(int width, int height, out nint texture) => Create(width, height, OnCard, 0, out texture);

    private int Create(int width, int height, uint usage, uint access, out nint texture)
    {
        var description = new TextureDescription
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Bgra8,
            Samples = 1,
            Usage = usage,
            CpuAccess = access,
        };
        nint made = 0;
        var result = ((delegate* unmanaged<nint, TextureDescription*, nint, nint*, int>)Call(_device, CreateTexture2D))(
            _device, &description, 0, &made);
        texture = made;
        return result;
    }

    public static TextureShape ShapeOf(nint texture)
    {
        TextureDescription description = default;
        ((delegate* unmanaged<nint, TextureDescription*, void>)Call(texture, GetDesc))(texture, &description);
        return new TextureShape(
            (int)description.Width, (int)description.Height, description.Format, description.Samples);
    }

    /// <summary>
    /// Copies an area to a place in another texture. It must lie inside both: Windows leaves open what happens otherwise.
    /// The copy only begins here; <see cref="Map"/> waits for it, of either texture.
    /// </summary>
    /// <param name="from">The texture with the area.</param>
    /// <param name="area">Where it lies there.</param>
    /// <param name="to">The other texture.</param>
    /// <param name="left">Where the area's upper left corner goes.</param>
    /// <param name="top">The same.</param>
    public void CopyArea(nint from, PenRegion area, nint to, int left = 0, int top = 0)
    {
        var box = new Box
        {
            Left = (uint)area.Left,
            Top = (uint)area.Top,
            Right = (uint)(area.Left + area.Width),
            Bottom = (uint)(area.Top + area.Height),
            Back = 1,
        };
        ((delegate* unmanaged<nint, nint, uint, uint, uint, uint, nint, uint, Box*, void>)
            Call(_context, CopySubresourceRegion))(
                _context, to, 0, (uint)left, (uint)top, 0, from, 0, &box);
    }

    /// <summary>The pixels of a texture from <see cref="CreateReadable"/>, until <see cref="Unmap"/>.</summary>
    public int Map(nint texture, out nint pixels, out int stride)
    {
        Mapped mapped = default;
        var result = ((delegate* unmanaged<nint, nint, uint, uint, uint, Mapped*, int>)
            Call(_context, MapSubresource))(_context, texture, 0, ReadAndWrite, 0, &mapped);
        (pixels, stride) = (mapped.Pixels, (int)mapped.RowPitch);
        return result;
    }

    public void Unmap(nint texture) =>
        ((delegate* unmanaged<nint, nint, uint, void>)Call(_context, UnmapSubresource))(_context, texture, 0);

    public void Dispose()
    {
        if (_device == 0)
            return;
        Marshal.Release(_context);
        Marshal.Release(_device);
        (_device, _context) = (0, 0);
    }

    /// <summary>The function at a place in a COM object's table.</summary>
    internal static void* Call(nint instance, int place) => (*(void***)instance)[place];

    [LibraryImport("d3d11.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int D3D11CreateDevice(
        nint adapter, uint driver, nint software, uint flags, nint levels, uint levelCount, uint sdkVersion,
        out nint device, nint level, out nint context);

    /// <summary>D3D11_TEXTURE2D_DESC, d3d11.h.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct TextureDescription
    {
        public uint Width;
        public uint Height;
        public uint MipLevels;
        public uint ArraySize;
        public uint Format;
        public uint Samples;
        public uint SampleQuality;
        public uint Usage;
        public uint BindFlags;
        public uint CpuAccess;
        public uint MiscFlags;
    }

    /// <summary>D3D11_BOX, d3d11.h. Right, bottom and back are outside it.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Box
    {
        public uint Left;
        public uint Top;
        public uint Front;
        public uint Right;
        public uint Bottom;
        public uint Back;
    }

    /// <summary>D3D11_MAPPED_SUBRESOURCE, d3d11.h.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Mapped
    {
        public nint Pixels;
        public uint RowPitch;
        public uint DepthPitch;
    }
}
#endif
