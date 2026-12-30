using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Umbrapen.Attack;

/// <summary>
/// The floods of the attack test, from a container of the test to the PC's container and nowhere else: the target is a
/// constant, and <see cref="TestNetwork.Check"/> has to agree before the first connection.
/// </summary>
internal sealed class Flood
{
    // More than the PC's 512 waiting connections and 32 places together, so that a flood could fill both.
    private const int OutsideWorkers = 600;

    // A stranger's: as many as the PC lets in from one address. With more, most connections are refused at the accept, and
    // the few that get in wait for this program's turn while they hold their place.
    private const int StrangerWorkers = 12;
    private const int LongestSeconds = 120;

    /// <summary>Asks for the pictures from outside.</summary>
    public const string MirrorOutside = "mirror-outside";

    /// <summary>
    /// A stranger's on both paths: two of three ask for the pictures, and one opens the pen's WebSocket. Only the first
    /// ones' 404 counts for its strength.
    /// </summary>
    public const string MirrorOne = "mirror-one";

    private static readonly TimeSpan OneConnection = TimeSpan.FromSeconds(3);

    private readonly string _kind;
    private readonly int _port;
    private long _pens;
    private readonly ConcurrentDictionary<string, long> _errors = new();
    private long _tried;
    private long _connected;
    private long _reset;
    private long _expected;
    private readonly long _fromUs = Note.NowUs;
    private readonly long[] _eachSecond = new long[LongestSeconds + 10]; // The last connections may end later

    private Flood(string kind) => (_kind, _port) = (kind, TestNetwork.PortOf(kind));

    public static IPAddress SenderOf(string kind) => kind switch
    {
        "outside-stay" or "outside-reset" or MirrorOutside => TestNetwork.Outside,
        "stranger-missing" or "stranger-pen" or MirrorOne => TestNetwork.Stranger,
        _ => throw new ArgumentException("No such flood.", nameof(kind)),
    };

    public static async Task<Note> RunAsync(string kind, int seconds)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(seconds, LongestSeconds);
        TestNetwork.Check(SenderOf(kind), TestNetwork.Pc);
        var flood = new Flood(kind);
        using var over = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        var workers = SenderOf(kind).Equals(TestNetwork.Stranger) ? StrangerWorkers : OutsideWorkers;
        await Task.WhenAll(Enumerable.Range(0, workers).Select(i => Task.Run(() => flood.WorkAsync(i, over.Token))));
        var toUs = Note.NowUs;
        return new Note
        {
            What = "flood." + kind,
            Numbers =
            {
                ["fromUs"] = flood._fromUs, ["toUs"] = toUs, ["tried"] = flood._tried, ["connected"] = flood._connected,
                ["reset"] = flood._reset, ["expected"] = flood._expected, ["pens"] = flood._pens,
                ["perSecond"] = flood._connected / ((toUs - flood._fromUs) / 1e6),
            },
            Errors = new Dictionary<string, long>(flood._errors),
            EachSecond = flood._eachSecond[..Math.Min(flood._eachSecond.Length, (int)((toUs - flood._fromUs) / 1_000_000))],
        };
    }

    private void CountThisSecond()
    {
        var second = (Note.NowUs - _fromUs) / 1_000_000;
        if (second < _eachSecond.Length)
            Interlocked.Increment(ref _eachSecond[second]);
    }

    private void NoteConnected()
    {
        Interlocked.Increment(ref _connected);
        if (_kind.Contains("outside", StringComparison.Ordinal))
            CountThisSecond();
    }

    /// <summary>What this one asks for, or null when it says nothing.</summary>
    private byte[]? RequestOf(int worker) => _kind switch
    {
        "stranger-pen" => Http.OpenPen(_port),
        "stranger-missing" => Http.Get(Http.Missing),
        MirrorOutside => Http.Open("/mirror", _port),
        MirrorOne => IsForThePen(worker) ? Http.OpenPen(_port) : Http.Open("/mirror", _port),
        _ => null,
    };

    private bool IsForThePen(int worker) => _kind == "stranger-pen" || (_kind == MirrorOne && worker % 3 == 0);

    /// <summary>Only the answer that belongs to the request shows that it went all the way. Others are counted apart.</summary>
    private void NoteAnswer(ReadOnlySpan<byte> answer, bool isForThePen)
    {
        const int StatusBytes = 12; // "HTTP/1.1 503"
        if (answer.StartsWith(isForThePen ? "HTTP/1.1 101 "u8 : "HTTP/1.1 404 "u8))
        {
            if (isForThePen && _kind == MirrorOne)
            {
                Interlocked.Increment(ref _pens);
                return;
            }

            Interlocked.Increment(ref _expected);
            CountThisSecond();
            return;
        }

        var name = answer.IsEmpty
            ? "ClosedWithoutReset"
            : "Answered " + Encoding.ASCII.GetString(answer[..Math.Min(answer.Length, StatusBytes)]);
        _errors.AddOrUpdate(name, 1, (_, count) => count + 1);
    }

    private async Task WorkAsync(int worker, CancellationToken over)
    {
        var buffer = new byte[4096];
        var request = RequestOf(worker);
        while (!over.IsCancellationRequested)
        {
            Interlocked.Increment(ref _tried);
            using var patience = CancellationTokenSource.CreateLinkedTokenSource(over);
            patience.CancelAfter(OneConnection);
            var isConnected = false;
            try
            {
                using var socket = await Http.ConnectAsync(TestNetwork.Pc, _port, patience.Token);
                isConnected = true;
                NoteConnected();
                // Every one of our closes is a reset: nothing is left waiting on either side.
                socket.LingerState = new LingerOption(true, 0);
                if (_kind == "outside-reset")
                    continue;
                if (request is not null)
                    await socket.SendAsync(request, patience.Token);
                // One that stays waits here for as long as it may.
                var count = await socket.ReceiveAsync(buffer, _kind == "outside-stay" ? over : patience.Token);
                NoteAnswer(buffer.AsSpan(0, count), IsForThePen(worker));
            }
            catch (SocketException failure)
            {
                if (failure.SocketErrorCode is SocketError.ConnectionReset or SocketError.Shutdown)
                {
                    Interlocked.Increment(ref _reset);
                    // It was connected, and the PC's reset came before .NET told us so. The judge also asks the PC.
                    if (!isConnected)
                        NoteConnected();
                }

                _errors.AddOrUpdate(failure.SocketErrorCode.ToString(), 1, (_, count) => count + 1);
            }
            catch (OperationCanceledException)
            {
                if (!over.IsCancellationRequested)
                    _errors.AddOrUpdate("TimedOut", 1, (_, count) => count + 1);
            }
        }
    }
}
