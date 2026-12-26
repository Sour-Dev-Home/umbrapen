using System.Text;

namespace Umbrapen.App;

/// <summary>The report's text, all of it.</summary>
internal static class ReportText
{
    public const string WordsTitle = "What happened?";

    /// <summary>From here on the exact number says nothing more about the problem.</summary>
    internal const int MostRefused = 100;

    private const int FirstBuildOf11 = 22000;

    /// <summary>What Umbrapen itself writes: versions, monitors and events.</summary>
    /// <param name="umbrapen">Umbrapen's version.</param>
    /// <param name="windows">Windows' version.</param>
    /// <param name="monitors">The monitors, the main one first.</param>
    /// <param name="events">The events, the oldest first, or null when they couldn't be read.</param>
    /// <param name="now">Now, in the PC's time zone.</param>
    /// <param name="zone">That time zone.</param>
    /// <param name="refused">
    /// How many connections were refused because of their sender since Umbrapen started, or null when nobody knows.
    /// </param>
    public static string Of(
        Version umbrapen, Version windows, IReadOnlyList<MonitorSize> monitors, IReadOnlyList<EventLine>? events,
        DateTimeOffset now, TimeZoneInfo zone, long? refused)
    {
        var name = windows.Major == 10 && windows.Build >= FirstBuildOf11 ? 11 : windows.Major;
        var text = new StringBuilder();
        Line($"Umbrapen {umbrapen.ToString(3)}");
        Line($"Windows {name} (build {windows.Build})");
        Line($"Monitors: {monitors.Count}");
        foreach (var monitor in monitors)
        {
            var scaling = monitor.ScalePercent > 0
                ? FormattableString.Invariant($"scaling {monitor.ScalePercent} %")
                : "scaling unknown";
            Line($"{monitor.Width} x {monitor.Height}, {scaling}");
        }

        if (refused is { } count)
        {
            var number = FormattableString.Invariant($"{Math.Min(count, MostRefused)}");
            Line($"Connections turned away since Umbrapen started: {number}{(count < MostRefused ? "" : " or more")}");
        }

        if (events is null)
            Line($"\nThe log couldn't be read");
        else if (events.Count == 0)
            Line($"\nNo events to show");
        int? day = null;
        foreach (var one in events ?? [])
        {
            var at = TimeZoneInfo.ConvertTimeFromUtc(one.At, zone);
            var daysAgo = Math.Max(0, (now.Date - at.Date).Days);
            if (daysAgo != day)
            {
                Line($"\n{Day(daysAgo)}");
                day = daysAgo;
            }

            Line($"{at:HH:mm:ss}  {EventTexts.Of(one)}");
        }

        return text.ToString().TrimEnd('\n');

        void Line(FormattableString line) => text.Append(FormattableString.Invariant(line)).Append('\n');
    }

    /// <summary>The same with the person's own words, when there are any.</summary>
    public static string With(string text, string words) =>
        string.IsNullOrWhiteSpace(words) ? text : $"{text}\n\n{WordsTitle}\n{words.Trim()}";

    // Never a date: it would say more than when something happened before the report.
    private static string Day(int daysAgo) => daysAgo switch
    {
        0 => "Today",
        1 => "Yesterday",
        _ => FormattableString.Invariant($"{daysAgo} days ago"),
    };
}
