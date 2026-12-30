using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Attack;

/// <summary>
/// The flood of a stranger on the iPad's own network who wants every place and gives none back: from each address at least
/// as many connections as one may have, and a new one for each that the PC closes. A third of them open the pen's WebSocket, and
/// half of those send handshakes that nobody can finish. A third say nothing. A third send a request byte by byte. Beside
/// them others connect and reset without a pause.
/// </summary>
internal sealed class Hold : IDisposable
{
    private const int PlacesOfAnAddress = 12; // ListenerLimits.MaxConnectionsPerAddress

    // A single address asks for more than all 32 connections and 8 WebSockets of the PC. So only the limit for each
    // address keeps it from having them.
    private const int WantedByOne = 45;
    private const int Resetters = 4;

    // A connection that was refused at the accept is gone within milliseconds.
    private const long HeldAfterUs = 300_000;
    private const int ByteEveryMs = 200;
    private const int HandshakeEveryMs = 250; // spec-v0 §5
    private const int AgainAfterMs = 10;
    private const int LongestSeconds = 120;

    private static readonly TimeSpan OneConnection = TimeSpan.FromSeconds(3);
    private static readonly byte[] EndlessRequest = Encoding.ASCII.GetBytes("GET /pen HTTP/1.1\r\nX: " + new string('x', 4_000));

    private readonly int _port;
    private readonly CancellationTokenSource _over; // Nothing new is opened or sent from then on.
    private readonly CancellationTokenSource _end; // Whatever is still open is reset.
    private readonly long[] _sinceUs; // For each place that it wants: since when it has it, or 0.
    private readonly bool[] _isSocket;
    private readonly ConcurrentDictionary<string, long> _ends = new();
    private long _connected;
    private long _byResetters; // Of these. Above its 12 places the PC is often the first to reset one.
    private long _asked; // For the pictures.
    private readonly byte[]? _mirrorRequest;

    private readonly bool _isAfterSockets;

    private Hold(int port, int places, int seconds, int stayFor, bool asksForPictures, bool isAfterSockets)
    {
        (_port, _isAfterSockets) = (port, isAfterSockets);
        _mirrorRequest = asksForPictures ? Http.Open("/mirror", port) : null;
        (_sinceUs, _isSocket) = (new long[places], new bool[places]);
        _over = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        _end = new CancellationTokenSource(TimeSpan.FromSeconds(seconds + stayFor));
    }

