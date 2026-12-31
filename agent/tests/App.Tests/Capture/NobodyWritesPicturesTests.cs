using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Umbrapen.App.Tests.Capture;

/// <summary>
/// Which code of the program can write a file or a log at all. A new place has to be added here by hand, after a look at
/// whether a picture of the screen could get there (threat 35). It reads the code of our DLLs and runs none of it.
/// <para>
/// Not seen: a call by reflection, one by its place in the table of a COM interface, a function of Windows whose name isn't
/// in the list or that is imported by a number, a file that a library or Windows writes by itself, and what the known places
/// are given, such as the arguments of a program that is started: that is what <see cref="NoPictureLeftTests"/> tries.
/// </para>
/// </summary>
public sealed partial class NobodyWritesPicturesTests
{
    // Everything of these that can put something on the disk. Of FileStream, all: a reader is on the list then too.
    private static readonly string[] _writing =
        ["Write", "Append", "Create", "Open", "Copy", "Move", "Replace"];

    private static readonly Type[] _files = [typeof(File), typeof(FileInfo)];

    [Fact]
    public void Only_these_places_open_or_write_a_file()
    {
        string[] places =
        [
            "Umbrapen.App.EventFile.Add",
            "Umbrapen.App.EventFile.Read",
            "Umbrapen.App.EventFile.Trim",
            "Umbrapen.App.SignFile.Read",
            "Umbrapen.App.SignFile.Write",
            "Umbrapen.Platform.BusyFiles.Replace",
            "Umbrapen.Platform.DeviceFile.TryWrite",
            "Umbrapen.Platform.DeviceStore.Load",
            "Umbrapen.Platform.DeviceStore.Open",
#if DEBUG
            // The saved figures, the lost strokes, and the files of the page.
            "Umbrapen.App.DelayFiles.Save",
            "Umbrapen.App.StrokeFile.Add",
#endif
        ];

        Assert.Equal(places.Order(StringComparer.Ordinal), CodeReader.CallersOf(CanWriteAFile, CodeReader.Ours));
    }

    [Fact]
    public void Nothing_writes_to_a_console_a_trace_or_a_log_of_Windows() => Assert.Empty(CodeReader.UsersOf(
        [typeof(Console), typeof(Trace), typeof(Debug), typeof(System.Diagnostics.EventLog), typeof(Debugger)],
        CodeReader.Ours));

    /// <summary>
    /// Memory that has a name or a file, .NET's own events, the registry, and a message that Windows keeps as the program ends.
    /// </summary>
    [Fact]
    public void Nothing_leaves_words_or_bytes_with_Windows()
    {
        Assert.Empty(CodeReader.UsersOf(_leftWithWindows, CodeReader.Ours));
        Assert.Empty(CodeReader.CallersOf(LeavesSomething, CodeReader.Ours));
    }

    /// <summary>What they put there and start is looked at by hand: a link, the report's words, the message after a crash.</summary>
    [Fact]
    public void Only_these_places_use_the_clipboard_or_start_a_program()
    {
        string[] starts =
        [
            // The page about privacy and Windows' network settings, both fixed addresses (WindowModel.Privacy.cs).
            "Umbrapen.App.Agent..ctor",
#if DEBUG
            // The folder of the saved figures.
            "Umbrapen.App.Agent.DelayFolderIn",
#endif
            "Umbrapen.App.CrashMessage.StartUmbrapen",
        ];

        Assert.Equal(
            ["Umbrapen.App.Agent..ctor", "Umbrapen.App.App.ShowCrash"],
            CodeReader.UsersOf([typeof(Clipboard)], CodeReader.Ours));
        Assert.Equal(starts, CodeReader.CallersOf(StartsAProgram, CodeReader.Ours));
    }

    [Fact]
    public void No_call_to_Windows_is_one_that_writes() => Assert.Empty(CallsThatWrite(CodeReader.Ours));

    [Fact]
    public void One_place_compresses_a_picture() =>
        Assert.Equal(["Umbrapen.App.PictureJpeg.TryMake"], CodeReader.CallersOf(Compresses, CodeReader.Ours));

