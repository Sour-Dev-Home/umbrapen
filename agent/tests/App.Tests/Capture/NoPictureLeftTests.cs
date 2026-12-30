using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net.WebSockets;
using System.Reflection;
using System.Runtime.ExceptionServices;
#if DEBUG
using Umbrapen.Core.Delay;
#endif
using Umbrapen.Core;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Network.Tests;
using Umbrapen.Platform.Capture;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests.Capture;

/// <summary>
/// Nothing of a picture is left in a file, a log, an error or a report (threat 35; docs/release-listener-plan.md, step 18).
/// A made-up monitor full of noise goes the whole way: the capture, WPF's encoder, whole and in tiles, the sealing and a real
/// loopback connection to an iPad. Then it ends: once for each reason that the event log knows, and in some more ways, a few
/// of them with an error whose own text holds the picture. After that, everything that the program wrote or would say is
/// searched for the picture, as pixels and as JPEG.
/// <para>
/// Not looked at: the memory (<c>ScreenPicturesTests</c>, <c>MirrorSocketTests</c>), Windows' own crash reports, and files
/// that somebody would write elsewhere: which code writes files at all is in <see cref="NobodyWritesPicturesTests"/>.
/// </para>
/// </summary>
public sealed class NoPictureLeftTests
{
    [Theory]
    [InlineData("stop on the PC", "stopped on the PC")]
    [InlineData("pause", "paused on the PC")]
    [InlineData("a new code", "a pairing code was asked for")]
    [InlineData("a lock", "Windows was locked")]
    [InlineData("a sleep", "the PC went to sleep")]
    [InlineData("the iPad is removed", "an iPad was being removed")]
    [InlineData("stop on the iPad", "stopped on the iPad")]
    [InlineData("the iPad is gone", null)]
    [InlineData("the port closes", null)]
    [InlineData("the program quits", "Umbrapen closed")]
    [InlineData("Windows takes the screen away", "Windows took the picture away")]
    [InlineData("the encoder fails", "something went wrong")]
    [InlineData("the encoder fails at tiles", "something went wrong")]
    [InlineData("the capture fails", "something went wrong")]
    [InlineData("a send fails", null)]
    [InlineData("a crash", "had a problem")]
    [InlineData("the monitor changes", "the monitor changed")]
    [InlineData("the sign is gone", "its sign couldn't be seen")]
    [InlineData("nobody uses it", "nobody touched the iPad for a long time")]
    [InlineData("the iPad isn't back in time", "iPad didn't come back in time")]
    [InlineData("the iPad never shows one", "iPad showed no picture")]
    [InlineData("the same key twice", "the same iPad was connected twice")]
    [InlineData("another iPad", "iPad disconnected")]
    public async Task Nothing_of_a_picture_is_left_after(string end, string? why)
    {
        using var run = new Run(isLarge: end == "a send fails");
        await run.ShowAsync(isAnswered: end != "the iPad never shows one");

        await run.EndAsync(end);

        Assert.Empty(run.Leaks());
        // What was searched isn't empty: the log says that and why it ended, but for a connection that may come back.
        Assert.Contains("PC screen started", run.Report, StringComparison.Ordinal);
        if (why is not null)
            Assert.Contains(why, run.Report, StringComparison.Ordinal);
    }

    /// <summary>The control: each place is really searched, and each way to write a picture down is recognised.</summary>
    [Theory]
    [InlineData("the event log", "bytes")]
    [InlineData("a file of its own", "JPEG")]
    [InlineData("a file of its own", "base64")]
    [InlineData("a file of its own", "UTF-16")]
    [InlineData("a file of its own", "JSON")]
    [InlineData("a notice", "base64")]
    [InlineData("a notice", "hexadecimal")]
    [InlineData("the report", "decimal")]
    [InlineData("the report", "pixels read as numbers")]
    [InlineData("the report", "pixels as decimal numbers")]
    [InlineData("an error", "pixels as negative numbers")]
    [InlineData("an error", "base64")]
    [InlineData("an error's data", "bytes")]
    [InlineData("a trace", "hexadecimal")]
    public async Task A_picture_that_is_left_is_found(string place, string form)
    {
        using var run = new Run(isLarge: false);
        await run.ShowAsync();
        await run.EndAsync("stop on the PC");
        Assert.Empty(run.Leaks());

        run.Leave(place, form);

        Assert.Equal([place], run.Leaks());
    }

