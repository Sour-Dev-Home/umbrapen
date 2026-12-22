using Microsoft.Win32.SafeHandles;

namespace Umbrapen.Injection;

/// <summary>
/// Owns a synthetic pointer device. When the process ends without disposing it, removing it is left to Windows
/// [NEEDS VERIFICATION: that this also ends a contact].
/// </summary>
internal sealed class PointerDeviceHandle() : SafeHandleZeroOrMinusOneIsInvalid(ownsHandle: true)
{
    protected override bool ReleaseHandle()
    {
        NativeMethods.DestroySyntheticPointerDevice(handle);
        return true;
    }
}
