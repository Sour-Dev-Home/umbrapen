using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Umbrapen.Core;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Attack;

/// <summary>
/// Everything around the PC's server: one paired iPad, a user who allows every device, and a pen that moves nothing and
/// only notes when each frame came.
/// </summary>
/// <param name="now">Its clock. The real time by default.</param>
internal sealed class PcWorld(Func<long>? now = null)
    : IClock, IDeviceKeys, IPenInput, IPairingPrompt, IDesktop
{
    // Made up, and of no use anywhere else.
    public static readonly byte[] PairedId = [.. Enumerable.Repeat((byte)0xA, 16)];
    public static readonly byte[] PairedKey = [.. Enumerable.Repeat((byte)1, 32)];

    // For the rows about /mirror, on ports of their own: the iPad, another one, one that is removed at the start, and the
    // first one again after it was removed and paired anew.
    public const byte First = 0xB1;
    public const byte Second = 0xB2;
    public const byte Gone = 0xB3;
    public const byte Again = 0xB4;

    private readonly ConcurrentDictionary<string, byte[]> _keys = new() { [Convert.ToHexString(PairedId)] = PairedKey };
    private readonly ConcurrentQueue<(long DueUs, long DelayUs)> _frames = new();
    private long _input;
    private long _tooOld;
    private int _stroke;

    public static (byte[] Id, byte[] Key) KeyOf(byte who) =>
        ([.. Enumerable.Repeat(who, 16)], [.. Enumerable.Repeat(who, 32)]);

    public void Pair(byte who) => TryAdd(KeyOf(who).Id, KeyOf(who).Key, "iPad");

    public void Forget(byte who) => _keys.TryRemove(Convert.ToHexString(KeyOf(who).Id), out _);

    /// <summary>The stroke of the last frame that reached the pen.</summary>
    public int Stroke => Volatile.Read(ref _stroke);

    /// <summary>What the pen reaches: a monitor that doesn't exist, or null while nobody knows.</summary>
    public MirrorScope? Reach
    {
        get => _isReachKnown ? MadeUpPictures.Monitor : null;
        set => _isReachKnown = value is not null;
    }

    private volatile bool _isReachKnown = true;

    public Action<PairingRequest>? OnAsk { get; set; }

    public long NowMicros => now?.Invoke() ?? Note.NowUs;

    /// <summary>The paired iPads, as the window lists them.</summary>
    public IReadOnlyList<PairedDevice> Devices =>
        [.. _keys.Keys.Select(id => new PairedDevice(Convert.FromHexString(id), "iPad", default))];

    public bool IsOpen => true;

    public PenView? View => null;

    public PenRegion Monitor => MadeUpPictures.Monitor.Area;

    public void Follow(PenRegion monitor)
    {
    }

    public long? LastInputUs => null;

    public float? Pressing01 => null;

    public bool IsStrokeOpen => false;

    public long? LastContactUs => null;

    /// <summary>Everything that reached the pen.</summary>
    public long Input => Interlocked.Read(ref _input);

    /// <summary>Frames that the server dropped for their age.</summary>
    public long TooOld => Interlocked.Read(ref _tooOld);

    /// <summary>The frames since the last call.</summary>
    public List<(long DueUs, long DelayUs)> TakeFrames()
    {
        var frames = new List<(long, long)>();
        while (_frames.TryDequeue(out var frame))
            frames.Add(frame);
        return frames;
    }

    public bool TryGetKey(ReadOnlySpan<byte> keyId, [NotNullWhen(true)] out byte[]? key)
    {
        key = _keys.TryGetValue(Convert.ToHexString(keyId), out var known) ? [.. known] : null;
        return key is not null;
    }

    public bool TryAdd(byte[] keyId, byte[] key, string deviceName) =>
        _keys.TryAdd(Convert.ToHexString(keyId), [.. key]);

    public void Handle(Message message, long nowUs, long? ageUs = null, Arrival arrival = default)
    {
        Interlocked.Increment(ref _input);
        if (message is not Message.PenFrame frame)
            return;
        Volatile.Write(ref _stroke, frame.Stroke);
        _frames.Enqueue(((long)frame.SentUs, nowUs - (long)frame.SentUs));
    }

    public void Skip(Message.PenFrame frame) => Interlocked.Increment(ref _tooOld);

    public void Interrupt()
    {
    }

    public void End()
    {
    }

    public void Ask(PairingRequest request) => _ = Task.Run(() => OnAsk?.Invoke(request));

    public void Close(PairingRequest request)
    {
    }
}
