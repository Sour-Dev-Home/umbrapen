using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Umbrapen.Network;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Attack;

/// <summary>
/// The PC: Umbrapen's own server, Connection and listener with a made-up pen behind them (<see cref="MadeUpPc"/>), and
/// beside it a listener for control 2 and two more Umbrapens that the rows about time need. It answers questions about
/// itself on a local socket that only its own container can reach.
/// </summary>
internal sealed class PcRole : IDisposable
{
    private const string QuestionPath = "/tmp/pc.sock";
    private const int TicksPerSecond = 10;
    private static readonly TimeSpan TickEvery = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan NoFilesFor = TimeSpan.FromSeconds(3);
    private const int SlowLookMs = 14_000;

    private readonly MadeUpPc _pc = new(TestNetwork.Port, new PcWorld());
    private readonly MadeUpPc _slow = new(TestNetwork.SlowPort, new PcWorld());
    private readonly TimedPc _timed = new();
    private readonly PcWorld _controlWorld = new();

    // Those that show pictures.
    private readonly MadeUpPc _mirror = new(TestNetwork.MirrorPort, new PcWorld(), mirrors: true);
    private readonly MadeUpPc _mirrorOwn = new(TestNetwork.MirrorOwnPort, new PcWorld(), mirrors: true);
    private readonly MadeUpPc _mirrorSlow = new(TestNetwork.MirrorSlowPort, new PcWorld(), mirrors: true);
    private readonly TimedMirrorPc _mirrorTimed = new();
    private readonly Dictionary<string, MirrorScript> _scripts;
    private readonly SessionServer _controlServer;
    private readonly PenListener _control;
    private long _ticks;
    private double _droppedByQueue;
    private int _fullSeconds;

    // The highest since they were last asked for.
    private double _mostMemoryMb;
    private int _mostThreads;

    private PcRole()
    {
        _controlServer = new SessionServer(
            _controlWorld, _controlWorld, _controlWorld, _controlWorld, _controlWorld);
        var pc = new PcAddresses();
        pc.Set([TestNetwork.Pc, TestNetwork.PcSecond]);
        _control = Listeners.Start(
            TestNetwork.ControlPort, TestNetwork.Outside, pc, _controlServer, _controlWorld, () => true);
        _scripts = new Dictionary<string, MirrorScript>
        {
            ["mirror-path"] = new(_mirror, "mirror-path"),
            ["mirror-attacked"] = new(_mirror, "mirror-attacked"),
            ["mirror-own"] = new(_mirrorOwn, "mirror-own"),
        };
    }

    /// <summary>Runs until the container ends.</summary>
    public static async Task RunAsync()
    {
        TestNetwork.Check(TestNetwork.Pc);
        using var pc = new PcRole();
        await pc.OpenAsync();
        using var questions = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        questions.Bind(new UnixDomainSocketEndPoint(QuestionPath));
        questions.Listen();
        while (true)
        {
            try
            {
                using var asker = await questions.AcceptAsync();
                await using var stream = new NetworkStream(asker);
                using var reader = new StreamReader(stream);
                await using var writer = new StreamWriter(stream);
                var question = (await reader.ReadLineAsync() ?? "").Split(' ');
                await writer.WriteLineAsync(question.Length == 2 ? pc.Answer(question[0], question[1]) : "");
            }
            catch (Exception gone) when (gone is IOException or SocketException)
            {
                // The one who asked is gone, or there are no files left for a moment.
                await Task.Delay(TickEvery);
            }
        }
    }

    /// <summary>Asks the PC of this container, and gives its answer.</summary>
    public static async Task<string> AskAsync(string question, string name)
    {
        using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        await socket.ConnectAsync(new UnixDomainSocketEndPoint(QuestionPath), patience.Token);
        await using var stream = new NetworkStream(socket);
        await using var writer = new StreamWriter(stream) { AutoFlush = true };
        await writer.WriteLineAsync($"{question} {name}");
        using var reader = new StreamReader(stream);
        var answer = await reader.ReadToEndAsync(patience.Token);
        return answer.Length > 0 ? answer.TrimEnd() : throw new IOException("The PC didn't answer.");
    }