    /// <summary>One mirroring from the yes to its end, and all that the program leaves of it.</summary>
    private sealed class Run : IDisposable
    {
        private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

        private readonly string _folder = Directory.CreateTempSubdirectory("umbrapen-picture-").FullName;
        private readonly PictureTraces _traces = new();
        private readonly Listening _listening;
        private readonly EventLog _log;
        private readonly TestTime _time = new();
        private readonly ConcurrentQueue<string> _notices = new();
        private readonly ConcurrentQueue<Exception> _errors = new();
        private readonly TraceNotes _trace = new();
        private readonly Watched _source;
        private readonly byte[] _packet = new byte[PictureChannel.MaxFromAgentBytes];
        private readonly byte[] _inside = new byte[PictureCodec.MaxBytes];
        private readonly bool _isLarge;
        private ClientWebSocket _pen = null!;
        private TestClient _client = null!;
        private ClientWebSocket _pictures = null!;
        private PictureChannel _channel = null!;
        private uint _answers;
        private byte[] _seen = [];
        private bool _isSignSeen = true;

#if DEBUG
        private readonly MirrorTimings _timings = new();
#endif

        public Run(bool isLarge)
        {
            _isLarge = isLarge;
            AppDomain.CurrentDomain.FirstChanceException += Note;
            Trace.Listeners.Add(_trace);
            _listening = new Listening(onError: _errors.Enqueue);
            _log = new EventLog(LogPath, _time, Patience);
            var monitor = isLarge ? new PenRegion(0, 0, 640, 480) : new PenRegion(0, 0, 320, 200);
            _listening.World.Reach = new MirrorScope(new MonitorPlace("one", monitor, 0), monitor);
            _source = new Watched(monitor, _traces) { IsAlwaysWhole = isLarge };
            Server.Happened = _log.Add;
#if DEBUG
            Server.MirrorTimings = _timings;
#endif
            Server.EnableMirroring(
                agreed => _source.Open(agreed), () => _listening.World.Reach, signSaysSeen: () => true,
                AgentWiring.MirrorFailures(_notices.Enqueue), turns: null, AgentWiring.MirrorLosses(_notices.Enqueue));
            Later(2_000);
        }

        /// <summary>"Report a problem", as the window shows and copies it.</summary>
        public string Report { get; private set; } = "";

        private string LogPath => Path.Combine(_folder, EventLog.FileName);

        private SessionServer Server => _listening.Server;

        /// <summary>The iPad gets a whole picture, one of the whole monitor behind it, and one in tiles.</summary>
        /// <param name="isAnswered">Otherwise it gets one, and never says that it showed it.</param>
        public async Task ShowAsync(bool isAnswered = true)
        {
            (_pen, _client) = await _listening.ActivateAsync();
            await SayAsync(seq => new Message.Hello(
                seq, 0, 0, ClientKind.Web, Message.Hello.TakesTiles, 1024, 640));
            await Listening.Eventually(() => Server.AskToMirror() is { } question && Server.AnswerMirroring(question, true));
            Message.MirrorOffer? offer = null;
            while (offer is null)
                offer = _client.Open((await Listening.ReceiveAsync(_pen))!) as Message.MirrorOffer;
            _channel = PictureChannel.ForClient(offer.Mirroring, offer.AgentKey.Span, offer.ClientKey.Span);
            _pictures = await _listening.OpenAsync(path: "/mirror", receiveBytes: _isLarge ? 8_192 : null);
            await AnswerAsync();
            if (!isAnswered)
            {
                Assert.True(_traces.IsIn(await ReceiveAsync()), "The picture that was sent isn't known");
                return;
            }

            var (isWhole, isBehind, isTiles) = (false, false, _isLarge);
            var patience = Listening.Patience();
            while (!(isWhole && isBehind && isTiles))
            {
                patience.ThrowIfCancellationRequested();
                var inside = await ReceiveAsync();
                // The control for all of the search: this is what has to be found, wherever it is.
                if (TilesCodec.IsTiles(inside))
                {
                    isTiles = true;
                    Assert.True(_traces.IsIn(inside), "The tiles that were sent aren't known");
                }
                else if (PictureCodec.TryDecode(inside, out var picture, out var jpeg, out _) && picture is { } header)
                {
                    (isWhole, isBehind) = (isWhole || header.View != 0, isBehind || header.View == 0);
                    _seen = jpeg.ToArray();
                    Assert.True(_traces.IsIn(inside), "The picture that was sent isn't known");
                }

                await AnswerAsync();
            }
        }

