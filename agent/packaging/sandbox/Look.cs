// What inside.ps1 asks Windows about a running program. It only reads. C# 5, for the compiler that is part of Windows.
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

public static class UmbrapenLook
{
    private delegate bool Visit(IntPtr window, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(Visit visit, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder text, int length);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder text, int length);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetPackageFullName(IntPtr process, ref int length, StringBuilder name);

    // Only to ask. Process.Handle wants every right, which an administrator may not get for another user's program.
    private const int AskProcess = 0x1000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(int rights, bool inherit, int process);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFile(string name, int rights, int share, IntPtr security, int how, int flags, IntPtr like);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetFinalPathNameByHandle(IntPtr file, StringBuilder name, int length, int flags);

    private const int ShareAll = 7;
    private const int OpenExisting = 3;
    private const int OpenFolders = 0x02000000; // FILE_FLAG_BACKUP_SEMANTICS

    /// <summary>
    /// The folder that this one leads to when it, or one above it, is a link. Itself when Windows doesn't say. It asks for no
    /// right at all: PowerShell's own way gives nothing for the link "All Users", which every Windows has.
    /// </summary>
    public static string RealFolder(string folder)
    {
        IntPtr one = CreateFile(folder, 0, ShareAll, IntPtr.Zero, OpenExisting, OpenFolders, IntPtr.Zero);
        if (one == new IntPtr(-1))
            return folder;
        try
        {
            StringBuilder name = new StringBuilder(32768);
            int length = GetFinalPathNameByHandle(one, name, name.Capacity, 0);
            if (length <= 0 || length >= name.Capacity)
                return folder;
            string real = name.ToString();
            return real.StartsWith(@"\\?\", StringComparison.Ordinal) && real.Length > 5 && real[5] == ':' ? real.Substring(4) : real;
        }
        finally { CloseHandle(one); }
    }

    /// <summary>"shown" for the main window with this title, "box" for a message box, which has the same title.</summary>
    public static string WindowOf(int process, string title)
    {
        string found = "none";
        EnumWindows(delegate(IntPtr window, IntPtr data)
        {
            int owner;
            GetWindowThreadProcessId(window, out owner);
            if (owner != process || !IsWindowVisible(window))
                return true;
            StringBuilder text = new StringBuilder(256);
            StringBuilder kind = new StringBuilder(256);
            GetWindowText(window, text, text.Capacity);
            GetClassName(window, kind, kind.Capacity);
            if (kind.ToString() == "#32770")
                found = "box";
            else if (text.ToString() == title && found == "none")
                found = "shown";
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static string PackageOf(int process)
    {
        int length = 1024;
        StringBuilder name = new StringBuilder(length);
        IntPtr one = OpenProcess(AskProcess, false, process);
        if (one == IntPtr.Zero)
            throw new Win32Exception();
        try { return GetPackageFullName(one, ref length, name) == 0 ? name.ToString() : "none"; }
        finally { CloseHandle(one); }
    }
}