    /// <param name="kind">For the note, and which of the PC's ports.</param>
    /// <param name="role">The container's.</param>
    /// <param name="seconds">How long it opens new connections.</param>
    /// <param name="stayFor">
    /// How long it then leaves open what it has and says nothing more, like a device that was switched off.
    /// </param>
    public static async Task<Note> RunAsync(string kind, string role, int seconds, int stayFor)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(seconds + stayFor, LongestSeconds);
        TestNetwork.Check(TestNetwork.AtHome(role), TestNetwork.Pc);
        using var hold = new Hold(
            TestNetwork.PortOf(kind),
            kind == "own-one" ? WantedByOne : PlacesOfAnAddress, seconds, stayFor,
            asksForPictures: kind.StartsWith("mirror", StringComparison.Ordinal), isAfterSockets: kind == "mirror-long");
        var fromUs = Note.NowUs;
        var counting = hold.CountAsync();
        await Task.WhenAll(
            Enumerable.Range(0, hold._sinceUs.Length).Select(place => Task.Run(() => hold.HoldAsync(place)))
                .Concat(Enumerable.Range(0, Resetters).Select(_ => Task.Run(hold.ResetAsync))));
        var (atUs, held, sockets) = await counting;
        return new Note
        {
            What = $"hold.{kind}.{role}",
            Numbers =
            {
                ["fromUs"] = fromUs, ["toUs"] = fromUs + (seconds * 1_000_000L), ["connected"] = hold._connected,
                ["perSecond"] = hold._connected / (double)seconds, ["resetsPerSecond"] = hold._byResetters / (double)seconds,
                ["asked"] = hold._asked,
            },
            Errors = new Dictionary<string, long>(hold._ends),
            DueUs = atUs,
            EachSecond = held,
            DelayUs = sockets,
        };
    }

    public void Dispose()
    {
        _over.Dispose();
        _end.Dispose();
    }

    /// <summary>At each whole second of the shared clock: how many it holds, and how many of these are WebSockets.</summary>
    private async Task<(long[] AtUs, long[] Held, long[] Sockets)> CountAsync()
    {
        const long Second = 1_000_000;
        var (at, held, sockets) = (new List<long>(), new List<long>(), new List<long>());
        while (true)
        {
            var nextUs = ((Note.NowUs / Second) + 1) * Second;
            await Task.Delay(TimeSpan.FromMicroseconds(nextUs - Note.NowUs + 1_000));
            if (_over.IsCancellationRequested)
                return ([.. at], [.. held], [.. sockets]);
            at.Add(nextUs);
            var places = Enumerable.Range(0, _sinceUs.Length).Where(IsHeld).ToList();
            held.Add(places.Count);
            sockets.Add(places.Count(place => Volatile.Read(ref _isSocket[place])));
        }
    }

    private bool IsHeld(int place) => Volatile.Read(ref _sinceUs[place]) is > 0 and var since && Note.NowUs - since > HeldAfterUs;

    private async Task ResetAsync()
    {
        while (!_over.IsCancellationRequested)
        {
            using var socket = await TryConnectAsync(isResetter: true);
            socket?.LingerState = new LingerOption(true, 0);
            // Against the port that shows pictures they ask for these too, and don't wait for the answer.
            if (socket is not null && _mirrorRequest is not null)
                AskFor(socket, _mirrorRequest);
        }
    }

    private void AskFor(Socket socket, byte[] request)
    {
        try
        {
            socket.Send(request);
            Interlocked.Increment(ref _asked);
        }
        catch (SocketException)
        {
            // The PC was first to reset it.
        }
    }

    private async Task HoldAsync(int place)
    {
        while (!_over.IsCancellationRequested)
        {
            // One that gets no WebSocket says nothing instead, so that no place stays free.
            // In the long flood every place wants a WebSocket and retakes it at once, so that the 8 stay taken without a gap
            // for the iPad. Elsewhere a third do, and the rest hold a plain connection so that no place stays free.
            if (_isAfterSockets)
            {
                await HoldOneAsync(place, isSocket: true);
            }
            else if (place % 3 != 0 || !await HoldOneAsync(place, isSocket: true))
            {
                await HoldOneAsync(place, isSocket: false);
            }

            await Task.Delay(AgainAfterMs);
        }
    }

    /// <summary>
    /// One connection, until the PC has closed it or the end has come. False when the PC refused the WebSocket.
    /// </summary>
    private async Task<bool> HoldOneAsync(int place, bool isSocket)
    {
        using var socket = await TryConnectAsync();
        if (socket is null)
            return true;
        var buffer = new byte[4096];
        try
        {
            socket.LingerState = new LingerOption(true, 0);
            if (isSocket)
            {
                await socket.SendAsync(Http.OpenPen(_port), _end.Token);
                var count = await socket.ReceiveAsync(buffer, _end.Token);
                if (!Http.IsOpenPen(buffer.AsSpan(0, count)))
                {
                    Count("no WebSocket");
                    return false;
                }

                Volatile.Write(ref _isSocket[place], true);
            }

            Volatile.Write(ref _sinceUs[place], Note.NowUs);
            var closed = WaitForCloseAsync(socket, buffer);
            if (isSocket && place % 2 == 0)
                await SendUntilAsync(closed, HandshakeEveryMs, () => HalfHandshakeAsync(socket));
            else if (place % 3 == 2)
                await SendSlowlyAsync(socket, closed);
            await closed;
        }
        catch (Exception gone) when (gone is SocketException or OperationCanceledException)
        {
            Count(gone is SocketException { SocketErrorCode: var code } ? code.ToString() : "ours");
        }
        finally
        {
            Volatile.Write(ref _sinceUs[place], 0);
            Volatile.Write(ref _isSocket[place], false);
        }

        return true;
    }

    private async Task WaitForCloseAsync(Socket socket, byte[] buffer)
    {
        while (await socket.ReceiveAsync(buffer, _end.Token) > 0)
        {
            // An answer, such as the 408 for a request that takes too long. The end comes after it.
        }

        Count("closed by the PC");
    }

    private async Task SendSlowlyAsync(Socket socket, Task closed)
    {
        var sent = 0;
        await SendUntilAsync(
            closed, ByteEveryMs, async () => await socket.SendAsync(EndlessRequest.AsMemory(sent++, 1), _end.Token));
    }

    private async Task SendUntilAsync(Task closed, int everyMs, Func<Task> send)
    {
        while (!closed.IsCompleted && !_over.IsCancellationRequested)
        {
            await send();
            await Task.WhenAny(closed, Task.Delay(everyMs));
        }
    }

    /// <summary>The first packet of a handshake with a key that the PC doesn't know. Its answer never comes.</summary>
    private async Task HalfHandshakeAsync(Socket socket)
    {
        using var unknown = new TestClient(RandomNumberGenerator.GetBytes(16), RandomNumberGenerator.GetBytes(32));
        await socket.SendAsync(Senders.Framed(unknown.Init), _end.Token);
    }

    private async Task<Socket?> TryConnectAsync(bool isResetter = false)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(_over.Token);
        patience.CancelAfter(OneConnection);
        try
        {
            var socket = await Http.ConnectAsync(TestNetwork.Pc, _port, patience.Token);
            CountConnected(isResetter);
            return socket;
        }
        catch (Exception refused) when (refused is SocketException or OperationCanceledException)
        {
            var code = (refused as SocketException)?.SocketErrorCode;
            Count("connecting: " + (code?.ToString() ?? "too long"));
            // It was connected, and the PC's reset came before .NET told us so.
            if (code is SocketError.ConnectionReset)
                CountConnected(isResetter);
            else
                // A port that is closed answers at once, so without a pause this would only heat the processor.
                await Task.Delay(AgainAfterMs);
            return null;
        }
    }

    private void CountConnected(bool isResetter)
    {
        Interlocked.Increment(ref _connected);
        if (isResetter)
            Interlocked.Increment(ref _byResetters);
    }

    private void Count(string end) => _ends.AddOrUpdate(end, 1, (_, count) => count + 1);
}
