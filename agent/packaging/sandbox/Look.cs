// What inside.ps1 asks Windows about a running program. It only reads. C# 5, for the compiler that is part of Windows.
using System;
using System.Diagnostics;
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
        using (Process one = Process.GetProcessById(process))
            return GetPackageFullName(one.Handle, ref length, name) == 0 ? name.ToString() : "none";
    }
}
