#if DEBUG
using System.Collections.Concurrent;
using System.IO;
using System.Net.Sockets;
using System.Reflection;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.App.Tests;

/// <summary>What <c>--log-lost-strokes</c> writes, and that it never gets in the pen's way.</summary>
public sealed class StrokeLogTests : IDisposable
{
    private static readonly DateTime At = new DateTime(2026, 12, 24, 14, 3, 21).AddMilliseconds(987);
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"umbrapen-test-{Guid.NewGuid():N}");
    private uint _seq;

    public StrokeLogTests() => Directory.CreateDirectory(_folder);

    private string LogPath => Path.Combine(_folder, "umbrapen-lost-strokes.log");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>A new field here would put more about a stroke into a file. Don't, without the maintainer's word.</summary>
    [Fact]
    public void A_line_holds_a_time_two_enums_and_a_count_and_nothing_else()
    {
        var fields = typeof(StrokeLine)
            .GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Select(field => field.FieldType);

        Assert.Equal([typeof(DateTime), typeof(StrokeLoss), typeof(LostPart), typeof(int)], fields);
        Assert.Equal(
            [
                "None", "OlderView", "NoSurface", "TooFast", "AfterInterruption", "StartNotReceived", "WindowsRefused",
                "TooOld", "ClockWrong", "ClockUnknown", "PenWaits", "MirroringWaits",
            ],
            Enum.GetNames<StrokeLoss>());
        Assert.Equal(["All", "Start"], Enum.GetNames<LostPart>());
    }

    [Fact]
    public void The_lines_look_exactly_like_this()
    {
        Assert.Equal(
            "2026-12-24 14:03:21 nothing drawn: OlderView",
            new StrokeLine(At, StrokeLoss.OlderView, LostPart.All, 0).ToString());
        Assert.Equal(
            "2026-12-24 14:03:21 start missing: TooFast",
            new StrokeLine(At, StrokeLoss.TooFast, LostPart.Start, 0).ToString());
        Assert.Equal(
            "2026-12-24 14:03:21 fine strokes: 132",
            new StrokeLine(At, StrokeLoss.None, LostPart.All, 132).ToString());
    }

    [Fact]
    public void Each_lost_stroke_gets_one_line_and_the_count_comes_at_the_end()
    {
        using (var log = StrokeLog.For(["Umbrapen.exe", "--log-lost-strokes"], _folder, quitLimit: Limit))
        {
            Assert.NotNull(log);
            Lose(log, 1);
            log.Watch.Follow(Frame(2, PenPhase.Down), PenPhase.Down, draws: true, StrokeLoss.None, 0);
            log.Watch.End();
        }

        const string Time = @"\d{4}-\d\d-\d\d \d\d:\d\d:\d\d";
        Assert.Matches($"^{Time} nothing drawn: OlderView\r?\n{Time} fine strokes: 1\r?\n$", File.ReadAllText(LogPath));
    }

    [Theory]
    [InlineData("Umbrapen.exe")]
    [InlineData("Umbrapen.exe", "--log")]
    [InlineData("Umbrapen.exe", "--mirror-screen")]
    [InlineData("--log-lost-strokes")] // The first is the program's own name.
    public void Without_the_start_option_there_is_no_record_and_no_file(params string[] arguments)
    {
        Assert.Null(StrokeLog.For(arguments, _folder));
        // The control: with it there is one.
        using var log = StrokeLog.For([.. arguments, "--log-lost-strokes"], _folder);
        Assert.NotNull(log);
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public void A_full_file_begins_afresh()
    {
        const string Line = "2026-12-24 14:03:21 nothing drawn: OlderView";
        var file = new StrokeFile(LogPath);
        var lineBytes = Line.Length + Environment.NewLine.Length;
        File.WriteAllText(LogPath, new string('x', (256 * 1024) - lineBytes));

        file.Add(Line);
        Assert.Equal(256 * 1024, new FileInfo(LogPath).Length);

        file.Add(Line);
        Assert.Equal(Line + Environment.NewLine, File.ReadAllText(LogPath));

        file.Add(Line);
        Assert.Equal(2 * lineBytes, new FileInfo(LogPath).Length);
    }

    /// <summary>A socket's file is a reparse point that anyone may make. A link to a file needs a right for it.</summary>
    [Fact]
    public void A_reparse_point_is_told_from_an_ordinary_file()
    {
        Assert.False(FileLinks.IsLink(LogPath));
        File.WriteAllText(LogPath, "");
        Assert.False(FileLinks.IsLink(LogPath));

        // A short name: a socket's path has 108 characters at most.
        var path = Path.Combine(_folder, "s");
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Bind(new UnixDomainSocketEndPoint(path));

        Assert.True(FileLinks.IsLink(path));
        // Left alone. Opening it would throw.
        new StrokeFile(path).Add("a line");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // A link to nothing would make the file it names.
    public void Nothing_is_written_through_a_link(bool isTargetThere)
    {
        var target = Path.Combine(_folder, "other.txt");
        if (isTargetThere)
            File.WriteAllText(target, "untouched");
        try
        {
            File.CreateSymbolicLink(LogPath, target);
        }
        catch (IOException)
        {
            Assert.Skip("This user may not make links.");
        }

        new StrokeFile(LogPath).Add("a line");

        Assert.Equal(isTargetThere, File.Exists(target));
        if (isTargetThere)
            Assert.Equal("untouched", File.ReadAllText(target));
    }

    [Fact]
    public void At_most_ten_losses_a_second_are_written_and_the_count_always()
    {
        var time = new PassedTime();
        using var hasWritten = new SemaphoreSlim(0);
        var written = new List<string>();
        using (var log = new StrokeLog(
            line =>
            {
                written.Add(line);
                hasWritten.Release();
            },
            time,
            quitLimit: Limit))
        {
            // The writer asks the clock twice for each line, so the clock may only move while the writer has none.
            void PassAfterLines(int lines, int milliseconds)
            {
                for (var i = 0; i < lines; i++)
                    Assert.True(hasWritten.Wait(Limit, TestContext.Current.CancellationToken));
                time.Pass(TimeSpan.FromMilliseconds(milliseconds));
            }

            ushort stroke = 0;
            void LoseMany(int strokes)
            {
                for (var i = 0; i < strokes; i++)
                    Lose(log, ++stroke);
            }

            LoseMany(4);
            PassAfterLines(4, 600);
            LoseMany(20);
            // A second after the first four, but not after the six that followed them.
            PassAfterLines(6, 400);
            LoseMany(20);
            log.Watch.End();
        }

        Assert.Equal(
            [
                .. Enumerable.Repeat("2026-12-24 14:03:21 nothing drawn: OlderView", 10),
                .. Enumerable.Repeat("2026-12-24 14:03:22 nothing drawn: OlderView", 4),
                "2026-12-24 14:03:22 fine strokes: 0",
            ],
            written);
    }

    [Fact]
    public void A_line_has_the_time_of_the_loss_although_only_the_writer_asks_the_clock()
    {
        using var isWriting = new ManualResetEventSlim();
        using var mayGoOn = new ManualResetEventSlim();
        var time = new PassedTime();
        var written = new List<string>();
        var askedByThePen = 0;
        using (var log = new StrokeLog(
            line =>
            {
                isWriting.Set();
                mayGoOn.Wait();
                written.Add(line);
            },
            time,
            quitLimit: Limit))
        {
            var pen = new Thread(() =>
            {
                Lose(log, 1);
                isWriting.Wait(Limit);
                Lose(log, 2);
                askedByThePen = time.TimesAskedBy(Environment.CurrentManagedThreadId);
            });
            pen.Start();
            var wasHeldUp = !pen.Join(2 * Limit);
            // The disk hangs for a while with the second line in the queue.
            time.Pass(TimeSpan.FromSeconds(30));
            mayGoOn.Set();
            Assert.False(wasHeldUp);
        }

        Assert.Equal(0, askedByThePen);
        Assert.Equal(Enumerable.Repeat("2026-12-24 14:03:21 nothing drawn: OlderView", 2), written);
    }

    [Fact]
    public void A_writer_that_hangs_holds_up_nothing_and_what_finds_the_queue_full_is_dropped()
    {
        var time = new PassedTime();
        using var isWriting = new ManualResetEventSlim();
        using var mayGoOn = new ManualResetEventSlim();
        var written = 0;
        using (var log = new StrokeLog(
            _ =>
            {
                isWriting.Set();
                mayGoOn.Wait();
                written++;
            },
            time,
            quitLimit: Limit))
        {
            Lose(log, 0);
            Assert.True(isWriting.Wait(Limit, TestContext.Current.CancellationToken));

            var pen = new Thread(() =>
            {
                for (ushort stroke = 1; stroke <= 1_000; stroke++)
                {
                    // Slowly enough for the limit of ten a second.
                    time.Pass(TimeSpan.FromMilliseconds(100));
                    Lose(log, stroke);
                }
            });
            pen.Start();
            var wasHeldUp = !pen.Join(Limit);
            mayGoOn.Set();
            Assert.False(wasHeldUp);
        }

        // The one being written, and the queue's 64.
        Assert.Equal(65, written);
    }

    [Fact]
    public void Quitting_waits_only_a_moment_for_a_writer_that_hangs()
    {
        using var isWriting = new ManualResetEventSlim();
        using var mayGoOn = new ManualResetEventSlim();
        var log = new StrokeLog(
            _ =>
            {
                isWriting.Set();
                mayGoOn.Wait();
            },
            TimeProvider.System);
        Lose(log, 1);
        Assert.True(isWriting.Wait(Limit, TestContext.Current.CancellationToken));

        var quit = new Thread(log.Dispose);
        quit.Start();
        var hasQuit = quit.Join(Limit);
        mayGoOn.Set();

        Assert.True(hasQuit);
        // Frees what the writer waits on only after it is through.
        log.Dispose();
    }

    [Fact]
    public void A_writer_that_throws_disturbs_nothing_and_is_tried_again()
    {
        var tries = 0;
        using (var log = new StrokeLog(
            _ =>
            {
                tries++;
                throw new IOException("The disk is full");
            },
            TimeProvider.System,
            quitLimit: Limit))
        {
            Lose(log, 1);
            Lose(log, 2);
        }

        Assert.Equal(2, tries);
    }

    private void Lose(StrokeLog log, ushort stroke)
    {
        log.Watch.Miss(Frame(stroke, PenPhase.Down), StrokeLoss.OlderView, 0);
        log.Watch.Miss(Frame(stroke, PenPhase.Up), StrokeLoss.OlderView, 0);
    }

    private Message.PenFrame Frame(ushort stroke, PenPhase phase) => new(
        _seq++, stroke, 0,
        new[] { new PenSample(0, 0.5f, 0.5f, 0.5f, float.NaN, float.NaN, float.NaN, phase, SampleTraits.None, 0) },
        ReadOnlyMemory<PenSample>.Empty);

    /// <summary>A clock that only the test moves, and that knows which threads asked it for the date.</summary>
    private sealed class PassedTime : TimeProvider
    {
        private readonly ConcurrentQueue<int> _askedBy = new();
        private long _passedTicks;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref _passedTicks);

        public override DateTimeOffset GetUtcNow()
        {
            _askedBy.Enqueue(Environment.CurrentManagedThreadId);
            return new DateTimeOffset(DateTime.SpecifyKind(At.AddMilliseconds(-987), DateTimeKind.Utc))
                .AddTicks(GetTimestamp());
        }

        public void Pass(TimeSpan time) => Interlocked.Add(ref _passedTicks, time.Ticks);

        public int TimesAskedBy(int thread) => _askedBy.Count(asker => asker == thread);
    }
}
#endif