        public async Task EndAsync(string end)
        {
            // The source closes on its own thread, perhaps before the server has noticed and logged why. After these the yes
            // waits for the iPad.
            var mayComeBack = end is "the iPad is gone" or "the port closes" or "a send fails";
            var isOver = () => _source.IsClosed && (mayComeBack || Server.MirrorState == MirrorState.None);
            switch (end)
            {
                case "stop on the PC":
                    Server.StopPictures();
                    break;
                case "pause":
                    Server.Pause();
                    break;
                case "a new code":
                    _ = Server.ShowPairingCode();
                    break;
                case "a lock":
                    Server.SessionChanged();
                    break;
                case "a sleep":
                    Server.Suspending();
                    break;
                case "the iPad is removed":
                    Server.Removing(Listening.Id);
                    _listening.World.Devices.Clear();
                    Server.Remove(Listening.Id);
                    break;
                case "stop on the iPad":
                    await SayAsync(seq => new Message.MirrorSignal(
                        seq, (ulong)_listening.World.NowMicros, MirrorSignalKind.Stop));
                    break;
                case "the iPad is gone" or "the iPad never shows one":
                    _pictures.Abort();
                    _pen.Abort();
                    break;
                case "the iPad isn't back in time":
                    await GoAwayAsync();
                    Later(MirrorAgreement.MaxAwayUs / World.Ms);
                    break;
                case "the monitor changes":
                    var other = new PenRegion(0, 0, 640, 400);
                    _listening.World.Reach = new MirrorScope(new MonitorPlace("one", other, 0), other);
                    break;
                case "the sign is gone":
                    _isSignSeen = false;
                    break;
                case "nobody uses it":
                    // Without 20 minutes of ticks.
                    typeof(MirrorAgreement).GetField("_touchUs", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(
                        Server.CurrentMirroring!.Agreement,
                        _listening.World.NowMicros - MirrorAgreement.PauseAfterUs - MirrorAgreement.EndAfterPausedUs);
                    break;
                case "the same key twice":
                    // A third session within the second in which the first one is asked whether it is still there.
                    _ = await _listening.ActivateAsync();
                    _ = await _listening.ActivateAsync();
                    break;
                case "another iPad":
                    // While the first one is there, another one is turned away and changes nothing.
                    await GoAwayAsync();
                    var (id, key) = (new byte[16], new byte[32]);
                    (id[0], key[0]) = (2, 2);
                    Assert.True(_listening.World.TryAdd(id, key, "Another iPad"));
                    _ = await _listening.ActivateAsync(id, key);
                    break;
                case "the port closes":
                    _listening.Listener.Dispose();
                    break;
                case "the program quits":
                    Server.Dispose();
                    break;
                case "Windows takes the screen away":
                    _source.IsTakenAway = true;
                    break;
                case "a send fails":
                    await HoldUpSendAsync();
                    // Not in the middle of a message only: the packet that is on its way never arrives.
                    _pictures.Abort();
                    break;
                default:
                    var crash = Crash();
                    _source.Fails = end switch
                    {
                        "the encoder fails" => Fault.Whole,
                        "the encoder fails at tiles" => Fault.Tiles,
                        "the capture fails" => Fault.Capture,
                        "a crash" => Fault.Whole,
                        _ => throw new ArgumentOutOfRangeException(nameof(end)),
                    };
                    if (end == "a crash")
                        _source.Crashes = error => crash.Handle(error, isWindow: false);
                    break;
            }

            var patience = Listening.Patience();
            while (!isOver())
            {
                Later(20);
                // Without its sign it goes on for some seconds, and the iPad is there all that time.
                if (!_isSignSeen)
                    await SayAliveAsync();
                await Task.Delay(5, patience);
            }

            if (_source.Fails != Fault.None)
            {
                // The error was there with the picture in its text, and was seen as any other would be.
                Assert.NotNull(_source.Planted);
                Assert.Contains(_source.Planted, _errors);
                Assert.True(_traces.IsIn(_source.Planted.Message));
            }

            if (end is "Windows takes the screen away" or "the encoder fails" or "the encoder fails at tiles" or "the capture fails")
                await Listening.Eventually(() => !_notices.IsEmpty);
            WriteAll();
        }

        /// <summary>Where the picture is, in the names that <see cref="Leave"/> takes.</summary>
        public string[] Leaks()
        {
            var places = new SortedSet<string>(StringComparer.Ordinal);
            var files = Directory.GetFiles(_folder, "*", SearchOption.AllDirectories);
            Assert.Contains(LogPath, files);
            foreach (var file in files)
            {
                if (_traces.IsIn(File.ReadAllBytes(file)) || _traces.IsIn(Path.GetFileName(file)))
                    places.Add(file == LogPath ? "the event log" : "a file of its own");
            }

            if (_notices.Any(_traces.IsIn))
                places.Add("a notice");
            if (_traces.IsIn(Report))
                places.Add("the report");
            if (_trace.All.Any(_traces.IsIn))
                places.Add("a trace");
            foreach (var error in _errors.Where(error => error != _source.Planted))
            {
                if (_traces.IsIn(error.Message))
                    places.Add("an error");
                if (error.Data.Cast<DictionaryEntry>().Any(one => IsIn(one.Key) || IsIn(one.Value)))
                    places.Add("an error's data");
            }

            return [.. places];

            bool IsIn(object? one) => one is byte[] bytes ? _traces.IsIn(bytes) : _traces.IsIn($"{one}");
        }

        /// <summary>Does what the program must not.</summary>
        public void Leave(string place, string form)
        {
            // A small part from the middle, as a message that was cut off would hold.
            var part = _source.Pixels.AsSpan(1_001, 12);
            var bytes = new byte[part.Length * 4];
            Buffer.BlockCopy(part.ToArray(), 0, bytes, 0, bytes.Length);
            var base64 = Convert.ToBase64String(bytes);
            var text = form switch
            {
                "base64" or "UTF-16" => $"No room for {base64}.",
                "hexadecimal" => $"At 1: {BitConverter.ToString(bytes)}",
                "decimal" => $"[{string.Join(", ", bytes)}]",
                "pixels read as numbers" => string.Join(' ', part.ToArray().Select(pixel => $"0x{pixel:X8}")),
                "pixels as decimal numbers" => string.Join(", ", part.ToArray()),
                // As an array of int would be written: the A makes each one negative.
                "pixels as negative numbers" => string.Join(' ', part.ToArray().Select(pixel => unchecked((int)pixel))),
                "JSON" => $$"""{"last":"{{base64.Replace("+", "\\u002B", StringComparison.Ordinal)}}"}""",
                _ => "",
            };
            switch (place)
            {
                case "the event log":
                    using (var file = new FileStream(LogPath, FileMode.Append))
                        file.Write(bytes);
                    break;
                case "a file of its own":
                    var left = Path.Combine(Directory.CreateDirectory(Path.Combine(_folder, "deeper")).FullName, "left.tmp");
                    if (form == "JPEG")
                        File.WriteAllBytes(left, _seen.AsSpan(_seen.Length / 2, 40));
                    else
                        File.WriteAllText(left, text, form == "UTF-16" ? System.Text.Encoding.Unicode : System.Text.Encoding.UTF8);
                    break;
                case "a notice":
                    _notices.Enqueue(text);
                    break;
                case "the report":
                    Report += text;
                    break;
                case "an error":
                    Throw(new InvalidOperationException(text));
                    break;
                case "an error's data":
                    Throw(new InvalidOperationException("It says nothing.") { Data = { ["last"] = bytes } });
                    break;
                case "a trace":
                    Trace.WriteLine(text);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(place));
            }

            static void Throw(Exception error)
            {
                try
                {
                    throw error;
                }
                catch (InvalidOperationException)
                {
                    // Nobody has to tell of it: it is noticed as it is thrown.
                }
            }
        }

