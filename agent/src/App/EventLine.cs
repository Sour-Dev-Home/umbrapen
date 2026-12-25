using System.Globalization;
using Umbrapen.Core;
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>
/// Everything that the event log can hold of an event: a time and two enums. Nothing else has a field here, and must
/// never get one: no text, no name, no address, nothing of a stroke. The words are made only when they are shown
/// (<see cref="EventTexts"/>).
/// </summary>
/// <param name="At">The time in UTC, to the second. The report shows no date.</param>
/// <param name="What">What happened.</param>
/// <param name="Loss">For a lost stroke why, else None.</param>
internal readonly record struct EventLine(DateTime At, LogEvent What, StrokeLoss Loss)
{
    /// <summary>The longest line, without its end.</summary>
    public const int MaxLength = 26;

    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    /// <summary>As it stands in the file: "2026-12-24T14:02:11Z 21 10".</summary>
    public string Written() =>
        FormattableString.Invariant($"{At.ToString(TimeFormat, CultureInfo.InvariantCulture)} {(int)What} {(int)Loss}");

    /// <summary>Reads only what <see cref="Written"/> could have written, character by character.</summary>
    public static bool TryRead(string text, out EventLine line)
    {
        line = default;
        if (text.Length > MaxLength || text.Split(' ') is not [var time, var what, var loss])
            return false;
        if (!DateTime.TryParseExact(
                time, TimeFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at)
            || !int.TryParse(what, NumberStyles.None, CultureInfo.InvariantCulture, out var whatNumber)
            || !int.TryParse(loss, NumberStyles.None, CultureInfo.InvariantCulture, out var lossNumber))
        {
            return false;
        }

        line = new EventLine(at, (LogEvent)whatNumber, (StrokeLoss)lossNumber);
        return line.IsKnown && line.Written() == text;
    }

    private bool IsKnown => What != LogEvent.None && Enum.IsDefined(What) && Enum.IsDefined(Loss)
        && What is LogEvent.StrokeNotDrawn or LogEvent.StrokeLostStart == (Loss != StrokeLoss.None);
}
