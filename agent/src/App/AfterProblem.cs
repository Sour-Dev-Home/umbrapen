namespace Umbrapen.App;

/// <summary>
/// The start options with which a copy of the program shows only the message after a crash. Any program of the user can
/// give them too, and gets only that page.
/// </summary>
/// <param name="IsPenUp">Whether the pen was let go.</param>
/// <param name="Crashed">The process that crashed, or null when nobody said which.</param>
internal sealed record AfterProblem(bool IsPenUp, EndingProcess? Crashed)
{
    internal const string Option = "--after-problem";
    internal const string PenDownOption = "--after-problem-pen-down";

    /// <summary>What these start options ask for, or null for the usual start.</summary>
    public static AfterProblem? From(IReadOnlyList<string> arguments) => arguments switch
    {
        [Option] => new(true, null),
        [PenDownOption] => new(false, null),
        [Option, var id, var started] when EndingProcess.From(id, started) is { } crashed => new(true, crashed),
        [PenDownOption, var id, var started] when EndingProcess.From(id, started) is { } crashed => new(false, crashed),
        _ => null,
    };

    public string[] Arguments() => [IsPenUp ? Option : PenDownOption, .. Crashed?.Arguments() ?? []];
}