        public void Dispose()
        {
            AppDomain.CurrentDomain.FirstChanceException -= Note;
            Trace.Listeners.Remove(_trace);
            _trace.Dispose();
            _listening.Dispose();
            _channel?.Dispose();
            _log.Dispose();
            Directory.Delete(_folder, recursive: true);
        }

        /// <summary>Everything that the program writes or shows by itself or by a click.</summary>
        private void WriteAll()
        {
            var copied = new List<string>();
            var report = new ReportModel(
                _log.Read, _log.TryDelete, () => [new MonitorSize(320, 200, 100)], copied.Add, () => "", _time,
                refused: () => 0);
            report.Read();
            Assert.True(report.Copy());
            Report = Assert.Single(copied);
#if DEBUG
            var figures = new DelayModel(
                new DelayStats(() => new GcPauses(0, 0)), new DelayFiles(Path.Combine(_folder, "delay"), _time, _ => { }),
                _timings);
            figures.Save();
            // What is searched has figures of the pictures. Not the time between two: that is left out when it was over a
            // second, and on a slow machine the made-up clock runs on for longer than that while one is made.
            Assert.Contains("\nMake: ", File.ReadAllText(Assert.Single(
                Directory.GetFiles(Path.Combine(_folder, "delay")))), StringComparison.Ordinal);
#endif
            // The file is written on another thread, and free after that.
            _log.Dispose();
        }

