using System.Diagnostics;
using System.IO;
using Umbrapen.App.Tests.Capture;

namespace Umbrapen.App.Tests;

/// <summary>
/// A real crash of a real process, <c>Umbrapen.CrashChild.exe</c>. It has no window, pen or port, and a file only when a
/// test gives it a folder.
/// </summary>
public sealed class CrashProcessTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    [Theory]
    [InlineData("thread", "CrashedOther")]
    [InlineData("pool", "CrashedOther")]
    [InlineData("window", "CrashedWindow")]
    [InlineData("tray", "CrashedWindow")]
    public async Task A_crash_runs_every_step_and_ends_the_process_without_a_trace(string where, string entry)
    {
        var cancel = TestContext.Current.CancellationToken;
        using var child = Start(where);
        try
        {
            var output = child.StandardOutput.ReadToEndAsync(cancel);
            var errors = child.StandardError.ReadToEndAsync(cancel);

            Assert.True(child.WaitForExit(Patience));

            Assert.Equal(
                ["lift", "clear", $"record {entry}", "show True"],
                (await output).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            // .NET writes the stack trace here when it ends a process.
            Assert.Equal("", await errors);
            Assert.Equal(-1, child.ExitCode);
        }
        finally
        {
            child.Kill();
        }
    }

    /// <summary>
    /// An error whose own text is a picture: nothing of it is in what the process says or in any file that it, .NET or
    /// Windows leaves in the folders that it was given (threat 35).
    /// </summary>
    [Fact]
    public async Task A_crash_with_a_picture_in_its_error_leaves_nothing_of_it()
    {
        var cancel = TestContext.Current.CancellationToken;
        var folder = Directory.CreateTempSubdirectory("umbrapen-crash-").FullName;
        var noise = new Random(35);
        var pixels = Enumerable.Range(0, 2_000).Select(_ => 0xFF00_0000 | (uint)noise.Next(1 << 24)).ToArray();
        var bytes = new byte[pixels.Length * 4];
        Buffer.BlockCopy(pixels, 0, bytes, 0, bytes.Length);
        var traces = new PictureTraces();
        traces.AddPixels(pixels);
        using var child = Start(["picture", folder], folder);
        try
        {
            var output = child.StandardOutput.ReadToEndAsync(cancel);
            var errors = child.StandardError.ReadToEndAsync(cancel);
            await child.StandardInput.WriteLineAsync(Convert.ToBase64String(bytes));

            Assert.True(child.WaitForExit(Patience));

            var said = await output;
            Assert.Contains("Umbrapen had a problem and closed: other", said, StringComparison.Ordinal);
            Assert.False(traces.IsIn(said));
            Assert.Equal("", await errors);
            var files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories);
            Assert.Contains(files, file => Path.GetFileName(file) == EventLog.FileName);
            Assert.DoesNotContain(files, file => traces.IsIn(File.ReadAllBytes(file)));
            // The control: the process had the picture as this text.
            Assert.True(traces.IsIn(Convert.ToBase64String(bytes)));
        }
        finally
        {
            child.Kill();
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Only_the_very_process_that_crashed_is_waited_for()
    {
        using var child = Start("wait");
        try
        {
            var crashed = new EndingProcess(child.Id, child.StartTime.ToUniversalTime().Ticks);

            Assert.False(crashed.WaitForEnd(TimeSpan.FromMilliseconds(100)));
            // Another process that has the id now.
            Assert.True((crashed with { StartedUtcTicks = crashed.StartedUtcTicks - 1 }).WaitForEnd(TimeSpan.Zero));

            child.Kill();
            Assert.True(crashed.WaitForEnd(Patience));
        }
        finally
        {
            child.Kill();
        }
    }

    [Fact]
    public void This_process_is_told_by_its_id_and_start_time()
    {
        var current = EndingProcess.Current();

        Assert.Equal(Environment.ProcessId, current.Id);
        Assert.False(current.WaitForEnd(TimeSpan.Zero));
    }

    private static Process Start(string where) => Start([where], null);

    /// <param name="arguments">What it does.</param>
    /// <param name="folder">Where its temporary files go, and those of the user's profile, or null for the usual places.</param>
    private static Process Start(string[] arguments, string? folder)
    {
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Umbrapen.CrashChild.exe"), arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        if (folder is not null)
        {
            start.WorkingDirectory = folder;
            foreach (var name in (string[])["TEMP", "TMP", "LOCALAPPDATA", "APPDATA"])
                start.Environment[name] = folder;
        }

        return Process.Start(start)!;
    }
}