    public void Dispose()
    {
        _pc.Dispose();
        _slow.Dispose();
        _timed.Dispose();
        _mirror.Dispose();
        _mirrorOwn.Dispose();
        _mirrorSlow.Dispose();
        _mirrorTimed.Dispose();
        _control.Dispose();
        _controlServer.Dispose();
    }

    /// <summary>A release opens its port only after a click, so somebody clicks.</summary>
    private async Task OpenAsync()
    {
        _pc.Run(OnTick);
        _slow.Run();
        _mirror.Run();
        _mirrorOwn.Run();
        _mirrorSlow.Run();
        _pc.Click();
        _slow.Click();
        // Not at once: the pen is still off in the first second.
        while (!_pc.IsOpen || !_slow.IsOpen)
            await Task.Delay(TickEvery);
    }

    private void OnTick()
    {
        _controlServer.Tick();
        try
        {
            _mostMemoryMb = Math.Max(_mostMemoryMb, Environment.WorkingSet / 1048576.0);
            _mostThreads = Math.Max(_mostThreads, Threads());
            if (++_ticks % TicksPerSecond != 0)
                return;
            var dropped = QueueWasFull();
            _fullSeconds += dropped > _droppedByQueue ? 1 : 0;
            _droppedByQueue = dropped;
        }
        catch (IOException)
        {
            // No files are left for a moment, on purpose.
        }
    }

    private string Answer(string question, string name)
    {
        // Where the name says so, it is about the one that shows pictures.
        var pc = TestNetwork.PortOf(name) == TestNetwork.MirrorPort ? _mirror : _pc;
        switch (question)
        {
            case "script":
                _scripts[name].Start();
                return "";
            case "states":
                return string.Join('\n', _scripts[name].Notes().Select(note => note.Line()));
            case "show":
                // To the iPad that comes next, and only once.
                pc.World.Pair(PcWorld.Again);
                pc.Click();
                _ = Task.Run(() => pc.Show(TimeSpan.FromSeconds(20)));
                return "";
            case "show-until-seen":
                pc.Yeses.Clear();
                _ = Task.Run(() => pc.ShowUntilSeen(TimeSpan.FromSeconds(40)));
                return "";
            case "yes":
                return new Note { What = name, Numbers = { ["tries"] = pc.YesesTried }, DueUs = [.. pc.Yeses] }.Line();
            case "slow-mirror":
                _mirrorSlow.World.Pair(PcWorld.First);
                _mirrorSlow.Click();
                _ = Task.Run(() => _mirrorSlow.Show(TimeSpan.FromSeconds(20)));
                return "";
            case "slow-mirror-look":
                _mirrorSlow.SlowDownOneLook(SlowLookMs);
                return "";
            case "start-mirror-timed":
                _mirrorTimed.Start();
                return "";
            case "mirror-timed":
                return _mirrorTimed.Result(name).Line();
            case "status":
                return Status(name, pc).Line();
            case "frames":
                var frames = pc.World.TakeFrames();
                return new Note
                {
                    What = name,
                    DueUs = [.. frames.Select(frame => frame.DueUs)],
                    DelayUs = [.. frames.Select(frame => frame.DelayUs)],
                }.Line();
            case "peaks":
                var peaks = new Note
                {
                    What = name,
                    Numbers = { ["memoryMb"] = _mostMemoryMb, ["threads"] = _mostThreads },
                };
                (_mostMemoryMb, _mostThreads) = (0, 0);
                return peaks.Line();
            case "code":
                var code = _pc.ShowCode();
                return $"{Convert.ToHexString(code.KeyId)} {Convert.ToHexString(code.Secret)}";
            case "click":
                return Clicked(name, () => pc.Click()).Line();
            case "stop":
                return Clicked(name, () => _pc.Stop()).Line();
            case "no-files":
                _ = Task.Run(UseUpFilesAsync);
                return "";
            case "slow-look":
                _slow.SlowDownOneLook(SlowLookMs);
                return "";
            case "held":
                var (fromUs, toUs) = (TestNetwork.PortOf(name) == TestNetwork.MirrorSlowPort ? _mirrorSlow : _slow).Held;
                return new Note { What = name, Numbers = { ["fromUs"] = fromUs, ["toUs"] = toUs } }.Line();
            case "start-timed":
                _timed.Start();
                return "";
            case "timed":
                return _timed.Result(name).Line();
            default:
                throw new ArgumentException("No such question.", nameof(question));
        }
    }

