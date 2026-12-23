#if DEBUG
using System.Runtime.InteropServices;

namespace Umbrapen.Platform;

/// <summary>
/// What Windows may put into a report about a crash of this program (ADR 0016, "Memory and disk"). In development
/// builds only, as mirroring is.
/// </summary>
public static partial class CrashReports
{
    /// <summary>
    /// WER_FAULT_REPORTING_FLAG_NOHEAP, werapi.h: "Do not collect heap information in the event of an application crash
    /// or non-response" (docs/raw-sources/ms-video-encoders-and-crash-dumps.md).
    /// </summary>
    public const uint NoHeap = 1;

    /// <summary>
    /// Asks Windows to leave the heap, where the pictures are, out of its reports. False when it refused.
    /// Whether that covers the memory of .NET, the encoder and Direct3D is [NEEDS VERIFICATION].
    /// </summary>
    public static bool LeaveOutHeap() => WerSetFlags(NoHeap) >= 0;

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int WerSetFlags(uint flags);
}
#endif
