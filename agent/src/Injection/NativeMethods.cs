using System.Runtime.InteropServices;

namespace Umbrapen.Injection;

/// <summary>
/// Declarations from <c>winuser.h</c>, Windows SDK 10.0.26100.0. The layouts are for 64-bit Windows, the only kind
/// Windows 11 has.
/// </summary>
internal static partial class NativeMethods
{
    public const int PenPointer = 3; // PT_PEN
    public const int NoFeedback = 3; // POINTER_FEEDBACK_NONE: Windows draws no ripple of its own

    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial PointerDeviceHandle CreateSyntheticPointerDevice(int pointerType, uint maxCount, int mode);

    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool InjectSyntheticPointerInput(
        PointerDeviceHandle device, in PointerTypeInfo pointerInfo, uint count);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial void DestroySyntheticPointerDevice(nint device);

    public const uint InputKeyboard = 1; // INPUT_KEYBOARD
    public const uint KeyUp = 2; // KEYEVENTF_KEYUP

    [LibraryImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial uint SendInput(uint count, [In] Input[] inputs, int size);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    public static partial short GetAsyncKeyState(int virtualKey);

    [StructLayout(LayoutKind.Sequential)]
    public struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public nint ExtraInfo;
    }

    /// <summary>A tagged union in C. Its size is set by the mouse member, which this code doesn't use.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    public struct Input
    {
        [FieldOffset(0)]
        public uint Type;

        [FieldOffset(8)]
        public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PointerInfo
    {
        public int PointerType;
        public uint PointerId;
        public uint FrameId;
        public PointerFlags Flags;
        public nint SourceDevice;
        public nint TargetWindow;
        public Point PixelLocation;
        public Point HimetricLocation;
        public Point PixelLocationRaw;
        public Point HimetricLocationRaw;
        public uint Time;
        public uint HistoryCount;
        public int InputData;
        public uint KeyStates;
        public ulong PerformanceCount;
        public int ButtonChangeType;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PointerPenInfo
    {
        public PointerInfo Pointer;
        public PenFlags PenFlags;
        public PenMask PenMask;
        public uint Pressure;
        public uint Rotation;
        public int TiltX;
        public int TiltY;
    }

    /// <summary>A tagged union in C. Its size is set by the touch member, which this code doesn't use.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 152)]
    public struct PointerTypeInfo
    {
        [FieldOffset(0)]
        public int PointerType;

        [FieldOffset(8)]
        public PointerPenInfo Pen;
    }
}
