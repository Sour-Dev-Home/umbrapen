using Umbrapen.Core;
using Umbrapen.Core.Delay;

namespace Umbrapen.App.Tests;

/// <summary>Extreme numbers, times and names in the texts that are made without a window.</summary>
public sealed class ExtremeTextTests
{
#if DEBUG
    [Theory]
    [InlineData(1, "1 frame waited", "1 byte,", "1 of them", "paused this program 1 time,", "late 1 time,",
        "1 event came before its", "1 sample, 1 repeat,", "1 sample below")]
    [InlineData(2, "2 frames waited", "2 bytes,", "2 of them", "paused this program 2 times,", "late 2 times,",
        "2 events came before their", "2 samples, 2 repeats,", "2 samples below")]
    [InlineData(0, ".NET paused this program 0 times", "late 0 times", "0 samples, 0 repeats")]
    public void The_delay_notes_count_one_and_many(int n, params string[] said)
    {
        var page = new PageFigures(n, n, n, n, n, 0);
        var delay = default(DelaySummary) with
        {
            Page = page,
            Gc = new GcPauses(n, 0),
            Injected = n,
            Repeats = n,
            BelowZero = n,
        };

        var notes = DelayNotes.Write(delay, lessWaiting: false);

        Assert.All(said, text => Assert.Contains(text, notes, StringComparison.Ordinal));
    }
#endif

    [Theory]
    [InlineData("Umbrapen: Waiting for your iPad", "Umbrapen: Waiting for your iPad")]
    // 63 characters are what Windows takes. The 63rd here is half of a pen, which would show as a box.
    [InlineData(
        "Umbrapen: Connected: aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\U0001F58A",
        "Umbrapen: Connected: aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData(
        "Umbrapen: Connected: aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\U0001F58Abc",
        "Umbrapen: Connected: aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\U0001F58A")]
    public void The_tray_icons_tip_never_ends_in_half_a_character(string status, string tip) =>
        Assert.Equal(tip, TrayIcon.TipOf(status));

    // Guards: the report already got these right. Europe's clocks go back on 25 October 2026 at 01:00 UTC, so 02:30 comes twice there.
    [Theory]
    [InlineData("2026-12-24T12:00:30Z", "2026-12-24T12:00:00Z", "UTC", "Today\n12:00:30")]
    [InlineData("2026-12-23T23:59:59Z", "2026-12-24T00:00:00Z", "UTC", "Yesterday\n23:59:59")]
    [InlineData("2026-12-17T00:00:00Z", "2026-12-24T00:00:00Z", "UTC", "7 days ago\n00:00:00")]
    [InlineData("2026-10-25T00:30:00Z", "2026-10-25T12:00:00Z", "Europe/Berlin", "Today\n02:30:00")]
    [InlineData("2026-10-25T01:30:00Z", "2026-10-25T12:00:00Z", "Europe/Berlin", "Today\n02:30:00")]
    public void The_report_names_the_day_at_the_limits(string at, string now, string zoneId, string said)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        var line = new EventLine(Utc(at), LogEvent.Connected, default);

        var report = ReportText.Of(
            new Version(1, 0, 0), new Version(10, 0, 26300), [], [line],
            TimeZoneInfo.ConvertTime(new DateTimeOffset(Utc(now)), zone), zone, refused: null);

        Assert.EndsWith($"{said}  Connected", report, StringComparison.Ordinal);
    }

    private static DateTime Utc(string text) => DateTimeOffset.Parse(text, System.Globalization.CultureInfo.InvariantCulture)
        .UtcDateTime;
}
