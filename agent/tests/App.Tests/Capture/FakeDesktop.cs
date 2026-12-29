using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Umbrapen.Core.Pen;
using Umbrapen.Platform.Capture;

namespace Umbrapen.App.Tests.Capture;

/// <summary>
/// A monitor that doesn't exist: made-up pixels in a texture of Windows' software device, which has no monitor. The
/// real calls that read a screen are never made in a test (ADR 0016, step 4).
/// </summary>
internal sealed unsafe class FakeDesktop : IDesktopFrames
{
    public const int WaitTimeout = unchecked((int)0x887A_0027); // DXGI_ERROR_WAIT_TIMEOUT, dxgi-error
    public const int AccessLost = unchecked((int)0x887A_0026); // DXGI_ERROR_ACCESS_LOST, dxgi-error

    private readonly nint _texture;
    private readonly int _width;
    private readonly int _height;
    private volatile bool _isDisposed;

    public FakeDesktop(int width, int height)
    {
        (_width, _height) = (width, height);
        Device = GraphicsDevice.TryCreate(0, GraphicsDevice.Software)
            ?? throw new InvalidOperationException("No software device.");
        Assert.Equal(0, Device.CreateReadable(width, height, out _texture));
    }

    public GraphicsDevice Device { get; }

    /// <summary>What the next wait gives: 0 for a new picture.</summary>
    public int Result { get; set; }

    public int ReleaseResult { get; set; }

    public int MapResult { get; set; }

    public FrameInfo Info { get; set; } = new() { LastPresentTime = 1, AccumulatedFrames = 1 };

    /// <summary>What Windows reports as changed in the picture that is held.</summary>
    public DesktopRect[] Dirty { get; set; } = [];

    public DesktopMove[] Moved { get; set; } = [];

    /// <summary>What both lists give instead, or 0.</summary>
    public int AreasResult { get; set; }

    /// <summary>What the second list gives instead, after it was written, or 0.</summary>
    public int MovedResult { get; set; }

    /// <summary>When both lists were given.</summary>
    public Action? WhileReporting { get; set; }

    public Action? WhileWaiting { get; set; }

    public Action? WhileMapping { get; set; }

    /// <summary>After each result was decided.</summary>
    public Action? WhileMapped { get; set; }

    public Action? WhileReleasing { get; set; }

    /// <summary>At the first end, while the device is still there.</summary>
    public Action? WhileEnding { get; set; }

    /// <summary>"map", "release" and "unmap", in the order they came. A test adds its own.</summary>
    public List<string> Steps { get; } = [];

    /// <summary>
    /// The threads that called the monitor, the card's context or their end. What a test itself does with
    /// <see cref="Device"/> doesn't count.
    /// </summary>
    public ConcurrentDictionary<int, string> Threads { get; } = [];

    public int Asked { get; private set; }

    public int WaitedMs { get; private set; }

    public bool IsHeld { get; private set; }

    public int Ends { get; private set; }

    /// <summary>References to the texture that nobody gave back.</summary>
    public int Leaked { get; private set; }

    /// <summary>Paints the whole monitor. Colours are 0xAARRGGBB.</summary>
    public void Paint(Func<int, int, uint> colour)
    {
        Assert.Equal(0, Device.Map(_texture, out var pixels, out var stride));
        for (var y = 0; y < _height; y++)
        {
            var row = new Span<uint>((byte*)pixels + ((long)y * stride), _width);
            for (var x = 0; x < _width; x++)
                row[x] = colour(x, y);
        }

        Device.Unmap(_texture);
    }

    /// <summary>Names these areas as changed.</summary>
    public void Report(params PenRegion[] changed) =>
        Dirty = [.. changed.Select(area => new DesktopRect
        {
            Left = area.Left,
            Top = area.Top,
            Right = area.Left + area.Width,
            Bottom = area.Top + area.Height,
        })];

    /// <summary>One colour inside an area of the monitor, and another around it.</summary>
    public void Paint(PenRegion area, uint inside, uint outside) => Paint((x, y) =>
        area.Contains(new PenRegion(x, y, 1, 1)) ? inside : outside);

    private void Note([CallerMemberName] string call = "") => Threads.TryAdd(Environment.CurrentManagedThreadId, call);

    public int Acquire(int waitMs, out FrameInfo info, out nint texture)
    {
        Note();
        Assert.False(IsHeld);
        Asked++;
        WaitedMs = waitMs;
        WhileWaiting?.Invoke();
        (info, texture) = (Result == 0 ? Info : default, 0);
        if (Result != 0)
            return Result;
        Marshal.AddRef(_texture);
        (texture, IsHeld) = (_texture, true);
        return 0;
    }

    public int ReleaseFrame()
    {
        Note();
        Assert.True(IsHeld);
        IsHeld = false;
        Steps.Add("release");
        WhileReleasing?.Invoke();
        return ReleaseResult;
    }

    public int DirtyAreas(Span<DesktopRect> areas, out int count) => Give(Dirty, areas, out count);

    public int MovedAreas(Span<DesktopMove> areas, out int count)
    {
        var result = Give(Moved, areas, out count);
        WhileReporting?.Invoke();
        return MovedResult != 0 ? MovedResult : result;
    }

    private int Give<T>(T[] list, Span<T> areas, out int count)
    {
        Note();
        Assert.True(IsHeld);
        count = 0;
        if (AreasResult != 0)
            return AreasResult;
        if (list.Length > areas.Length)
            return IDesktopFrames.MoreData;
        list.CopyTo(areas);
        count = list.Length;
        return 0;
    }

    /// <summary>
    /// Whether a texture of the same device is all zeros, also one that only the graphics card reaches. Adds no steps.
    /// </summary>
    public bool IsEmpty(nint texture)
    {
        var shape = GraphicsDevice.ShapeOf(texture);
        Assert.Equal(0, Device.CreateReadable(shape.Width, shape.Height, out var copy));
        try
        {
            Device.CopyArea(texture, new PenRegion(0, 0, shape.Width, shape.Height), copy);
            Assert.Equal(0, Device.Map(copy, out var pixels, out var stride));
            var isEmpty = true;
            for (var y = 0; y < shape.Height; y++)
                isEmpty &= !new Span<byte>((byte*)pixels + ((long)y * stride), shape.Width * 4).ContainsAnyExcept((byte)0);
            Device.Unmap(copy);
            return isEmpty;
        }
        finally
        {
            Marshal.Release(copy);
        }
    }

    public void CopyArea(nint from, PenRegion area, nint to, int left = 0, int top = 0)
    {
        Note();
        Device.CopyArea(from, area, to, left, top);
    }

    public int Map(nint texture, out nint pixels, out int stride)
    {
        Note();
        Steps.Add("map");
        WhileMapping?.Invoke();
        (pixels, stride) = (0, 0);
        var result = MapResult == 0 ? Device.Map(texture, out pixels, out stride) : MapResult;
        WhileMapped?.Invoke();
        return result;
    }

    public void Unmap(nint texture)
    {
        Note();
        Steps.Add("unmap");
        Device.Unmap(texture);
    }

    public void Dispose()
    {
        Assert.False(IsHeld);
        Ends++;
        // By the capture and once more by the test, which also ends one that no capture took.
        if (_isDisposed)
            return;
        Note();
        WhileEnding?.Invoke();
        Leaked = Marshal.Release(_texture);
        Device.Dispose();
        _isDisposed = true;
    }
}
