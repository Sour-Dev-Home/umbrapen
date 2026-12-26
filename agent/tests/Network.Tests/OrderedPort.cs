using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace Umbrapen.Network.Tests;

/// <summary>A real port on the loopback address that fails or hangs on order, and remembers what Windows reported.</summary>
internal sealed class OrderedPort(IPEndPoint endPoint) : IListeningSocket
{
    private readonly IListeningSocket _real = ListeningSocket.Open(endPoint);
    private int _accepts;

    public EndPoint EndPoint => _real.EndPoint;

    /// <summary>What the next accepts give instead of Windows' connections, one each.</summary>
    public ConcurrentQueue<Func<Task<Socket>>> Instead { get; } = [];

    /// <summary>What closing does instead, or null.</summary>
    public Action? Closing { get; init; }

    /// <summary>Runs at the start of each accept.</summary>
    public Action? OnAccept { get; set; }

    public ConcurrentDictionary<SocketError, int> Errors { get; } = [];

    public int Accepts => Volatile.Read(ref _accepts);

    public bool IsClosed { get; private set; }

    public static Func<Task<Socket>> Fails(SocketError error) =>
        () => Task.FromException<Socket>(new SocketException((int)error));

    public async Task<Socket> AcceptAsync()
    {
        OnAccept?.Invoke();
        Interlocked.Increment(ref _accepts);
        if (Instead.TryDequeue(out var instead))
            return await instead();
        try
        {
            return await _real.AcceptAsync();
        }
        catch (SocketException error)
        {
            Errors.AddOrUpdate(error.SocketErrorCode, 1, (_, count) => count + 1);
            throw;
        }
    }

    /// <summary>The listening socket is gone, and nobody was told.</summary>
    public void Die() => _real.Dispose();

    /// <summary>Really closes, also what a test held up.</summary>
    public void Dispose()
    {
        Closing?.Invoke();
        _real.Dispose();
        IsClosed = true;
    }
}