    private Note Clicked(string name, Action click)
    {
        var atUs = Note.NowUs;
        click();
        return new Note
        {
            What = name,
            Numbers = { ["atUs"] = atUs, ["tookMs"] = (Note.NowUs - atUs) / 1000.0, ["isOpen"] = _pc.IsOpen ? 1 : 0 },
        };
    }

    private Note Status(string name, MadeUpPc pc)
    {
        GC.Collect();
        var (listener, port) = (pc.Listener!, pc.Port!);
        return new Note
        {
            What = name,
            Numbers =
            {
                ["accepted"] = port.Accepted,
                ["turnedAway"] = listener.TurnedAway,
                ["senders"] = listener.Remotes.Remotes,
                ["input"] = pc.World.Input,
                ["tooOld"] = pc.World.TooOld,
                ["dropped"] = pc.DroppedPackets + listener.DroppedMessages,
                ["broken"] = listener.IsBroken ? 1 : 0,
                ["isOpen"] = pc.IsOpen ? 1 : 0,
                ["isAgreed"] = pc.Server.IsMirroringAgreed ? 1 : 0,
                ["pictures"] = pc.Made,
                ["connections"] = Connections(TestNetwork.PortOf(name)),
                ["noFilesInARow"] = port.NoFilesInARow,
                ["fullSeconds"] = _fullSeconds,
                ["memoryMb"] = Environment.WorkingSet / 1048576.0,
                ["heapMb"] = GC.GetTotalMemory(forceFullCollection: false) / 1048576.0,
                ["threads"] = Threads(),
                ["files"] = Directory.EnumerateFileSystemEntries("/proc/self/fd").Count(),
            },
            Errors = port.Errors.Concat(pc.Problems.GroupBy(one => one)
                .Select(one => new KeyValuePair<string, long>("port: " + one.Key, one.Count()))).ToDictionary(),
        };
    }

    private static int Threads() => Directory.EnumerateDirectories("/proc/self/task").Count();

    /// <summary>The connections to this port that Linux has open in this container.</summary>
    private static int Connections(int port)
    {
        const string Established = "01";
        var end = ":" + port.ToString("X4", CultureInfo.InvariantCulture);
        return File.ReadLines("/proc/net/tcp").Skip(1)
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Count(fields => fields[1].EndsWith(end, StringComparison.Ordinal) && fields[3] == Established);
    }

    /// <summary>How many connections Linux dropped in this container because a queue of accepted ones was full.</summary>
    private static double QueueWasFull()
    {
        var lines = File.ReadLines("/proc/net/netstat").Where(line => line.StartsWith("TcpExt:", StringComparison.Ordinal))
            .Select(line => line.Split(' ')).ToArray();
        return double.Parse(lines[1][Array.IndexOf(lines[0], "ListenOverflows")], CultureInfo.InvariantCulture);
    }

    /// <summary>Opens files until there are none left, so that the accept itself fails with a real error.</summary>
    private static async Task UseUpFilesAsync()
    {
        var files = new List<FileStream>();
        try
        {
            var until = Note.NowUs + (long)NoFilesFor.TotalMicroseconds;
            while (Note.NowUs < until)
            {
                try
                {
                    files.Add(File.OpenRead("/dev/null"));
                }
                catch (IOException)
                {
                    await Task.Delay(1);
                }
            }
        }
        finally
        {
            files.ForEach(file => file.Dispose());
        }
    }
}
