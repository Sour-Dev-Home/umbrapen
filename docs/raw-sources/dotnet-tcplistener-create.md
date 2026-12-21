- URL: https://github.com/dotnet/runtime/blob/d099f075e45d2aa6007a22b71b45a08758559f80/src/libraries/System.Net.Sockets/src/System/Net/Sockets/TCPListener.cs#L243-L261 (linked from https://learn.microsoft.com/en-us/dotnet/api/system.net.sockets.tcplistener.create)
- Read: 2026-12-21
- Licence: MIT (dotnet/runtime); quoted for review
- Commit: d099f075e45d2aa6007a22b71b45a08758559f80

The Learn page says only: "Creates a new TcpListener instance to listen on the specified port." Source:

```csharp
            TcpListener listener;
            if (Socket.OSSupportsIPv6)
            {
                // If OS supports IPv6 use dual mode so both address families work.
                listener = new TcpListener(IPAddress.IPv6Any, port);
                listener.Server.DualMode = true;
            }
            else
            {
                // If not, fall-back to old IPv4.
                listener = new TcpListener(IPAddress.Any, port);
            }
```