        /// <summary>The program's own handler. The steps that would touch the user's desktop only note their words.</summary>
        private CrashHandler Crash() => new(
            new CrashSteps
            {
                Lift = Server.Dispose,
                LiftAlone = () => { },
                Clear = () => { },
                Record = what => _log.TryAddLast(what, Patience),
                Show = isPenUp => _notices.Enqueue(string.Join(' ', new AfterProblem(isPenUp, EndingProcess.Current()).Arguments())),
                ShowPlainly = isPenUp => _notices.Enqueue(CrashMessage.PlainText(isPenUp)),
                End = () => { },
            },
            patience: 10);

        // Every error of the process while this runs, also those of other tests, which hold nothing of this picture.
        private void Note(object? sender, FirstChanceExceptionEventArgs e) => _errors.Enqueue(e.Exception);

        /// <summary>The iPad is lost, and the yes waits for it.</summary>
        private async Task GoAwayAsync()
        {
            _pictures.Abort();
            _pen.Abort();
            var patience = Listening.Patience();
            // Each connection is noticed as lost by itself.
            while (Server.MirrorState != MirrorState.Away || Server.Status.ConnectedKeyId is not null)
            {
                Later(20);
                await Task.Delay(5, patience);
            }
        }

        /// <summary>The iPad reads nothing more, until a picture can't be handed over whole.</summary>
        private async Task HoldUpSendAsync()
        {
            var patience = Listening.Patience();
            var since = Stopwatch.StartNew();
            var before = -1;
            while (since.ElapsedMilliseconds < 500)
            {
                Later(20);
                await SayAliveAsync();
                await Task.Delay(20, patience);
                // One was made and not sealed and sent, and that stays so.
                if (_source.Made == before && _source.Made > _source.Told)
                    continue;
                before = _source.Made;
                since.Restart();
                patience.ThrowIfCancellationRequested();
                Assert.True(_source.Made <= _source.Told + 1);
            }
        }

