using System.Runtime.InteropServices;

namespace Umbrapen.Platform;

/// <summary>
/// What Windows may put into a report about a crash of this program (ADR 0016, "Memory and disk"). Asked for in every
/// build: the memory holds the keys of paired iPads and, for a while, the code's secret, and in a development build
/// pictures of the screen (docs/release-listener-plan.md, "Memory in crash reports").
/// <para>A value is Windows' answer. Only asking makes one that says yes, so nobody can hand on a yes of their own; the
/// default is a refusal.</para>
/// </summary>
public readonly partial struct CrashReports
{
    /// <summary>
    /// WER_FAULT_REPORTING_FLAG_NOHEAP, werapi.h: "Do not collect heap information in the event of an application crash
    /// or non-response" (docs/raw-sources/ms-video-encoders-and-crash-dumps.md).
    /// </summary>
    public const uint NoHeap = 1;

    private CrashReports(bool isHeapLeftOut) => IsHeapLeftOut = isHeapLeftOut;

    /// <summary>Whether Windows leaves the heap out of its reports. Without that, there is no mirroring.</summary>
    public bool IsHeapLeftOut { get; }

    /// <summary>
    /// Asks Windows to leave the heap out of its reports, and gives its answer.
    /// Whether that covers the memory of .NET, the encoder and Direct3D is [NEEDS VERIFICATION].
    /// </summary>
    public static CrashReports LeaveOutHeap() => new(WerSetFlags(NoHeap) >= 0);

    [LibraryImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int WerSetFlags(uint flags);
}