    /// <summary>The control: each kind of call is seen in code that has it.</summary>
    [Fact]
    public void The_calls_are_seen_in_code_that_has_them()
    {
        var here = typeof(NobodyWritesPicturesTests).Assembly;
        Sees(
            CodeReader.CallersOf(CanWriteAFile, here), nameof(Controls.AllAtOnce), nameof(Controls.ByAStream),
            nameof(Controls.ByAWriter));
        Sees(CodeReader.UsersOf([typeof(Trace)], here), nameof(Controls.ToATrace));
        Sees(
            CodeReader.UsersOf(_leftWithWindows, here), nameof(Controls.InSharedMemory), nameof(Controls.AsAnEvent),
            nameof(Controls.InTheRegistry));
        Sees(
            CodeReader.CallersOf(LeavesSomething, here), nameof(Controls.AsItEnds), nameof(Controls.InTheRegistryAtOnce));
        Sees(CodeReader.UsersOf([typeof(Clipboard)], here), nameof(Controls.ToTheClipboard));
        Sees(CodeReader.CallersOf(StartsAProgram, here), nameof(Controls.ToAProgram));
        Sees(CodeReader.CallersOf(Compresses, here), nameof(Controls.CompressesDelayed));
        Sees(CallsThatWrite(here), nameof(Controls.OutputDebugStringW));

        static void Sees(string[] found, params string[] controls)
        {
            // Those and no other one of them, so that a rule that finds everything fails too.
            var name = $"{typeof(Controls).FullName}.";
            Assert.Equal(
                controls.Order(StringComparer.Ordinal),
                found.Where(one => one.StartsWith(name, StringComparison.Ordinal)).Select(one => one[name.Length..]));
        }
    }

    // Without Registry.GetValue, which only reads.
    private static readonly Type[] _leftWithWindows =
        [typeof(MemoryMappedFile), typeof(EventSource), typeof(RegistryKey)];

    private static bool LeavesSomething(MethodBase method) =>
        (method.DeclaringType == typeof(Environment) && method.Name == nameof(Environment.FailFast))
        || (method.DeclaringType == typeof(Registry) && method.Name == nameof(Registry.SetValue));

    private static bool StartsAProgram(MethodBase method) =>
        method.DeclaringType == typeof(Process) && method.Name == nameof(Process.Start);

    private static bool Compresses(MethodBase method) =>
        typeof(BitmapEncoder).IsAssignableFrom(method.DeclaringType) && method.Name == nameof(BitmapEncoder.Save);

    /// <summary>
    /// The functions of Windows' DLLs that these DLLs declare and whose name says that they write a file, a log, the registry,
    /// the clipboard, shared memory or a picture of a process.
    /// </summary>
    private static string[] CallsThatWrite(params Assembly[] dlls) =>
    [
        .. (from dll in dlls
            from type in dll.GetTypes()
            from method in type.GetMethods(
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            let import = method.GetCustomAttribute<DllImportAttribute>()
            where import is not null
                && _writesInWindows.Any(part => (import.EntryPoint ?? method.Name).Contains(part, StringComparison.Ordinal))
            select $"{type.FullName}.{import.EntryPoint ?? method.Name}").Distinct().Order(StringComparer.Ordinal),
    ];

    private static readonly string[] _writesInWindows =
    [
        "CreateFile", "WriteFile", "CopyFile", "MoveFile", "ReplaceFile", "MapViewOfFile", "_lwrite", "WritePrivateProfile",
        "WriteProfile", "OutputDebugString", "ReportEvent", "EventWrite", "TraceEvent", "WriteConsole", "MiniDump",
        "RegSet", "RegCreate", "RegSave", "SetClipboardData", "OleSetClipboard", "WerReport", "WerRegister", "SHFileOperation",
    ];

    private static bool CanWriteAFile(MethodBase method) =>
        (method.DeclaringType is { } type && _files.Contains(type)
            && _writing.Any(start => method.Name.StartsWith(start, StringComparison.Ordinal)))
        || (method.IsConstructor && (method.DeclaringType == typeof(FileStream) || method.DeclaringType == typeof(StreamWriter)));

    // Nobody calls these.
    private static partial class Controls
    {
        public static MemoryMappedFile InSharedMemory() => MemoryMappedFile.CreateNew("test", 1);

        public static void AsAnEvent(EventSource events) => events.Write("test");

        public static void InTheRegistry(RegistryKey key) => key.SetValue("test", 1);

        public static void InTheRegistryAtOnce(string key) => Registry.SetValue(key, "test", 1);

        public static void AsItEnds() => Environment.FailFast("test");

        public static void ToTheClipboard() => Clipboard.SetText("test");

        public static Process? ToAProgram(string path) => Process.Start(path);

        // Its name is like those that this rule once left out.
        public static void CompressesDelayed(JpegBitmapEncoder encoder, Stream stream) => encoder.Save(stream);

        [LibraryImport("kernel32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        public static partial void OutputDebugStringW(nint text);

        public static void AllAtOnce(string path) => File.WriteAllBytes(path, []);

        public static FileStream ByAStream(string path) => new(path, FileMode.Create);

        public static StreamWriter ByAWriter(string path) => new(path);

        public static bool OnlyLooks(string path) => File.Exists(path);

        public static void ToATrace() => Trace.WriteLine("");
    }
}
