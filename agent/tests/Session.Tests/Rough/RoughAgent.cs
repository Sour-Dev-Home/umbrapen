using System.Diagnostics.CodeAnalysis;
using Umbrapen.Core;
using Umbrapen.Core.Delay;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Session.Tests.Rough;

/// <summary>
/// The agent from its packets to its pen, with the real parts between them, on a clock that only the test moves. Unlike
/// <see cref="World"/> it may be used by many threads and remembers only a fixed amount.
/// </summary>
internal sealed class RoughAgent : IClock, IDeviceKeys, IPairingPrompt, IDesktop, IDisposable
{
    public const long Ms = 1_000;
    public const long Second = 1_000 * Ms;

    private readonly Lock _storing = new();
    private readonly Dictionary<UInt128, byte[]> _keys = [];
    private long _nowUs = 1_000_000 * Ms;
    private long _nextPenTickUs;
    private long _nextServerTickUs;
    private volatile bool _isOpen = true;
    private volatile PairingRequest? _question;

    /// <param name="region">The monitor that the pen has.</param>
    public RoughAgent(PenRegion region)
    {
        Paper = new Paper(this, region);
        Pen = new PenInput(Paper, region, this, Delay, this);
        Taps = new TapKeys(Keyboard, this);
        Server = new SessionServer(this, Pen, this, this, this, Delay, Taps);
    }

    public Paper Paper { get; }

    public DelayStats Delay { get; } = new();

    public CountingKeyboard Keyboard { get; } = new();

    public TapKeys Taps { get; }

    public PenInput Pen { get; }

    public SessionServer Server { get; }

    public long NowMicros => Interlocked.Read(ref _nowUs);

    public bool IsOpen { get => _isOpen; set => _isOpen = value; }

    /// <summary>The question "Allow this device?", when it is open.</summary>
    public PairingRequest? Question => _question;

    /// <summary>How many devices finished their pairing.</summary>
    public int Added { get; private set; }

    /// <summary>Time passes, with the pen's tick every 10 ms and the server's every 100 ms.</summary>
    public void Pass(long us)
    {
        for (var left = us; left > 0; left -= 10 * Ms)
        {
            var nowUs = Advance(Math.Min(left, 10 * Ms));
            Pen.Tick();
            if (nowUs < _nextServerTickUs)
                continue;
            _nextServerTickUs = nowUs + (100 * Ms);
            Server.Tick();
        }
    }

    /// <summary>A short time passes, less than between two ticks, which come when they are due.</summary>
    public void Step(long us)
    {
        var nowUs = Advance(us);
        if (nowUs >= _nextPenTickUs)
        {
            _nextPenTickUs = nowUs + (10 * Ms);
            Pen.Tick();
        }

        if (nowUs >= _nextServerTickUs)
        {
            _nextServerTickUs = nowUs + (100 * Ms);
            Server.Tick();
        }
    }

    /// <summary>The clock alone goes on.</summary>
    public long Advance(long us) => Interlocked.Add(ref _nowUs, us);

    public void Pair(byte[] keyId, byte[] key)
    {
        lock (_storing)
            _keys[Number(keyId)] = [.. key];
    }

    public void Forget(byte[] keyId)
    {
        lock (_storing)
            _keys.Remove(Number(keyId));
    }

    public bool TryGetKey(ReadOnlySpan<byte> keyId, [NotNullWhen(true)] out byte[]? key)
    {
        lock (_storing)
        {
            key = _keys.TryGetValue(Number(keyId), out var stored) ? [.. stored] : null;
            return key is not null;
        }
    }

    public bool TryAdd(byte[] keyId, byte[] key, string deviceName)
    {
        // Forgotten again, so that many pairings don't fill this memory.
        Added++;
        return true;
    }

    public void Ask(PairingRequest request)
    {
        Assert.Null(_question);
        _question = request;
    }

    public void Close(PairingRequest request)
    {
        Assert.Same(_question, request);
        _question = null;
    }

    public void Dispose() => Server.Dispose();

    private static UInt128 Number(ReadOnlySpan<byte> keyId) => BitConverter.ToUInt128(keyId);
}

/// <summary>What the pen draws on: it checks each state, and remembers only the last.</summary>
internal sealed class Paper(IClock clock, PenRegion region) : IPenSink
{
    private int _inside;
    private long _calls;

    /// <summary>Told of each state before it becomes the last one, with the time.</summary>
    public Action<PenState, long>? Drawn { get; set; }

    public PenState Last { get; private set; }

    /// <summary>Whether a call takes a little, as with Windows, so that a second one at once is likely to be seen.</summary>
    public bool TakesTime { get; set; }

    /// <summary>When the pen was last moved, raised or lifted.</summary>
    public long LastUs { get; private set; }

    public long Contacts { get; private set; }

    public long Calls => Interlocked.Read(ref _calls);

    /// <summary>The first thing that no pen may be told, or null.</summary>
    public string? Mistake { get; private set; }

    public bool Touches => Last.Contact == PenContact.Contact;

    public bool Apply(in PenState state)
    {
        Enter();
        if (region.Limit(state.X, state.Y) != (state.X, state.Y) || state.Pressure > PenState.MaxPressure
            || Math.Abs(state.TiltXDeg) > PenState.MaxTiltDeg || Math.Abs(state.TiltYDeg) > PenState.MaxTiltDeg)
        {
            Mistake ??= $"Out of range: {state}";
        }

        if (state.Contact == PenContact.Contact)
            Contacts++;
        Become(state);
        return true;
    }

    public bool Lift()
    {
        Enter();
        Become(default);
        return true;
    }

    public void Follow(PenRegion monitor) => throw new NotSupportedException("No monitor changes here.");

    public void Dispose()
    {
    }

    private void Enter()
    {
        Interlocked.Increment(ref _calls);
        if (Interlocked.Exchange(ref _inside, 1) != 0)
            Mistake ??= "Two calls to the pen at once";
        if (TakesTime)
            Thread.SpinWait(2_000);
    }

    private void Become(in PenState state)
    {
        var nowUs = clock.NowMicros;
        Drawn?.Invoke(state, nowUs);
        (Last, LastUs) = (state, nowUs);
        Volatile.Write(ref _inside, 0);
    }
}
