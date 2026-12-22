using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Umbrapen.Injection;

internal sealed class SyntheticPenDevice : IPenDevice
{
    private readonly PointerDeviceHandle _handle;

    /// <exception cref="Win32Exception">Windows refused to create the device.</exception>
    public SyntheticPenDevice()
    {
        // PT_PEN takes exactly one contact (raw-sources/windows-synthetic-pointer-api.md).
        _handle = NativeMethods.CreateSyntheticPointerDevice(NativeMethods.PenPointer, 1, NativeMethods.NoFeedback);
        if (_handle.IsInvalid)
            throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    public int Inject(in PenFrame frame)
    {
        // Windows stamps the time itself when both time fields are 0.
        var input = new NativeMethods.PointerTypeInfo
        {
            PointerType = NativeMethods.PenPointer,
            Pen = new NativeMethods.PointerPenInfo
            {
                Pointer = new NativeMethods.PointerInfo
                {
                    PointerType = NativeMethods.PenPointer,
                    Flags = frame.Flags,
                    PixelLocation = new NativeMethods.Point { X = frame.X, Y = frame.Y },
                },
                PenFlags = frame.PenFlags,
                PenMask = PenMask.Pressure | PenMask.TiltX | PenMask.TiltY,
                Pressure = frame.Pressure,
                TiltX = frame.TiltXDeg,
                TiltY = frame.TiltYDeg,
            },
        };
        if (NativeMethods.InjectSyntheticPointerInput(_handle, input, 1))
            return 0;
        var error = Marshal.GetLastPInvokeError();
        return error == 0 ? -1 : error; // A refusal without a code must not look like success.
    }

    public void Dispose() => _handle.Dispose();
}
