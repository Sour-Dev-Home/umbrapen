- URL: https://learn.microsoft.com/en-us/dotnet/api/system.net.sockets.socket.remoteendpoint?view=net-10.0 ;
  https://learn.microsoft.com/en-us/dotnet/api/system.net.sockets.socket.nodelay?view=net-10.0 ;
  https://learn.microsoft.com/en-us/dotnet/api/system.net.sockets.socket.lingerstate?view=net-10.0 (all updated 2026-08-13) ;
  https://learn.microsoft.com/en-us/dotnet/api/system.net.sockets.socketerror?view=net-10.0 (updated 2026-05-27) ;
  https://learn.microsoft.com/en-us/windows/win32/api/mswsock/nf-mswsock-acceptex ;
  https://learn.microsoft.com/en-us/windows/win32/api/winsock2/nf-winsock2-accept (both updated 2024-02-22)
- Read: 2026-12-25
- Licence: quoted for review (Microsoft Learn)
- Commit: not recorded; read as web pages

**`RemoteEndPoint`, `NoDelay` and `LingerState` can each throw,** by their "Exceptions" sections: `SocketException`, "An error
occurred when attempting to access the socket", and `ObjectDisposedException`, "The Socket has been closed."

**Reset while it waited.** `accept` and `AcceptEx` both name WSAECONNRESET: "an incoming connection was indicated, but was
subsequently terminated by the remote peer prior to accepting the call." In .NET that is `SocketError.ConnectionReset`, 10054.
`accept` also lists errors of the PC itself, such as WSAEMFILE ("no descriptors available") and WSAENOBUFS ("No buffer space is
available"). `SocketError.ConnectionAborted`, 10053, "was aborted by .NET or the underlying socket provider", isn't on either
page. Whether .NET's accept reports a reset connection with any other code isn't said `[NEEDS VERIFICATION]`.

**A reset by us.** `LingerState` with `Enabled` true and "A zero timeout": "Discards any pending data. For connection-oriented socket
(TCP, for example), Winsock resets the connection." The default "Attempts to send pending data until the default IP protocol
time-out expires."
