using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Connections;

namespace Umbrapen.Network;

/// <summary>An open port. Tests have one that fails or hangs on order. It decides nothing about who may connect.</summary>
internal interface IListeningSocket : IDisposable
{
    EndPoint EndPoint { get; }

    /// <summary>The next connection. Fails once the port is closed.</summary>
    Task<Socket> AcceptAsync();
}

/// <summary>The real one: the only place in the program that opens a port.</summary>
internal sealed class ListeningSocket : IListeningSocket
{
    private const int Waiting = 512; // As Kestrel's own transport (SocketTransportOptions.Backlog, v10.0.16).

    private readonly Socket _socket;

    private ListeningSocket(Socket socket)
    {
        _socket = socket;
        EndPoint = socket.LocalEndPoint!;
    }

    public EndPoint EndPoint { get; }

    /// <exception cref="AddressInUseException">The port is taken. Kestrel makes an <see cref="IOException"/> of it.</exception>
    public static IListeningSocket Open(IPEndPoint endPoint)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            socket.Bind(endPoint);
            socket.Listen(Waiting);
            return new ListeningSocket(socket);
        }
        catch (SocketException taken) when (taken.SocketErrorCode == SocketError.AddressAlreadyInUse)
        {
            socket.Dispose();
            throw new AddressInUseException(taken.Message, taken);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    public Task<Socket> AcceptAsync() => _socket.AcceptAsync();

    public void Dispose() => _socket.Dispose();
}