        private async Task<byte[]> ReceiveAsync()
        {
            var length = 0;
            while (true)
            {
                var next = _pictures.ReceiveAsync(_packet.AsMemory(length), Listening.Patience()).AsTask();
                while (await Task.WhenAny(next, Task.Delay(10)) != next)
                {
                    Later(20);
                    await SayAliveAsync();
                }

                var part = await next;
                Assert.Equal(WebSocketMessageType.Binary, part.MessageType);
                length += part.Count;
                if (part.EndOfMessage)
                    break;
            }

            Assert.True(_channel.TryOpen(_packet.AsSpan(0, length), _inside, out var insideLength));
            return _inside[..insideLength];
        }

        private void Later(long ms)
        {
            for (var left = ms; left > 0; left -= 100)
            {
                _listening.World.NowMicros += Math.Min(left, 100) * World.Ms;
                Server.Tick();
                if (_isSignSeen)
                    Server.SignSeen();
            }
        }

        private Task SayAsync(Func<uint, Message> create) => Listening.SendAsync(_pen, _client.Seal(create));

        private Task SayAliveAsync()
        {
            var now = (ulong)_listening.World.NowMicros;
            return SayAsync(seq => new Message.Pong(seq, now, now, now));
        }

        private async Task AnswerAsync()
        {
            var message = new byte[Codec.MaxMessageBytes];
            var shown = _answers++;
            var length = Codec.Encode(new Message.PictureShown(shown, shown), message);
            var packet = new byte[Datagram.MaxBytes];
            Assert.True(_channel.TrySeal(message.AsSpan(0, length), packet, out var sealedLength));
            await Listening.SendAsync(_pictures, packet[..sealedLength]);
        }
    }

    private enum Fault
    {
        None,
        Whole,
        Tiles,
        Capture,
    }

    /// <summary>What a development build, or a library, writes for whoever listens.</summary>
    private sealed class TraceNotes : TraceListener
    {
        private readonly ConcurrentQueue<string> _all = new();

        public IEnumerable<string> All => _all;

        public override void Write(string? message) => _all.Enqueue(message ?? "");

        public override void WriteLine(string? message) => _all.Enqueue(message ?? "");
    }

    /// <summary>
    /// The program's own pictures of a monitor that doesn't exist. It makes every pixel and every JPEG known to the search
    /// before it is given on, and fails when it is told to, with the picture in the error's text.
    /// </summary>
    private sealed class Watched(PenRegion monitor, PictureTraces traces) : INamedPictureSource
    {
        private readonly Random _noise = new(18);
        private ScreenPictures _pictures = null!;
        private FakeDesktop _desktop = null!;
        private volatile bool _isClosed;
        private volatile Fault _fails;
        private volatile Exception? _planted;
        private volatile bool _isTakenAway;
        private int _made;
        private int _told;

        public static string WhatItShows => ScreenPictures.WhatItShows;

        /// <summary>The monitor's, as 0xAARRGGBB.</summary>
        public uint[] Pixels { get; } = new uint[monitor.Width * monitor.Height];

        public bool IsClosed => _isClosed;

        public Fault Fails
        {
            get => _fails;
            set => _fails = value;
        }

        public bool IsTakenAway
        {
            get => _isTakenAway;
            set => _isTakenAway = value;
        }

        public bool IsAlwaysWhole { get; init; }

        /// <summary>The error that held the picture.</summary>
        public Exception? Planted => _planted;

        /// <summary>What gets the error first, as .NET would call it when nobody catches it.</summary>
        public Action<Exception>? Crashes { get; set; }

        public int Made => Volatile.Read(ref _made);

        /// <summary>How many of them were sent, or refused.</summary>
        public int Told => Volatile.Read(ref _told);

        public static void EndThread() => ScreenPictures.EndThread();

        public Watched Open(MirrorScope agreed)
        {
            // On the thread that makes the pictures, as the real one. The program gives that one less than the others, for the
            // pen. Beside other tests on a slow machine it then got no time to make a picture for half a minute.
            Thread.CurrentThread.Priority = ThreadPriority.Normal;
            _desktop = new FakeDesktop(monitor.Width, monitor.Height) { WhileWaiting = Change };
            Repaint(monitor);
            // Not all of the monitor, so that a picture of the whole of it goes too.
            var part = new PenRegion(16, 8, monitor.Width - 64, monitor.Height - 40);
            var view = new PenView(1, monitor, part);
            _pictures = new ScreenPictures(agreed, _ => _desktop, () => view);
            return this;
        }

