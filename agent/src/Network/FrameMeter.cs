using System.Buffers.Binary;
using Microsoft.AspNetCore.Http.Features;
using Umbrapen.Core;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Network;

/// <summary>
/// The stream under one WebSocket, counting the client's frames (RFC 6455 §5.2). .NET's WebSocket handles pings and
/// pongs itself and hands over no frame that it has nothing to say about, so a limit on messages never sees them.
/// Reading fails once the frames come faster than the limit, which ends the connection.
/// </summary>
internal sealed class FrameMeter(Stream inner, IClock clock, ListenerLimits limits) : Stream
{
    // 2 fixed bytes, up to 8 of length and 4 of mask.
    private readonly byte[] _header = new byte[14];
    private TokenBucket _frames = new(limits.FrameBurst, limits.FramesPerSecond, clock.NowMicros);
    private int _headerBytes;
    private ulong _payloadLeft;

    public override bool CanRead => true;

    public override bool CanWrite => true;

    public override bool CanSeek => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var read = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        Count(buffer.Span[..read]);
        return read;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
        inner.WriteAsync(buffer, cancellationToken);

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        inner.WriteAsync(buffer, offset, count, cancellationToken);

    public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

    public override void Flush() => inner.Flush();

    // The WebSocket only uses the asynchronous calls.
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    /// <summary>Follows the frames through bytes that may be cut anywhere.</summary>
    /// <exception cref="IOException">Too many frames.</exception>
    internal void Count(ReadOnlySpan<byte> bytes)
    {
        while (!bytes.IsEmpty)
        {
            if (_payloadLeft > 0)
            {
                var skipped = (int)Math.Min(_payloadLeft, (ulong)bytes.Length);
                bytes = bytes[skipped..];
                _payloadLeft -= (ulong)skipped;
                continue;
            }

            _header[_headerBytes++] = bytes[0];
            bytes = bytes[1..];
            if (_headerBytes < 2 || _headerBytes < HeaderLength())
                continue;
            var nowUs = clock.NowMicros;
            if (!_frames.Has(nowUs))
                throw new IOException("Too many WebSocket frames.");
            _frames.Take();
            _payloadLeft = PayloadLength();
            _headerBytes = 0;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            inner.Dispose();
        base.Dispose(disposing);
    }

    private int HeaderLength()
    {
        var length = _header[1] & 0x7F;
        var extended = length == 126 ? 2 : length == 127 ? 8 : 0;
        var mask = (_header[1] & 0x80) != 0 ? 4 : 0;
        return 2 + extended + mask;
    }

    private ulong PayloadLength() => (_header[1] & 0x7F) switch
    {
        126 => BinaryPrimitives.ReadUInt16BigEndian(_header.AsSpan(2)),
        127 => BinaryPrimitives.ReadUInt64BigEndian(_header.AsSpan(2)),
        var length => (ulong)length,
    };

    /// <summary>Puts the meter under the WebSocket that an upgrade makes.</summary>
    internal sealed class Upgrade(IHttpUpgradeFeature inner, IClock clock, ListenerLimits limits) : IHttpUpgradeFeature
    {
        public bool IsUpgradableRequest => inner.IsUpgradableRequest;

        public async Task<Stream> UpgradeAsync() =>
            new FrameMeter(await inner.UpgradeAsync().ConfigureAwait(false), clock, limits);
    }
}
