#if DEBUG
using System.Runtime.InteropServices;

namespace Umbrapen.Platform.Tests;

/// <summary>Sets the flag for the test's own process and reads it back. No report is made.</summary>
public sealed partial class CrashReportsTests
{
    [Fact]
    public void Windows_is_asked_to_leave_the_heap_out()
    {
        Assert.True(CrashReports.LeaveOutHeap().IsHeapLeftOut);

        Assert.True(WerGetFlags(GetCurrentProcess(), out var flags) >= 0);
        Assert.Equal(CrashReports.NoHeap, flags & CrashReports.NoHeap);
    }

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int WerGetFlags(nint process, out uint flags);

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint GetCurrentProcess();
}
#endif
