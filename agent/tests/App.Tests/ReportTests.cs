using System.Runtime.InteropServices;
using Umbrapen.Core;
using Umbrapen.Core.Pen;

namespace Umbrapen.App.Tests;

/// <summary>The report's text, and what its two buttons do. The clipboard is a list.</summary>
public sealed class ReportTests
{
    private readonly TestTime _time = new();
    private readonly List<string> _copied = [];
    private List<EventLine> _events = [];
    private bool _deleteWorks = true;
    private bool _copyWorks = true;

    [Fact]
    public void The_whole_report_looks_like_this()
    {
        EventLine[] events =
        [
            Event(-3, 9, 0, 0, LogEvent.Connected),
            Event(-1, 21, 30, 5, LogEvent.Closed),
            // 23:30 UTC yesterday is today where the PC is.
            Event(-1, 23, 30, 0, LogEvent.Started),
            Event(0, 10, 2, 11, LogEvent.Connected),
            Event(0, 10, 9, 40, LogEvent.ConnectionLostWhileDrawing),
            Event(0, 10, 9, 51, LogEvent.StrokeLostStart, StrokeLoss.PenWaits),
            Event(0, 10, 21, 7, LogEvent.ScreenPaused),
        ];

        var text = ReportText.With(
            ReportText.Of(
                new Version(1, 2, 3, 0), new Version(10, 0, 26300, 0),
                [new MonitorSize(2560, 1440, 150), new MonitorSize(1920, 1080, 0)], events, _time.GetLocalNow(),
                _time.LocalTimeZone, refused: null),
            " The line began too late.\n");

        TestContext.Current.TestOutputHelper?.WriteLine(text);
        Assert.Equal(
            """
            Umbrapen 1.2.3
            Windows 11 (build 26300)
            Monitors: 2
            2560 x 1440, scaling 150 %
            1920 x 1080, scaling unknown

            3 days ago
            11:00:00  Connected

            Yesterday
            23:30:05  Umbrapen closed

            Today
            01:30:00  Umbrapen started
            12:02:11  Connected
            12:09:40  Connection lost while drawing
            12:09:51  A stroke lost its start (pen wasn't ready)
            12:21:07  PC screen ended: paused on the PC

            What happened?
            The line began too late.
            """.ReplaceLineEndings("\n"),
            text);
    }

    [Fact]
    public void Windows_10_and_an_empty_log_are_named_as_such()
    {
        var text = ReportText.Of(
            new Version(1, 0, 0, 0), new Version(10, 0, 19045, 0), [], [], _time.GetLocalNow(), _time.LocalTimeZone,
            refused: null);

        Assert.Equal("Umbrapen 1.0.0\nWindows 10 (build 19045)\nMonitors: 0\n\nNo events to show", text);
        Assert.Equal(text, ReportText.With(text, " \n"));
    }

    [Theory]
    [InlineData(0L, "0")]
    [InlineData(99L, "99")]
    [InlineData(100L, "100 or more")]
    [InlineData(5_000_000_000L, "100 or more")]
    public void The_report_says_how_many_connections_were_turned_away_up_to_a_limit(long count, string said)
    {
        var text = ReportText.Of(
            new Version(1, 0, 0, 0), new Version(10, 0, 19045, 0), [], [], _time.GetLocalNow(), _time.LocalTimeZone, count);

        Assert.Equal(
            "Umbrapen 1.0.0\nWindows 10 (build 19045)\nMonitors: 0\n"
            + $"Connections turned away since Umbrapen started: {said}\n\nNo events to show",
            text);
    }

    [Fact]
    public void Copy_gives_exactly_what_was_shown_although_more_happened_since()
    {
        _events = [Event(0, 10, 0, 0, LogEvent.Connected)];
        var report = Report();
        report.Read();
        Assert.Empty(_copied);
        var shown = report.Text;
        report.Words = "It stopped.";
        _events = [.. _events, Event(0, 11, 0, 0, LogEvent.Paused)];

        report.Copy();

        Assert.Equal((shown, ReportModel.Copied), (report.Text, report.Result));
        Assert.Equal(
            $"{shown}\n\nWhat happened?\nIt stopped.", Assert.Single(_copied).ReplaceLineEndings("\n"));
        Assert.DoesNotContain("Paused", shown, StringComparison.Ordinal);
    }

    [Fact]
    public void A_copy_that_failed_says_so_and_so_does_every_next_one()
    {
        _copyWorks = false;
        var report = Report();
        report.Read();
        report.Copy();
        var said = new List<string?>();
        report.PropertyChanged += (_, _) => said.Add(report.Result);

        report.Copy();

        Assert.Equal([null, ReportModel.NotCopied], said);
    }

    [Theory]
    [InlineData(true, ReportModel.Deleted)]
    [InlineData(false, ReportModel.NotDeleted)]
    public void Delete_log_says_what_became_of_it_and_shows_it(bool works, string said)
    {
        _deleteWorks = works;
        _events = [Event(0, 10, 0, 0, LogEvent.Connected)];
        var report = Report();
        report.Read();

        report.DeleteLog();

        Assert.Equal(said, report.Result);
        Assert.Equal(!works, report.Text.Contains("Connected", StringComparison.Ordinal));
    }

    private ReportModel Report() => new(
        () => _events,
        () =>
        {
            if (_deleteWorks)
                _events = [];
            return _deleteWorks;
        },
        () => [new MonitorSize(1920, 1080, 100)],
        text =>
        {
            if (!_copyWorks)
                Marshal.ThrowExceptionForHR(unchecked((int)0x800401D0)); // CLIPBRD_E_CANT_OPEN, winerror.h
            _copied.Add(text);
        },
        () => throw new InvalidOperationException("Nothing pastes here."),
        _time, refused: null);

    private static EventLine Event(
        int day, int hour, int minute, int second, LogEvent what, StrokeLoss loss = StrokeLoss.None) =>
        new(new DateTime(2026, 12, 24, hour, minute, second, DateTimeKind.Utc).AddDays(day), what, loss);
}
