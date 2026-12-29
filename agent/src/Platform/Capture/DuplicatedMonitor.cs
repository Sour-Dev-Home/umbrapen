using System.Runtime.InteropServices;
using Umbrapen.Core.Pen;

namespace Umbrapen.Platform.Capture;

/// <summary>
/// Desktop Duplication of one monitor (ADR 0016, step 4): the only place in this program that reads the screen. It holds
/// nothing but calls, because no test may run them; what is decided about them is in <see cref="ScreenCapture"/> and
/// <see cref="OutputPlace"/>. The places in the tables were counted in dxgi.h and dxgi1_2.h of the Windows SDK
/// 10.0.26100.0. A release holds this too, but nothing in it opens one yet (docs/release-listener-plan.md, step 14).
/// </summary>
internal sealed unsafe partial class DuplicatedMonitor : IDesktopFrames
{
    private const int NameLength = 32; // DXGI_OUTPUT_DESC, dxgi.h

    // Places in the tables.
    private const int EnumAdapters1 = 12; // IDXGIFactory1, dxgi.h
    private const int EnumOutputs = 7; // IDXGIAdapter, dxgi.h
    private const int GetDesc = 7; // IDXGIOutput, dxgi.h
    private const int DuplicateOutput = 22; // IDXGIOutput1, dxgi1_2.h
    private const int AcquireNextFrame = 8; // IDXGIOutputDuplication, dxgi1_2.h
    private const int GetFrameDirtyRects = 9;
    private const int GetFrameMoveRects = 10;
    private const int ReleaseTheFrame = 14;

    private static readonly Guid Factory1 = new("770aae78-f26f-4dba-a829-253c83d1b387"); // IDXGIFactory1, dxgi.h
    private static readonly Guid Output1 = new("00cddea8-939b-4b83-a340-a685226666cc"); // IDXGIOutput1, dxgi1_2.h
    private static readonly Guid Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); // ID3D11Texture2D, d3d11.h

    private nint _duplication;

    private DuplicatedMonitor(GraphicsDevice device, nint duplication) =>
        (Device, _duplication) = (device, duplication);

    public GraphicsDevice Device { get; }

    /// <summary>
    /// Begins to read the screen. Null when the monitor isn't there as it was agreed to, or when Windows refuses.
    /// </summary>
    public static DuplicatedMonitor? Open(MonitorPlace monitor)
    {
        if (CreateDXGIFactory1(Factory1, out var factory) != 0)
            return null;
        try
        {
            DuplicatedMonitor? found = null;
            for (uint i = 0; found is null && Next(factory, EnumAdapters1, i, out var adapter); i++)
            {
                try
                {
                    found = OpenOn(adapter, monitor);
                }
                finally
                {
                    Marshal.Release(adapter);
                }
            }

            return found;
        }
        finally
        {
            Marshal.Release(factory);
        }
    }

    public int Acquire(int waitMs, out FrameInfo info, out nint texture)
    {
        FrameInfo read = default;
        nint resource = 0;
        texture = 0;
        var result = ((delegate* unmanaged<nint, uint, FrameInfo*, nint*, int>)
            GraphicsDevice.Call(_duplication, AcquireNextFrame))(_duplication, (uint)waitMs, &read, &resource);
        info = read;
        if (result != 0)
            return result;
        result = Marshal.QueryInterface(resource, Texture2D, out texture);
        Marshal.Release(resource);
        if (result != 0)
            _ = ReleaseFrame();
        return result;
    }

    public int ReleaseFrame() =>
        ((delegate* unmanaged<nint, int>)GraphicsDevice.Call(_duplication, ReleaseTheFrame))(_duplication);

    public int DirtyAreas(Span<DesktopRect> areas, out int count)
    {
        fixed (DesktopRect* first = areas)
            return Areas(GetFrameDirtyRects, first, areas.Length, sizeof(DesktopRect), out count);
    }

    public int MovedAreas(Span<DesktopMove> areas, out int count)
    {
        fixed (DesktopMove* first = areas)
            return Areas(GetFrameMoveRects, first, areas.Length, sizeof(DesktopMove), out count);
    }

    /// <summary>Both lists have the same call: the room in bytes, the list, and how many bytes were used.</summary>
    private int Areas(int place, void* first, int room, int size, out int count)
    {
        uint used = 0;
        var result = ((delegate* unmanaged<nint, uint, void*, uint*, int>)GraphicsDevice.Call(_duplication, place))(
            _duplication, (uint)(room * size), first, &used);
        // When they didn't fit, it says how many bytes they need.
        return IDesktopFrames.Checked(result, used, room, size, out count);
    }

    public void Dispose()
    {
        if (_duplication == 0)
            return;
        Marshal.Release(_duplication);
        _duplication = 0;
        Device.Dispose();
    }

    private static DuplicatedMonitor? OpenOn(nint adapter, MonitorPlace monitor)
    {
        for (uint i = 0; Next(adapter, EnumOutputs, i, out var output); i++)
        {
            try
            {
                // Asked for each time: the corner moves when a monitor to the left comes or goes.
                var (left, top) = MainMonitor.CornerOfAll();
                if (PlaceOf(output) is { } place && place.Is(monitor, left, top))
                    return Duplicate(adapter, output);
            }
            finally
            {
                Marshal.Release(output);
            }
        }

        return null;
    }

    private static DuplicatedMonitor? Duplicate(nint adapter, nint output)
    {
        // Windows asks for a device of the graphics card that the monitor is connected to.
        if (Marshal.QueryInterface(output, Output1, out var output1) != 0)
            return null;
        GraphicsDevice? device = null;
        try
        {
            device = GraphicsDevice.TryCreate(adapter, GraphicsDevice.OfAdapter);
            if (device is null)
                return null;
            nint duplication = 0;
            var result = ((delegate* unmanaged<nint, nint, nint*, int>)GraphicsDevice.Call(output1, DuplicateOutput))(
                output1, device.Handle, &duplication);
            if (result != 0)
                return null;
            var opened = new DuplicatedMonitor(device, duplication);
            device = null;
            return opened;
        }
        finally
        {
            device?.Dispose();
            Marshal.Release(output1);
        }
    }

    private static OutputPlace? PlaceOf(nint output)
    {
        OutputDescription description = default;
        if (((delegate* unmanaged<nint, OutputDescription*, int>)GraphicsDevice.Call(output, GetDesc))(
            output, &description) != 0)
        {
            return null;
        }

        var characters = MemoryMarshal.Cast<ushort, char>(new ReadOnlySpan<ushort>(description.Device, NameLength));
        var end = characters.IndexOf('\0');
        return new OutputPlace(
            new string(end < 0 ? characters : characters[..end]), description.Left, description.Top,
            description.Right, description.Bottom, description.IsAttached != 0, description.Rotation);
    }

    /// <summary>One of a list, from the function at a place in the table. False after the last one.</summary>
    private static bool Next(nint from, int place, uint index, out nint found)
    {
        nint item = 0;
        var result = ((delegate* unmanaged<nint, uint, nint*, int>)GraphicsDevice.Call(from, place))(from, index, &item);
        found = item;
        return result == 0;
    }

    [LibraryImport("dxgi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int CreateDXGIFactory1(in Guid kind, out nint factory);

    /// <summary>DXGI_OUTPUT_DESC, dxgi.h.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct OutputDescription
    {
        public fixed ushort Device[NameLength];
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int IsAttached;
        public uint Rotation;
        public nint Monitor;
    }
}
