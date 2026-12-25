using System.ComponentModel;

namespace Umbrapen.App;

/// <summary>The message after a crash, and the report behind it. No pen, port or list of iPads is open here.</summary>
/// <param name="isPenUp">Whether the pen was let go before the program ended.</param>
/// <param name="hasEnded">Waits, a bounded time, for the process that crashed. False when it still runs.</param>
/// <param name="startAgain">Starts Umbrapen, or throws <see cref="Win32Exception"/>.</param>
/// <param name="report">"Report a problem".</param>
internal sealed class CrashModel(bool isPenUp, Func<Task<bool>> hasEnded, Action startAgain, ReportModel report)
    : INotifyPropertyChanged, IReportHost
{
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Umbrapen runs again, so the message can go.</summary>
    public event Action? Started;

    /// <summary>What to do about a pen that may still be down, or null.</summary>
    public string? PenText { get; } = isPenUp ? null : CrashMessage.PenMayBeDown;

    /// <summary>That Umbrapen couldn't be started, or null.</summary>
    public string? StartProblem { get; private set; }

    /// <summary>Whether the report is shown instead of the message.</summary>
    public bool IsReporting { get; private set; }

    public ReportModel? ProblemReport => report;

    /// <summary>Never: Umbrapen's pen is gone.</summary>
    public string? PenHint => null;

    /// <summary>Whether the button can be pressed: not while a start is under way.</summary>
    public bool CanStart { get; private set; } = true;

    public async Task StartAgainAsync()
    {
        if (!CanStart)
            return;
        CanStart = false;
        Changed(nameof(CanStart));
        var problem = await TryStartAsync();
        if (problem is null)
        {
            Started?.Invoke();
            return;
        }

        (CanStart, StartProblem) = (true, problem);
        Changed(nameof(CanStart));
        Changed(nameof(StartProblem));
    }

    // Before the old process is gone, its list of iPads is still open, and a new copy would end without a word.
    // Returns what to tell the person, or null when it started.
    private async Task<string?> TryStartAsync()
    {
        if (!await hasEnded())
            return CrashMessage.StillClosing;
        try
        {
            startAgain();
            return null;
        }
        catch (Win32Exception)
        {
            return CrashMessage.NotStarted;
        }
    }

    public void OpenReport()
    {
        // Before the page, so that it is never empty.
        report.Read();
        ShowReport(true);
    }

    public void CloseReport() => ShowReport(false);

    public bool CopyReport(string? part = null) => report.Copy(part);

    public string PasteIntoReport() => report.Paste();

    public void DeleteLog() => report.DeleteLog();

    private void ShowReport(bool isShown)
    {
        IsReporting = isShown;
        Changed(nameof(IsReporting));
    }

    private void Changed(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
