using System.IO;
using System.Net.Sockets;
using System.Reflection;
using Umbrapen.Core;
using Umbrapen.Core.Pen;

namespace Umbrapen.App.Tests;

/// <summary>What the event log can hold, for how long, and what becomes of a file that somebody else changed.</summary>
public sealed class EventLogTests : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"umbrapen-test-{Guid.NewGuid():N}");
    private readonly TestTime _time = new();

    public EventLogTests() => Directory.CreateDirectory(_folder);

    private string LogPath => Path.Combine(_folder, "events.log");

    private DateTime UtcNow => _time.GetUtcNow().UtcDateTime;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>A new field could hold something about a person. Don't, without the maintainer's word.</summary>
    [Fact]
    public void An_event_holds_a_time_and_two_enums_and_nothing_else()
    {
        Assert.Equal([typeof(DateTime), typeof(LogEvent), typeof(StrokeLoss)], FieldsOf(typeof(EventLine)));
        Assert.Equal([typeof(int), typeof(int), typeof(int)], FieldsOf(typeof(MonitorSize)));

        static IEnumerable<Type> FieldsOf(Type type) => type
            .GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Select(field => field.FieldType);
    }

    /// <summary>The numbers stand in files, so none may change its meaning.</summary>
    [Fact]
    public void The_events_are_a_closed_list()
    {
        Assert.Equal(
            "None 0, Started 1, Closed 2, Connected 10, Disconnected 11, ConnectionLost 12, "
            + "ConnectionLostWhileDrawing 13, Paired 14, PairingEnded 15, Removed 16, Paused 17, Resumed 18, "
            + "ConnectionLostEarlier 19, StrokeNotDrawn 20, StrokeLostStart 21, PenOffLocked 30, PenOffSleep 31, PenOffGap 32, PenBack 33, "
            + "PenFailed 34, ScreenStarted 40, ScreenPaused 41, ScreenStopped 42, ScreenStoppedOnIPad 43, "
            + "ScreenLocked 44, ScreenSleep 45, ScreenMonitorChanged 46, ScreenDisconnected 47, ScreenNotBack 48, "
            + "ScreenUnused 49, ScreenSignGone 50, ScreenForCode 51, ScreenRemoved 52, ScreenTaken 53, "
            + "ScreenNotShown 54, ScreenTwice 55, ScreenFailed 56, ScreenClosed 57, NoNetwork 60, "
            + "NetworkNotPrivate 61, SeveralNetworks 62, FirewallMissing 63, FirewallOther 64, PortTaken 65, "
            + "NoPage 66, NetworkChanged 67, OtherNetworkInTheWay 68, NotHomeNetwork 69, CrashedWindow 70, CrashedPen 71, CrashedNetwork 72, CrashedPicture 73, "
            + "CrashedOther 74, NetworkUnclear 75, NotAccepting 76, MonitorUnread 77, FirewallUnclear 78, LeftOut 90",
            string.Join(", ", Enum.GetValues<LogEvent>().Select(what => $"{what} {(int)what}")));
        Assert.Equal(
            "None 0, OlderView 1, NoSurface 2, TooFast 3, AfterInterruption 4, StartNotReceived 5, WindowsRefused 6, "
            + "TooOld 7, ClockWrong 8, ClockUnknown 9, PenWaits 10, MirroringWaits 11",
            string.Join(", ", Enum.GetValues<StrokeLoss>().Select(loss => $"{loss} {(int)loss}")));
    }

    [Fact]
    public void Every_event_has_words_of_its_own_and_comes_back_from_the_file()
    {
        var all = AllEvents().ToList();

        Assert.All(all, line =>
        {
            Assert.True(line.Written().Length <= EventLine.MaxLength);
            Assert.True(EventLine.TryRead(line.Written(), out var read));
            Assert.Equal(line, read);
            Assert.Matches("^[A-Za-z ,:()']+$", EventTexts.Of(line));
        });
        Assert.Equal(all.Count, all.Select(EventTexts.Of).Distinct().Count());
    }

    [Theory]
    [InlineData("")]
    [InlineData("2026-12-24T11:59:00Z 10")]
    [InlineData("2026-12-24T11:59:00Z 10 0 ")]
    [InlineData("2026-12-24T11:59:00Z 10 0\r")]
    [InlineData("2026-12-24T11:59:00Z 010 0")]
    [InlineData("2026-12-24T11:59:00Z +10 0")]
    [InlineData("2026-12-24T11:59:00Z 10 1")] // A reason, but no lost stroke.
    [InlineData("2026-12-24T11:59:00Z 20 0")] // A lost stroke without a reason.
    [InlineData("2026-12-24T11:59:00Z 20 12")]
    [InlineData("2026-12-24T11:59:00Z 29 0")]
    [InlineData("2026-12-24T11:59:00Z 0 0")]
    [InlineData("2026-12-24T11:59:00Z 4294967306 0")]
    [InlineData("2026-12-24T11:59:00Z Connected 0")]
    [InlineData("2026-12-24T11:59:00Z 10 0 Studio")]
    [InlineData("2026-12-24T11:59:00+00:00 10 0")]
    [InlineData("2026-13-24T11:59:00Z 10 0")]
    [InlineData("2026-12-24T12:02:00Z 10 0")] // Later than now.
    [InlineData("2026-12-17T11:59:00Z 10 0")] // Over 7 days ago.
    [InlineData("\u00e4\u0000")]
    public void A_line_that_this_program_would_not_write_is_dropped(string line)
    {
        const string Good = "2026-12-24T11:58:00Z 11 0\n";
        File.WriteAllText(LogPath, $"{Good}{line}\n{Good}");

        Assert.Equal([LogEvent.Disconnected, LogEvent.Disconnected], File1().Read(UtcNow).Select(e => e.What));

        // And it goes for good. The program tries again later when a scanner has the file open.
        BusyFile.DoWhenFree(() => File1().Trim(UtcNow));
        Assert.Equal(Good + Good, File.ReadAllText(LogPath));
    }

    [Fact]
    public void A_file_that_is_far_too_large_is_read_only_at_its_end_and_made_small()
    {
        using (var file = File.CreateText(LogPath))
        {
            for (var i = 0; i < 100_000; i++)
                file.Write("2026-12-24T11:58:00Z 11 0\n");
            file.Write("2026-12-24T11:59:00Z 10 0\n");
        }

        var lines = File1().Read(UtcNow);
        Assert.InRange(lines.Count, 1, EventFile.MaxBytes / 26);
        Assert.Equal(LogEvent.Connected, lines[^1].What);

        // It is made small first, and only then is the line added: a try that failed has added nothing.
        BusyFile.DoWhenFree(() => File1().Add(new EventLine(UtcNow, LogEvent.Paused, StrokeLoss.None), UtcNow));

        Assert.InRange(new FileInfo(LogPath).Length, 1, EventFile.MaxBytes);
        Assert.Equal(
            [LogEvent.Connected, LogEvent.Paused], File1().Read(UtcNow).TakeLast(2).Select(line => line.What));
    }

    [Fact]
    public void A_full_file_loses_its_oldest_events_only()
    {
        var file = File1();
        File.WriteAllText(
            LogPath,
            "2026-12-24T11:00:00Z 1 0\n"
                + string.Concat(Enumerable.Repeat("2026-12-24T11:58:00Z 11 0\n", (EventFile.MaxBytes / 26) - 1)));

        BusyFile.DoWhenFree(() => file.Add(new EventLine(UtcNow, LogEvent.Connected, StrokeLoss.None), UtcNow));
        BusyFile.DoWhenFree(() => file.Add(new EventLine(UtcNow, LogEvent.Paused, StrokeLoss.None), UtcNow));

        var lines = file.Read(UtcNow);
        Assert.InRange(new FileInfo(LogPath).Length, EventFile.MaxBytes / 2, EventFile.MaxBytes);
        Assert.DoesNotContain(lines, line => line.What == LogEvent.Started);
        Assert.Equal([LogEvent.Connected, LogEvent.Paused], lines.TakeLast(2).Select(line => line.What));
    }

    [Fact]
    public void An_old_event_that_goes_takes_no_newer_one_along_although_the_file_is_nearly_full()
    {
        const int Newer = (EventFile.MaxBytes / 26) - 100;
        File.WriteAllText(
            LogPath,
            "2026-12-17T11:00:00Z 1 0\n" + string.Concat(Enumerable.Repeat("2026-12-24T11:58:00Z 11 0\n", Newer)));

        BusyFile.DoWhenFree(() => File1().Trim(UtcNow));

        Assert.Equal(Newer, File1().Read(UtcNow).Count);
        Assert.Equal(Newer * 26, new FileInfo(LogPath).Length);
    }

    [Fact]
    public void A_line_after_a_torn_one_is_not_lost()
    {
        File.WriteAllText(LogPath, "2026-12-24T11:5");

        BusyFile.DoWhenFree(() => File1().Add(new EventLine(UtcNow, LogEvent.Connected, StrokeLoss.None), UtcNow));

        Assert.Equal(LogEvent.Connected, Assert.Single(File1().Read(UtcNow)).What);
    }

    /// <summary>A socket's file is a reparse point that anyone may make.</summary>
    [Fact]
    public void Nothing_is_read_or_written_through_a_reparse_point()
    {
        // A short name: a socket's path has 108 characters at most.
        var path = Path.Combine(_folder, "s");
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Bind(new UnixDomainSocketEndPoint(path));
        var file = new EventFile(path);

        // Opening it would throw.
        file.Add(new EventLine(UtcNow, LogEvent.Connected, StrokeLoss.None), UtcNow);
        file.Trim(UtcNow);
        Assert.Contains("link", Assert.Throws<IOException>(() => file.Read(UtcNow)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_link_leads_nowhere_and_deleting_takes_only_the_link()
    {
        const string Theirs = "2026-12-24T11:58:00Z 11 0\nbroken\n";
        var target = Path.Combine(_folder, "other.txt");
        File.WriteAllText(target, Theirs);
        try
        {
            File.CreateSymbolicLink(LogPath, target);
            File.CreateSymbolicLink(LogPath + ".new", target);
        }
        catch (IOException)
        {
            Assert.Skip("This user may not make links.");
        }

        var file = File1();
        file.Add(new EventLine(UtcNow, LogEvent.Connected, StrokeLoss.None), UtcNow);
        file.Trim(UtcNow);
        Assert.Throws<IOException>(() => file.Read(UtcNow));
        file.Delete();

        Assert.Equal(Theirs, File.ReadAllText(target));
        Assert.Equal([target], Directory.GetFiles(_folder));

        // Nor through one that stands where the smaller file is made.
        File.WriteAllText(LogPath, Theirs);
        File.CreateSymbolicLink(LogPath + ".new", target);
        BusyFile.DoWhenFree(() => file.Trim(UtcNow));
        Assert.Equal(Theirs, File.ReadAllText(target));
        Assert.Single(file.Read(UtcNow));
    }

    [Fact]
    public void After_7_days_an_event_goes_by_itself_also_when_nothing_happens()
    {
        using var log = new EventLog(LogPath, _time, Limit);
        log.Add(LogEvent.Connected);
        Assert.Single(log.Read()!);

        _time.Pass(TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1));
        _time.GoOff();
        Assert.Single(log.Read()!);
        Assert.NotEqual(0, new FileInfo(LogPath).Length);

        _time.Pass(TimeSpan.FromMinutes(1));
        _time.GoOff();
        Assert.Equal(0, new FileInfo(LogPath).Length);
        Assert.Equal([TimeSpan.FromHours(1)], _time.Periods);
    }

    [Fact]
    public void Lost_strokes_without_end_leave_room_for_the_rest()
    {
        using var log = new EventLog(LogPath, _time, Limit);
        for (var i = 0; i < 1_000; i++)
        {
            log.AddLost(StrokeLoss.TooFast, LostPart.All);
            if (i % 50 == 0)
                _ = log.Read(); // Written meanwhile, so that no full queue does the counting.
        }

        log.Add(LogEvent.Paused);

        Assert.Equal(
            [.. Enumerable.Repeat(LogEvent.StrokeNotDrawn, 40), LogEvent.LeftOut, LogEvent.Paused],
            log.Read()!.Select(line => line.What));

        _time.Pass(TimeSpan.FromHours(4));
        log.AddLost(StrokeLoss.TooFast, LostPart.Start);
        Assert.Equal(LogEvent.StrokeLostStart, log.Read()![^1].What);
    }

    [Fact]
    public void The_most_that_7_days_can_bring_fits_into_the_file()
    {
        var stretches = (int)(EventFile.MaxAge / EventLog.Stretch) + 1;
        var lines = stretches * ((Enum.GetValues<EventLog.Source>().Length * EventLog.MostInAStretch) + 1);

        Assert.InRange(lines * (EventLine.MaxLength + 1), 1, EventFile.MaxBytes);
    }

    /// <summary>The thread pool may be used up, above all when something is wrong, and then the log counts most.</summary>
    [Fact]
    public void Nothing_waits_for_the_thread_pool()
    {
        var fromThePool = new List<bool>();
        void Note() => fromThePool.Add(Thread.CurrentThread.IsThreadPoolThread);
        using var hasWritten = new ManualResetEventSlim();
        using (var queue = new WriteQueue<int>(
            (_, _) =>
            {
                Note();
                hasWritten.Set();
            },
            _time,
            quitLimit: Limit))
        {
            queue.Leave(1);
            Assert.True(hasWritten.Wait(Limit, TestContext.Current.CancellationToken));
            Assert.True(queue.TryUseFile(Note, Limit));
        }

        Assert.Equal([false, false], fromThePool);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // Then somebody else took the line that the writer was woken for.
    public void With_nothing_left_the_end_comes_at_once(bool isEmptiedByAnother)
    {
        var queue = new WriteQueue<int>((_, _) => { }, _time, quitLimit: Timeout.InfiniteTimeSpan);
        if (isEmptiedByAnother)
        {
            queue.Leave(1);
            Assert.True(queue.TryUseFile(() => { }, Limit));
        }

        var quit = new Thread(queue.Dispose) { IsBackground = true };
        quit.Start();

        Assert.True(quit.Join(Limit));
    }

    [Fact]
    public void Deleting_also_throws_away_what_is_not_written_yet()
    {
        using var isWriting = new ManualResetEventSlim();
        using var mayGoOn = new ManualResetEventSlim();
        var written = new List<int>();
        using (var queue = new WriteQueue<int>(
            (_, what) =>
            {
                isWriting.Set();
                mayGoOn.Wait();
                written.Add(what);
            },
            _time))
        {
            queue.Leave(1);
            Assert.True(isWriting.Wait(Limit, TestContext.Current.CancellationToken));
            queue.Leave(2);
            queue.Leave(3);
            // The disk hangs: whoever waits is told after a while, and it happens once the disk is back.
            Assert.False(queue.TryUseFile(written.Clear, TimeSpan.FromMilliseconds(50)));
            mayGoOn.Set();
            Assert.True(queue.TryUseFile(written.Clear, Limit));
        }

        Assert.Empty(written);
    }

    [Fact]
    public void Deleting_deletes_the_file_and_says_so_when_it_cannot()
    {
        using var log = new EventLog(LogPath, _time, Limit);
        Assert.True(log.TryDelete());
        log.Add(LogEvent.Connected);
        Assert.Single(log.Read()!);

        using (new FileStream(LogPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.False(log.TryDelete());
        Assert.Single(log.Read()!);

        Assert.True(log.TryDelete());
        Assert.Empty(log.Read()!);
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public void An_error_of_the_file_stops_nothing()
    {
        // A folder stands in its place.
        Directory.CreateDirectory(LogPath);
        using var log = new EventLog(LogPath, _time, Limit);

        log.Add(LogEvent.Connected);
        _time.GoOff();

        // Not the same as no events.
        Assert.Null(log.Read());
        Assert.False(log.TryDelete());
        Directory.Delete(LogPath);
        log.Add(LogEvent.Paused);
        Assert.Equal(LogEvent.Paused, Assert.Single(log.Read()!).What);
    }

    internal static IEnumerable<EventLine> AllEvents()
    {
        var at = new DateTime(2026, 12, 24, 12, 2, 11, DateTimeKind.Utc);
        foreach (var what in Enum.GetValues<LogEvent>().Where(what => what != LogEvent.None))
        {
            if (what is LogEvent.StrokeNotDrawn or LogEvent.StrokeLostStart)
            {
                foreach (var loss in Enum.GetValues<StrokeLoss>().Where(loss => loss != StrokeLoss.None))
                    yield return new EventLine(at, what, loss);
            }
            else
            {
                yield return new EventLine(at, what, StrokeLoss.None);
            }
        }
    }

    private EventFile File1() => new(LogPath);
}
