using System.Diagnostics;

namespace Umbrapen.Network.Tests.SwiftCore;

/// <summary>
/// The Swift test program (swift/Tests/CoreClient): a line for every call, and what the call caused until <c>done</c>.
/// <c>scripts/check.sh</c> says how to start it, so that its container's rights are in one place.
/// </summary>
public sealed class CoreProcess : IDisposable
{
    /// <summary>Names a file with the program to start and its arguments, one to a line.</summary>
    public const string CommandFile = "UMBRAPEN_CORE_CLIENT";

    private static readonly TimeSpan ExitWait = TimeSpan.FromSeconds(10);

    // Not in the constructor: a run that leaves out the explicit tests makes this fixture all the same.
    private Process? _process;

    private static Process Start()
    {
        var file = Environment.GetEnvironmentVariable(CommandFile)
            ?? throw new InvalidOperationException($"{CommandFile} isn't set. Run: bash scripts/check.sh swift");
        var command = File.ReadAllLines(file);
        var process = Process.Start(new ProcessStartInfo(command[0], command[1..])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        })!;
        process.StandardInput.NewLine = "\n";
        return process;
    }

    /// <summary>Everything that the command caused, in order.</summary>
    public async Task<List<string>> TellAsync(string command)
    {
        _process ??= Start();
        await _process.StandardInput.WriteLineAsync(command.AsMemory(), Listening.Patience());
        await _process.StandardInput.FlushAsync(Listening.Patience());
        var caused = new List<string>();
        while (true)
        {
            var line = await _process.StandardOutput.ReadLineAsync(Listening.Patience());
            if (line == "done")
                return caused;
            // Without the command, which can hold a pairing code.
            Assert.False(line is null, "The Swift program ended. What it said last is above.");
            caused.Add(line);
        }
    }

    /// <summary>The program ends with its input, and its container with it.</summary>
    public void Dispose()
    {
        if (_process is null)
            return;
        try
        {
            _process.StandardInput.Close();
            if (!_process.WaitForExit(ExitWait))
                _process.Kill(entireProcessTree: true);
        }
        catch (IOException)
        {
            // It ended before, with something still unsent.
        }
        finally
        {
            _process.Dispose();
        }
    }
}
