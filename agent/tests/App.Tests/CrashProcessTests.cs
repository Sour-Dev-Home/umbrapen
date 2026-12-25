using System.Diagnostics;
using System.IO;

namespace Umbrapen.App.Tests;

/// <summary>
/// A real crash of a real process, <c>Umbrapen.CrashChild.exe</c>. It has no window, pen, port or file.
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

    private static Process Start(string where) => Process.Start(
        new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Umbrapen.CrashChild.exe"), [where])
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
}
