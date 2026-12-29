using Umbrapen.Platform;

namespace Umbrapen.App;

/// <summary>
/// The start options with which a copy of the program shows only the message after a crash. Any program of the user can
/// give them too, and gets only that page.
/// </summary>
/// <param name="IsPenUp">Whether the pen was let go.</param>
/// <param name="Crashed">The process that crashed, or null when nobody said which.</param>
/// <param name="Family">
/// The family of the package that the process ran from, for its event log. Null for an ordinary copy. Only with
/// <paramref name="Crashed"/>.
/// </param>
internal sealed record AfterProblem(bool IsPenUp, EndingProcess? Crashed, string? Family = null)
{
    internal const string Option = "--after-problem";
    internal const string PenDownOption = "--after-problem-pen-down";

    /// <summary>What these start options ask for, or null for the usual start.</summary>
    public static AfterProblem? From(IReadOnlyList<string> arguments) =>
        arguments is [Option or PenDownOption, ..]
            ? From(isPenUp: arguments[0] == Option, [.. arguments.Skip(1)])
            : null;

    public string[] Arguments() =>
        [
            IsPenUp ? Option : PenDownOption,
            .. Crashed?.Arguments() ?? [],
            .. Crashed is not null && Family is not null ? [Family] : Array.Empty<string>(),
        ];

    private static AfterProblem? From(bool isPenUp, string[] rest) => rest switch
    {
        [] => new(isPenUp, null),
        [var id, var started] when EndingProcess.From(id, started) is { } crashed => new(isPenUp, crashed),
        [var id, var started, var family] when EndingProcess.From(id, started) is { } crashed && OwnFolder.IsFamily(family)
            => new(isPenUp, crashed, family),
        _ => null,
    };
}
