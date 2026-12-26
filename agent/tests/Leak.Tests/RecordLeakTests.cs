#if DEBUG
using System.IO;
using Umbrapen.App;
using Umbrapen.Core;
using Umbrapen.Core.Delay;
using Umbrapen.Core.Pen;

namespace Umbrapen.Leak.Tests;

/// <summary>Weeks of the event log, the measurements and the report about a problem, by a made-up clock.</summary>
public sealed class RecordLeakTests
{
    // One each hour, as often as the program looks for old ones.
    private const int EventsADay = 24;

    private static readonly LogEvent[] Usual =
    [
        LogEvent.Connected, LogEvent.ConnectionLost, LogEvent.PenOffLocked, LogEvent.PenBack, LogEvent.ScreenStarted,
        LogEvent.ScreenStopped,
    ];

    [Fact]
    public void Weeks_of_events_measurements_and_reports_stay_as_large_as_one()
    {
        using var desk = new Desk();
        var timings = new MirrorTimings();
        var lostStrokes = Path.Combine(desk.Folder, StrokeLog.FileName);
        using var strokes = new StrokeLog(new StrokeFile(lostStrokes).Add, desk.LogTime);
        // For each day. One reference that is kept for each event is 192 bytes, and a line in the file is far more.
        using var growth = new Growth(bytesEach: 150, nativeBytesEach: 100_000)
        {
            Folder = desk.Folder,
            Links = () => Subscribers.Of(
                desk.Window, desk.Window.Delay!, desk.Window.ProblemReport!, strokes.Watch, desk.Server),
        };

        // From 7 days on, each new day takes the place of an old one.
        growth.AssertNone(few: 8, day =>
        {
            for (var i = 0; i < EventsADay; i++)
            {
                desk.Log.Add(Usual[i % Usual.Length]);
                desk.LogTime.Pass(TimeSpan.FromDays(1) / EventsADay);
                desk.Delay.Repeat();
                desk.Delay.SkipTooOld(samples: 1);
                timings.Add(MirrorStage.Make, i);
                timings.AddPicture(i * 1_000);
                // What the program does each hour. It also writes what is left.
                desk.LogTime.GoOff();
            }

            desk.Window.Delay!.Refresh();
            desk.Window.OpenReport();
            Assert.Contains("Connected", desk.Window.ProblemReport!.Text, StringComparison.OrdinalIgnoreCase);
            desk.Window.CloseReport();
            Assert.NotEmpty(timings.Text());
        });

        Assert.InRange(new FileInfo(Path.Combine(desk.Folder, EventLog.FileName)).Length, 1, EventFile.MaxBytes);
        Assert.InRange(desk.Log.Read()!.Count, 6 * EventsADay, 8 * EventsADay);
    }

    [Fact]
    public void A_flood_of_lost_strokes_stays_within_the_files_limit()
    {
        using var desk = new Desk();
        var path = Path.Combine(desk.Folder, StrokeLog.FileName);
        var file = new StrokeFile(path);
        var line = new string('x', 1_000);
        // Almost four times what fits.
        for (var i = 0; i < 1_000; i++)
            file.Add(line);

        Assert.InRange(new FileInfo(path).Length, 1, StrokeFile.MaxBytes);
    }
}
#endif
