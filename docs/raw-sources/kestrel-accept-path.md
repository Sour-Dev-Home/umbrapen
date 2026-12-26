- URL: https://github.com/dotnet/aspnetcore/tree/da0018c2d2c9d66ceb4a1e4427b1e786c1554d1b/src/Servers/Kestrel (tag v10.0.16)
- Read: 2026-12-25
- Licence: MIT (dotnet/aspnetcore); quoted for review
- Commit: da0018c2d2c9d66ceb4a1e4427b1e786c1554d1b

What Kestrel does between Windows' accept and our first line of code. Paths are under `src/Servers/Kestrel/`. The line numbers
were counted by the tool that fetched the files, so take them as "about there" and the quotes as the evidence.

**1. The transport accepts, and starts to read at once.** `Transport.Sockets/src/SocketConnectionListener.cs:59`, `AcceptAsync`:

```csharp
                var acceptSocket = await _listenSocket.AcceptAsync(cancellationToken);
                ...
                return _factory.Create(acceptSocket);
```

`Transport.Sockets/src/SocketConnectionContextFactory.cs:88-104`, `Create` (a public method of a public class):

```csharp
        connection.Start();
        return connection;
```

`Transport.Sockets/src/Internal/SocketConnection.cs`, `Start`: `_receivingTask = DoReceive();`. `DoReceive` waits for data and
then receives into the connection's input pipe, whoever the sender is.

**How much it reads before anyone asks:** `Transport.Sockets/src/SocketTransportOptions.cs:59-69`, `MaxReadBufferSize`: "the
maximum unconsumed incoming bytes the transport will buffer", "Defaults to 1 MiB."
**How many may wait for the accept:** the same file, 51-57, `Backlog`: "The maximum length of the pending connection queue",
"Defaults to 512 pending connections."

**2. The accept loop has no limit of its own.** `Core/src/Internal/ConnectionDispatcher.cs:44-74`:

```csharp
                    var connection = await listener.AcceptAsync();
                    ...
                    ThreadPool.UnsafeQueueUserWorkItem(kestrelConnection, preferLocal: false);
                ...
            catch (Exception ex)
            {
                // REVIEW: If the accept loop ends should this trigger a server shutdown? It will manifest as a hang
                Log.LogCritical(0, ex, "The connection listener failed to accept any new connections.");
            }
```

So **an exception out of `AcceptAsync` ends the loop for good**, and a listener that returns null ends it too.

**3. The connection limit comes before our middleware.** `Core/src/Internal/KestrelServerImpl.cs:201`:
"connectionDelegate = EnforceConnectionLimit(connectionDelegate, Options.Limits.MaxConcurrentConnections, ...": the limit is
wrapped around the delegate that contains the endpoint's own `Use(...)`. `Core/src/Middleware/ConnectionLimitMiddleware.cs:32-54`
takes a place (`TryLockOne`), then calls `await _next(connection)`, and gives the place back in `finally`. Without a place it
disposes the connection, so our middleware never sees it.

**4. Another transport can be put in.** `KestrelServer`'s public constructor takes `IOptions<KestrelServerOptions>`,
`IConnectionListenerFactory` and `ILoggerFactory` (read from the installed 10.0.16 assembly by reflection).
