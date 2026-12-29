using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Umbrapen.Network;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Attack;

/// <summary>
/// The PC: the product's own listener with a made-up pen behind it, and a second one for control 2. It answers questions
/// about itself on a local socket that only its own container can reach.
/// </summary>
internal sealed class PcRole : IDisposable
{
    private const string QuestionPath = "/tmp/pc.sock";
    private const int TicksPerSecond = 10;
    private static readonly TimeSpan TickEvery = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan NoFilesFor = TimeSpan.FromSeconds(3);

    private readonly PcWorld _world = new();
    private readonly PcWorld _controlWorld = new();
    private readonly SessionServer _server;
    private readonly SessionServer _controlServer;
    private readonly PenListener _listener;
    private readonly PenListener _control;
    private WatchedPort? _port;
    private long _ticks;
    private double _droppedByQueue;
    private int _fullSeconds;

    private PcRole(string pageFolder)
    {
        _server = new SessionServer(_world, _world, _world, _world, _world);
        _world.OnAsk = request => _server.AnswerPairing(request, allow: true);
        _controlServer = new SessionServer(
            _controlWorld, _controlWorld, _controlWorld, _controlWorld, _controlWorld);
        var pc = new PcAddresses();
        pc.Set([TestNetwork.Pc, TestNetwork.PcSecond]);
        var page = PageAnswers.Read(pageFolder);
        _listener = PenListener.Start(
            new IPEndPoint(TestNetwork.Pc, TestNetwork.Port),
            new SenderCheck(TestNetwork.Pc, new LocalSubnet(TestNetwork.Pc, TestNetwork.PrefixBits), pc),
            _server, _world, () => true, open: address => _port = new WatchedPort(ListeningSocket.Open(address)),
            page: page);
        _control = PenListener.Start(
            new IPEndPoint(TestNetwork.Pc, TestNetwork.ControlPort),
            new SenderCheck(TestNetwork.Pc, new LocalSubnet(TestNetwork.Outside, TestNetwork.PrefixBits), pc),
            _controlServer, _controlWorld, () => true, page: page);
    }

    /// <summary>Runs until the container ends.</summary>
    public static async Task RunAsync()
    {
        TestNetwork.Check(TestNetwork.Pc);
        var folder = Directory.CreateTempSubdirectory("page-").FullName;
        await File.WriteAllTextAsync(Path.Combine(folder, "index.html"), "<!doctype html>the page");
        using var pc = new PcRole(folder);
        using var ticks = new Timer(_ => pc.Tick(), null, TickEvery, TickEvery);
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
        return await reader.ReadLineAsync(patience.Token) ?? throw new IOException("The PC didn't answer.");
    }

    public void Dispose()
    {
        _listener.Dispose();
        _control.Dispose();
        _server.Dispose();
        _controlServer.Dispose();
    }

    private void Tick()
    {
        _server.Tick();
        _controlServer.Tick();
        if (++_ticks % TicksPerSecond != 0)
            return;
        try
        {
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
        switch (question)
        {
            case "status":
                return Status(name).Line();
            case "frames":
                var frames = _world.TakeFrames();
                return new Note
                {
                    What = name,
                    DueUs = [.. frames.Select(frame => frame.DueUs)],
                    DelayUs = [.. frames.Select(frame => frame.DelayUs)],
                }.Line();
            case "code":
                var code = _server.ShowPairingCode();
                return $"{Convert.ToHexString(code.KeyId)} {Convert.ToHexString(code.Secret)}";
            case "no-files":
                _ = Task.Run(UseUpFilesAsync);
                return "";
            default:
                throw new ArgumentException("No such question.", nameof(question));
        }
    }

    private Note Status(string name)
    {
        GC.Collect();
        return new Note
        {
            What = name,
            Numbers =
            {
                ["accepted"] = _port!.Accepted,
                ["turnedAway"] = _listener.TurnedAway,
                ["senders"] = _listener.Remotes.Remotes,
                ["input"] = _world.Input,
                ["tooOld"] = _world.TooOld,
                ["dropped"] = _server.DroppedPackets + _listener.DroppedMessages,
                ["broken"] = _listener.IsBroken ? 1 : 0,
                ["noFilesInARow"] = _port.NoFilesInARow,
                ["fullSeconds"] = _fullSeconds,
                ["memoryMb"] = Environment.WorkingSet / 1048576.0,
                ["heapMb"] = GC.GetTotalMemory(forceFullCollection: false) / 1048576.0,
                ["files"] = Directory.EnumerateFileSystemEntries("/proc/self/fd").Count(),
            },
            Errors = new Dictionary<string, long>(_port.Errors),
        };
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
