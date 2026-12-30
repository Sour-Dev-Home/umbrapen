// How inside.ps1 starts programs without administrator rights, and what worker.ps1 asks about itself. C# 5, for the compiler
// that is part of Windows. Why it is done like this: docs/raw-sources/ms-windows-start-as-an-ordinary-user.md.
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

public static class UmbrapenStart
{
    private const int TokenElevation = 20, DaclInformation = 4, ReadAndChangeRights = 0x60000;
    private const int WholeStation = 0xF037F, WholeDesktop = 0xF01FF, WithProfile = 1;
    private const int TokenDefaultDacl = 6, TokenIntegrityLevel = 25, LuaToken = 4, IntegrityAttribute = 0x20;
    private const int GenericAll = 0x10000000, NewConsole = 0x10, NoErrorBox = 2;
    private const int AskProcess = 0x1000, QueryRight = 8, LimitRights = 0x83; // To give it to a program, to copy it, and to set its defaults.

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int Size;
        public string Reserved, Desktop, Title;
        public int X, Y, Width, Height, Columns, Rows, Fill, Flags;
        public short Show, MoreSize;
        public IntPtr More, Input, Output, Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo
    {
        public IntPtr Process, Thread;
        public int ProcessId, ThreadId;
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(IntPtr token, int kind, out int value, int size, out int needed);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessWithLogonW(
        string user, string domain, string password, int logon, string program, StringBuilder command, int flags,
        IntPtr environment, string folder, ref StartupInfo start, out ProcessInfo made);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenWindowStation(string name, bool inherit, int rights);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenDesktop(string name, int flags, bool inherit, int rights);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetUserObjectSecurity(IntPtr handle, ref int kind, byte[] descriptor, int size, out int needed);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetUserObjectSecurity(IntPtr handle, ref int kind, byte[] descriptor);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreateSyntheticPointerDevice(int kind, uint contacts, int feedback);

    [DllImport("user32.dll")]
    private static extern void DestroySyntheticPointerDevice(IntPtr device);

    [StructLayout(LayoutKind.Sequential)]
    private struct SidAndAttributes
    {
        public IntPtr Sid;
        public int Attributes;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(int rights, bool inherit, int process);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, int rights, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool CreateRestrictedToken(
        IntPtr token, int flags, int disabled, ref SidAndAttributes disable, int deleted, IntPtr delete, int restricted,
        IntPtr restrict, out IntPtr made);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool SetTokenInformation(IntPtr token, int kind, ref SidAndAttributes value, int size);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool SetTokenInformation(IntPtr token, int kind, ref IntPtr value, int size);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessAsUser(
        IntPtr token, string program, StringBuilder command, IntPtr process, IntPtr thread, bool inherit, int flags,
        IntPtr environment, string folder, ref StartupInfo start, out ProcessInfo made);

    [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationActivationManager
    {
        void ActivateApplication(
            [MarshalAs(UnmanagedType.LPWStr)] string app, [MarshalAs(UnmanagedType.LPWStr)] string arguments, int options,
            out int process);
    }

    [ComImport, Guid("45ba127d-10a8-46ea-8ab7-56ea9078943c")]
    private class ApplicationActivationManager
    {
    }

    /// <summary>The same question as .NET's Environment.IsPrivilegedProcess, over which Umbrapen refuses to start.</summary>
    public static bool IsElevated()
    {
        using (WindowsIdentity me = WindowsIdentity.GetCurrent())
            return IsElevated(me.Token);
    }

    /// <summary>The same about another running program.</summary>
    public static bool IsProgramElevated(int process)
    {
        IntPtr token = TokenOf(process);
        try { return IsElevated(token); }
        finally { CloseHandle(token); }
    }

    /// <summary>Whose program it is.</summary>
    public static string UserOf(int process)
    {
        IntPtr token = TokenOf(process);
        try
        {
            using (WindowsIdentity user = new WindowsIdentity(token))
                return user.User.Value;
        }
        finally { CloseHandle(token); }
    }

    // Only to ask. An administrator often gets no more than that for another user's program, and Process.Handle wants everything.
    private static IntPtr TokenOf(int process)
    {
        IntPtr one = OpenProcess(AskProcess, false, process);
        if (one == IntPtr.Zero)
            throw new Win32Exception();
        try
        {
            IntPtr token;
            if (!OpenProcessToken(one, QueryRight, out token))
                throw new Win32Exception();
            return token;
        }
        finally { CloseHandle(one); }
    }

    public static bool IsElevated(IntPtr token)
    {
        int value, needed;
        if (!GetTokenInformation(token, TokenElevation, out value, 4, out needed))
            throw new Win32Exception();
        return value != 0;
    }

    /// <summary>The same user without an administrator's rights: what Windows makes of it with UAC on, here made by hand.</summary>
    public static IntPtr Limit(IntPtr token, string user)
    {
        IntPtr made;
        SidAndAttributes administrators = new SidAndAttributes();
        administrators.Sid = Copy(Bytes(new SecurityIdentifier("S-1-5-32-544")));
        if (!CreateRestrictedToken(token, LuaToken, 1, ref administrators, 0, IntPtr.Zero, 0, IntPtr.Zero, out made))
            throw new Win32Exception();
        SidAndAttributes medium = new SidAndAttributes();
        byte[] level = Bytes(new SecurityIdentifier("S-1-16-8192"));
        medium.Sid = Copy(level);
        medium.Attributes = IntegrityAttribute;
        if (!SetTokenInformation(made, TokenIntegrityLevel, ref medium, Marshal.SizeOf(medium) + level.Length))
            throw new Win32Exception();
        // An administrator's programs give what they make to the administrators, whom this one no longer belongs to.
        RawAcl list = new RawAcl(RawAcl.AclRevision, 3);
        foreach (string sid in new[] { user, "S-1-5-18", "S-1-5-32-544" })
            list.InsertAce(list.Count, new CommonAce(
                AceFlags.None, AceQualifier.AccessAllowed, GenericAll, new SecurityIdentifier(sid), false, null));
        byte[] bytes = new byte[list.BinaryLength];
        list.GetBinaryForm(bytes, 0);
        IntPtr place = Copy(bytes);
        if (!SetTokenInformation(made, TokenDefaultDacl, ref place, IntPtr.Size))
            throw new Win32Exception();
        return made;
    }

    /// <summary>Starts a program as the same user, without an administrator's rights, with this script's variables.</summary>
    public static void StartLimited(string program, string arguments, string folder)
    {
        // A window of its own: the worker hides its window, and that mustn't be the one that people read.
        StartupInfo start = new StartupInfo();
        start.Size = Marshal.SizeOf(typeof(StartupInfo));
        start.Desktop = "winsta0\\default";
        ProcessInfo made;
        IntPtr mine;
        using (Process me = Process.GetCurrentProcess())
            if (!OpenProcessToken(me.Handle, QueryRight | LimitRights, out mine))
                throw new Win32Exception();
        string user;
        using (WindowsIdentity me = WindowsIdentity.GetCurrent())
            user = me.User.Value;
        StringBuilder command = new StringBuilder("\"" + program + "\" " + arguments);
        if (!CreateProcessAsUser(
            Limit(mine, user), program, command, IntPtr.Zero, IntPtr.Zero, false, NewConsole, IntPtr.Zero, folder, ref start,
            out made))
            throw new Win32Exception();
        CloseHandle(made.Thread);
        CloseHandle(made.Process);
    }

    /// <summary>Starts an installed app by its name, as the Start menu does.</summary>
    public static void Activate(string app)
    {
        int process;
        ((IApplicationActivationManager)new ApplicationActivationManager()).ActivateApplication(app, null, NoErrorBox, out process);
    }

    private static byte[] Bytes(SecurityIdentifier sid)
    {
        byte[] bytes = new byte[sid.BinaryLength];
        sid.GetBinaryForm(bytes, 0);
        return bytes;
    }

    // Never given back: the few bytes end with this script.
    private static IntPtr Copy(byte[] bytes)
    {
        IntPtr place = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, place, bytes.Length);
        return place;
    }

    /// <summary>Makes a pointer device as Umbrapen does (SyntheticPenDevice.cs), and takes it away again. 3 is a pen.</summary>
    public static string TryDevice(int kind)
    {
        IntPtr device = CreateSyntheticPointerDevice(kind, 1, 3);
        if (device == IntPtr.Zero)
            return "refused-" + Marshal.GetLastWin32Error();
        DestroySyntheticPointerDevice(device);
        return "made";
    }

    /// <summary>Lets this user's programs show windows on the desktop that people see.</summary>
    public static void AllowOnDesktop(string sid)
    {
        // Neither handle is closed: this script ends with the Sandbox.
        IntPtr station = OpenWindowStation("WinSta0", false, ReadAndChangeRights);
        if (station == IntPtr.Zero)
            throw new Win32Exception();
        Allow(station, sid, WholeStation);
        IntPtr desktop = OpenDesktop("Default", 0, false, ReadAndChangeRights);
        if (desktop == IntPtr.Zero)
            throw new Win32Exception();
        Allow(desktop, sid, WholeDesktop);
    }

    public static void Allow(IntPtr handle, string sid, int rights)
    {
        int kind = DaclInformation, needed;
        GetUserObjectSecurity(handle, ref kind, null, 0, out needed);
        byte[] bytes = new byte[needed];
        if (!GetUserObjectSecurity(handle, ref kind, bytes, needed, out needed))
            throw new Win32Exception();
        RawSecurityDescriptor descriptor = new RawSecurityDescriptor(bytes, 0);
        RawAcl list = descriptor.DiscretionaryAcl;
        if (list == null)
            return; // Without a list, everybody may.
        list.InsertAce(list.Count, new CommonAce(
            AceFlags.None, AceQualifier.AccessAllowed, rights, new SecurityIdentifier(sid), false, null));
        bytes = new byte[descriptor.BinaryLength];
        descriptor.GetBinaryForm(bytes, 0);
        if (!SetUserObjectSecurity(handle, ref kind, bytes))
            throw new Win32Exception();
    }

    /// <summary>Starts a program as another user of this Windows, with that user's own profile and variables.</summary>
    public static void StartAs(string user, string password, string program, string arguments, string folder)
    {
        StartupInfo start = new StartupInfo();
        start.Size = Marshal.SizeOf(typeof(StartupInfo));
        start.Desktop = "winsta0\\default";
        ProcessInfo made;
        StringBuilder command = new StringBuilder("\"" + program + "\" " + arguments);
        if (!CreateProcessWithLogonW(
            user, ".", password, WithProfile, program, command, 0, IntPtr.Zero, folder, ref start, out made))
            throw new Win32Exception();
        CloseHandle(made.Thread);
        CloseHandle(made.Process);
    }
}
