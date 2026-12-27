using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Umbrapen.Leak.Tests;

/// <summary>What this process holds now, after everything that nobody needs any more is gone.</summary>
/// <param name="ManagedBytes">What .NET's objects took at the last collection.</param>
/// <param name="NativeBytes">All other memory of the process: what Windows, WPF and the encoder take.</param>
/// <param name="Handles">Files, sockets, events, threads and other handles.</param>
/// <param name="Threads">Threads, with those of the thread pool.</param>
/// <param name="Drawing">GDI objects, such as bitmaps and fonts. Windows allows a process 10,000.</param>
/// <param name="Windows">USER objects, such as windows and icons. The same limit.</param>
/// <param name="Timers">.NET's timers that are on.</param>
internal readonly partial record struct Usage(
    long ManagedBytes, long NativeBytes, long Handles, long Threads, long Drawing, long Windows, long Timers)
{
    private const uint DrawingObjects = 0; // GR_GDIOBJECTS, winuser.h
    private const uint WindowObjects = 1; // GR_USEROBJECTS, winuser.h

    public static Usage Now()
    {
        // What a finalizer lets go of can have a finalizer of its own.
        for (var i = 0; i < 3; i++)
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
        }

        // Collects until nothing more goes. What it gives isn't used. It was up to 3 MB too low while something pinned
        // kept its place among the newest objects, and it counts what other threads took since the collection, rubbish
        // too. What the collection itself found is right in both cases (GrowthTests).
        _ = GC.GetTotalMemory(forceFullCollection: true);
        var heap = GC.GetGCMemoryInfo(GCKind.FullBlocking);
        var managed = heap.HeapSizeBytes - heap.FragmentedBytes;
        using var process = Process.GetCurrentProcess();
        // Without what .NET has taken from Windows for its objects: it gives that back when it likes.
        var native = process.PrivateMemorySize64 - GC.GetGCMemoryInfo().TotalCommittedBytes;
        return new Usage(
            managed, native, process.HandleCount, process.Threads.Count,
            GetGuiResources(process.Handle, DrawingObjects), GetGuiResources(process.Handle, WindowObjects),
            Timer.ActiveCount);
    }

    public static long PrivateNow()
    {
        using var process = Process.GetCurrentProcess();
        return process.PrivateMemorySize64;
    }

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial uint GetGuiResources(nint process, uint kind);
}
