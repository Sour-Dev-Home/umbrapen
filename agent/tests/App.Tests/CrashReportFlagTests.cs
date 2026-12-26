using System.Reflection;
using Umbrapen.Platform;

namespace Umbrapen.App.Tests;

/// <summary>When the program asks Windows to leave its memory out of crash reports.</summary>
public sealed class CrashReportFlagTests
{
    private const byte Nop = 0x00;
    private const byte Call = 0x28;

    // Read from the compiled method, because a test can't run Main: it starts the app.
    [Fact]
    public void It_is_asked_for_before_anything_else()
    {
        var main = typeof(Program).GetMethod("Main", BindingFlags.NonPublic | BindingFlags.Static)!;
        var code = main.GetMethodBody()!.GetILAsByteArray()!;
        var at = 0;
        while (code[at] == Nop)
            at++;

        Assert.Equal(Call, code[at]);
        var called = main.Module.ResolveMethod(BitConverter.ToInt32(code, at + 1))!;
        Assert.Equal(
            (typeof(CrashReports), nameof(CrashReports.LeaveOutHeap)), (called.DeclaringType!, called.Name));
    }
}