        public bool WaitForChange(out PictureLoss? loss) => _pictures.WaitForChange(out loss);

        public bool Draw(long nowUs, out PictureLoss? loss)
        {
            var isDrawn = _pictures.Draw(nowUs, out loss);
            if (Fails == Fault.Capture && isDrawn)
                Fail(_pictures.Pixels[..4_000].ToArray());
            return isDrawn;
        }

        public bool TryCompress(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg)
        {
            var isMade = _pictures.TryCompress(out picture, out jpeg);
            Assert.True(isMade, "The noise doesn't fit in a packet");
            traces.AddJpeg(jpeg.Span);
            Interlocked.Increment(ref _made);
            if (Fails == Fault.Whole)
                Fail(jpeg.ToArray());
            return isMade;
        }

        public bool TryCompressTiles(
            out PictureHeader picture, out ReadOnlyMemory<TilePiece> pieces, out ReadOnlyMemory<byte> data)
        {
            // Then a whole one is made: one whose encoder fails, or one that is too large to be handed over at once.
            if (Fails == Fault.Whole || IsAlwaysWhole)
            {
                (picture, pieces, data) = (default, default, default);
                return false;
            }

            if (!_pictures.TryCompressTiles(out picture, out pieces, out data))
                return false;
            var at = 0;
            foreach (var piece in pieces.Span)
            {
                traces.AddJpeg(data.Span.Slice(at, piece.Length));
                at += piece.Length;
            }

            Interlocked.Increment(ref _made);
            if (Fails == Fault.Tiles)
                Fail(data.ToArray());
            return true;
        }

        public void Sealed(bool isSealed)
        {
            _pictures.Sealed(isSealed);
            Interlocked.Increment(ref _told);
        }

        public bool ShowsPresentView => _pictures.ShowsPresentView;

#if DEBUG
        public PictureFacts Facts => _pictures.Facts;

        public bool KnowsView => _pictures.KnowsView;
#endif

        public BackdropNeed Backdrop => _pictures.Backdrop;

        public bool TryMakeBackdrop(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg)
        {
            var isMade = _pictures.TryMakeBackdrop(out picture, out jpeg);
            if (isMade)
                traces.AddJpeg(jpeg.Span);
            return isMade;
        }

        public bool? CatchUp(long nowUs, out PictureLoss? loss) => _pictures.CatchUp(nowUs, out loss);

        public void Clear() => _pictures.Clear();

        public void Dispose()
        {
            _pictures.Dispose();
            _desktop.Dispose();
            _isClosed = true;
        }

        /// <summary>Something small changes each time that the program looks, so that tiles are worth it.</summary>
        private void Change()
        {
            _desktop.Result = _isTakenAway ? FakeDesktop.AccessLost : 0;
            if (!_isTakenAway && _desktop.Asked > 1)
                Repaint(new PenRegion(40, 40, 20, 20));
        }

        private void Repaint(PenRegion area)
        {
            for (var y = area.Top; y < area.Top + area.Height; y++)
            {
                var row = Pixels.AsSpan((y * monitor.Width) + area.Left, area.Width);
                foreach (ref var pixel in row)
                    pixel = 0xFF00_0000 | (uint)_noise.Next(1 << 24);
                traces.AddPixels(row);
            }

            _desktop.Paint((x, y) => Pixels[(y * monitor.Width) + x]);
        }

        private void Fail(byte[] picture)
        {
            var text = Convert.ToBase64String(picture);
            _planted = new InvalidOperationException(text) { Data = { ["picture"] = picture } };
            if (Crashes is not { } crashes)
                throw _planted;
            try
            {
                throw _planted;
            }
            catch (InvalidOperationException error)
            {
                crashes(error);
            }

            throw _planted;
        }
    }
}
