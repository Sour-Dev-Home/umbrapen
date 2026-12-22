namespace Umbrapen.Network;

/// <summary>
/// How much one listener takes on. Only code sets these: nothing is read from files, the environment or the command
/// line. The app uses the defaults; tests change some.
/// </summary>
internal sealed record ListenerLimits
{
    // Safari opens up to 6 connections for a page; the rest is room for reloads and a second device.
    public int MaxConnections { get; init; } = 32;

    public int MaxConnectionsPerAddress { get; init; } = 12; // A page load and its socket, twice over.

    public int MaxWebSockets { get; init; } = 8; // One per device, with room for reconnects.

    public int MaxWebSocketsPerAddress { get; init; } = 4; // A device's socket, and old ones that haven't idled out.

    public int MaxHeaderBytes { get; init; } = 8 * 1024; // A browser sends well under 2 KB to this page.

    public TimeSpan HeadersTimeout { get; init; } = TimeSpan.FromSeconds(5);

    public TimeSpan KeepAliveTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>A WebSocket that completes no message for this long is closed. A client sends at least 1 a second.</summary>
    public TimeSpan IdleTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// A WebSocket on which the server has accepted no sealed packet by then is closed. A handshake takes at most 5 s
    /// (spec-v0 §5); a phone that waits for Allow has already sent one.
    /// </summary>
    public TimeSpan ProofTimeout { get; init; } = TimeSpan.FromSeconds(10);

    // A real pen sends at most about 240 frames a second, plus pings and pongs.
    public int MessagesPerSecond { get; init; } = 400;

    public int MessageBurst { get; init; } = 400; // A second of frames that a Wi-Fi stall held back.

    // Until a sealed packet is accepted, a client sends a handshake every 250 ms and then one packet (spec-v0 §5).
    public int UnprovenPerSecond { get; init; } = 8;

    public int UnprovenBurst { get; init; } = 8;

    // The same for all connections of one address together, so that reconnecting gives nothing back.
    public int UnprovenPerSecondPerAddress { get; init; } = 40;

    public int UnprovenBurstPerAddress { get; init; } = 40;

    // And for everyone together; it takes 25 addresses to use it up. Worst case for senders without a key, measured
    // on the development PC (the explicit test HandshakeCostTests): the costliest refused packet, a wrong secret, holds
    // the server's lock for 20 us (p99 40), so 1000 a second are 2% of it. Captured handshakes that get answered cost
    // 166 us (p99 277), at most 50 a second, another 0.8%. A paired device can cost more: 8 connections at
    // MessagesPerSecond with wrong secrets are about 6%.
    public int UnprovenPerSecondTotal { get; init; } = 1000;

    public int UnprovenBurstTotal { get; init; } = 1000;

    // Every WebSocket frame counts, also the pings and empty fragments that never become a message. A real client
    // sends at most one frame per message, so a sender above this rate for a few seconds is closed.
    public int FramesPerSecond { get; init; } = 500;

    public int FrameBurst { get; init; } = 2000;

    public int QueuedPackets { get; init; } = 64; // The server sends a few a second; a full queue means a dead peer.
}
