// Runs inside Umbrapen, before its own first line, because .NET reads DOTNET_STARTUP_HOOKS. Only inside.ps1 builds it, in
// the Sandbox, with the C# 5 compiler that is part of Windows. It never gets into a package.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

internal static class StartupHook
{
    private const BindingFlags Any =
        BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    public static void Initialize()
    {
        string folder = Environment.GetEnvironmentVariable("UMBRAPEN_KIT");
        if (string.IsNullOrEmpty(folder))
            return;
        Thread thread = new Thread(delegate() { Work(folder); });
        thread.IsBackground = true;
        thread.Start();
    }

    private static void Work(string folder)
    {
        List<string> lines = new List<string>();
        lines.Add("ran=yes");
        lines.Add("privileged=" + Try(delegate { return IsPrivileged() ? "yes" : "no"; }));
        lines.Add("identity=" + Try(PackageName));
        lines.Add("dump-variable=" + Environment.GetEnvironmentVariable("DOTNET_DbgEnableMiniDump"));
        lines.Add("dump-name=" + Environment.GetEnvironmentVariable("DOTNET_DbgMiniDumpName"));
        lines.Add("sodium=" + Try(UseSodium));
        lines.Add("sodium-file=" + Try(delegate { return FileOf("libsodium.dll"); }));
        lines.Add("vcruntime-file=" + Try(delegate { return FileOf("vcruntime140.dll"); }));
        string asked = File.ReadAllText(Path.Combine(folder, "ask.txt")).Trim();
        if (asked == "pair" || asked == "count")
            lines.Add("pairings=" + Try(delegate { return Pairings(asked == "pair"); }));

        // Moved into place, so that nobody reads half of it.
        string report = Path.Combine(folder, "hook.txt");
        File.WriteAllLines(report + ".new", lines.ToArray());
        File.Move(report + ".new", report);

        while (!File.Exists(Path.Combine(folder, "crash.now")))
            Thread.Sleep(200);
        // Not a thrown error: Umbrapen's own handler ends the process then, before .NET would write a dump.
        Environment.FailFast("made up by the Sandbox kit");
    }

    private static string Try(Func<string> what)
    {
        try { return what(); }
        catch (Exception error)
        {
            while (error.InnerException != null)
                error = error.InnerException;
            return "error " + error.GetType().Name;
        }
    }

    private static bool IsPrivileged()
    {
        return (bool)typeof(Environment).GetProperty("IsPrivilegedProcess", Any).GetValue(null, null);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref int length, StringBuilder name);

    private static string PackageName()
    {
        int length = 1024;
        StringBuilder name = new StringBuilder(length);
        return GetCurrentPackageFullName(ref length, name) == 0 ? name.ToString() : "none";
    }

    // Through NSec, as Umbrapen itself does it.
    private static string UseSodium()
    {
        // Handshake.cs starts with this one too. NSec starts libsodium for it, and throws when that fails.
        Type type = Assembly.Load("NSec.Cryptography").GetType("NSec.Cryptography.KeyAgreementAlgorithm", true);
        object found = type.GetProperty("X25519", Any).GetValue(null, null);
        return found != null && FileOf("libsodium.dll") != "none" ? "loaded" : "not loaded";
    }

    private static string FileOf(string name)
    {
        foreach (ProcessModule module in Process.GetCurrentProcess().Modules)
            if (string.Equals(module.ModuleName, name, StringComparison.OrdinalIgnoreCase))
                return module.FileName;
        return "none";
    }

    // Umbrapen's own list, so that its own code encrypts and writes the made-up iPad.
    private static string Pairings(bool add)
    {
        object store = null;
        for (int turn = 0; store == null && turn < 150; turn++)
        {
            Thread.Sleep(200);
            store = FindStore();
        }
        if (store == null)
            return "no list";
        if (add)
        {
            byte[] id = Guid.NewGuid().ToByteArray();
            byte[] key = new byte[32];
            new Random().NextBytes(key);
            foreach (Type part in store.GetType().GetInterfaces())
                if (part.Name == "IDeviceKeys")
                    part.GetMethod("TryAdd").Invoke(store, new object[] { id, key, "Made-up iPad" });
        }
        object list = store.GetType().GetProperty("Devices", Any).GetValue(store, null);
        int count = 0;
        foreach (object one in (System.Collections.IEnumerable)list)
            count++;
        return count.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static object FindStore()
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.GetName().Name != "PresentationFramework")
                continue;
            object app = assembly.GetType("System.Windows.Application", true).GetProperty("Current", Any).GetValue(null, null);
            FieldInfo agent = app == null ? null : app.GetType().GetField("_agent", Any);
            object running = agent == null ? null : agent.GetValue(app);
            FieldInfo store = running == null ? null : running.GetType().GetField("_store", Any);
            return store == null ? null : store.GetValue(running);
        }
        return null;
    }
}
