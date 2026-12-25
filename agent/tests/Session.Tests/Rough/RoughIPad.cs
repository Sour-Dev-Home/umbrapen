using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Session.Tests.Rough;

/// <summary>
/// A made-up iPad that connects, connects again and draws, by the client's rules of spec-v0 §4 and §5. Each sample's
/// place says which one it is: x is its number in the stroke and y the stroke's. So <see cref="Drawing"/> can tell what
/// reached the pen.
/// </summary>
internal sealed class RoughIPad : IDisposable
{
    /// <summary>The monitor has a pixel for each number.</summary>
    public const int Numbers = 2_000;

    private const long Ms = RoughAgent.Ms;
    private const long FrameEveryUs = 8 * Ms;
    private const int SamplesInFrame = 2;

    private readonly RoughAgent _agent;
    private readonly MadeUpWifi _wifi;
    private readonly Random _random;
    private readonly byte[] _id;
    private readonly byte[] _key;
    private readonly long _aheadUs;

    private TestClient? _client;
    private MadeUpWifi.Connection? _line;
    private bool _isShaken;
    private bool _isKnown;
    private byte _view;
    private long _startedUs;
    private long _heardUs;
    private long _nextTryUs;

    private long _nextFrameUs;
    private int _stroke;
    private int _length;
    private int _done;
    private int _endsLeft;
    private int _abandoned;

    /// <param name="agent">The PC.</param>
    /// <param name="wifi">The way there.</param>
    /// <param name="random">Makes the strokes.</param>
    /// <param name="id">The iPad's key id.</param>
    /// <param name="aheadUs">How far its clock is ahead of the PC's.</param>
    public RoughIPad(RoughAgent agent, MadeUpWifi wifi, Random random, byte[] id, long aheadUs)
    {
        (_agent, _wifi, _random, _id, _key, _aheadUs) = (agent, wifi, random, id, new byte[32], aheadUs);
        agent.Pair(id, _key);
        Drawing = new Drawing(agent);
        agent.Paper.Drawn = Drawing.See;
    }

    public Drawing Drawing { get; }

    /// <summary>Whether the pencil begins new strokes. One under way is finished.</summary>
    public bool Draws { get; set; } = true;

    /// <summary>
    /// Whether it may draw: the PC answered. When the message of the view was lost, frames name none, and the PC tells it
    /// again (spec-v0 §5, "The view").
    /// </summary>
    public bool IsReady => _isKnown;

    public bool IsStrokeUnderWay => _done < _length || _endsLeft > 0;

    /// <summary>Whether the pencil stays away for at least this long.</summary>
    public bool RestsFor(long us) => !IsStrokeUnderWay && _nextFrameUs - _agent.NowMicros > us;

    public int Connections { get; private set; }

    public ulong NowUs => (ulong)(_agent.NowMicros + _aheadUs);

    /// <summary>What it does now. Called every few milliseconds.</summary>
    public void Step()
    {
        var nowUs = _agent.NowMicros;
        if (_client is null || (!_isShaken && nowUs - _startedUs > 5_000 * Ms)
            || (_isShaken && nowUs - _heardUs > 3_000 * Ms))
        {
            StartAgain();
        }

        if (nowUs >= _nextTryUs && !_isKnown)
        {
            _nextTryUs = nowUs + (250 * Ms);
            if (_isShaken)
                Send(seq => new Message.Hello(seq, 0, 0, ClientKind.Web, 0, 800, 800));
            else
                _line!.SendToAgent(_client!.Init);
        }

        if (nowUs >= _nextFrameUs)
            Draw(nowUs);
    }

    /// <summary>The connection is lost without a word, and a new one begins.</summary>
    public void StartAgain()
    {
        _client?.Dispose();
        var client = _client = new TestClient(_id, _key);
        _line = _wifi.Open(datagram =>
        {
            if (client == _client)
                Hear(datagram);
        });
        (_isShaken, _isKnown, _view, _startedUs, _nextTryUs) = (false, false, 0, _agent.NowMicros, 0);
        Connections++;
    }

    public void Send(Func<uint, Message> create)
    {
        if (_isShaken)
            _line!.SendToAgent(_client!.Seal(create));
    }

    public void Dispose() => _client?.Dispose();

    private void Hear(byte[] datagram)
    {
        if (datagram[0] == (byte)PacketKind.HandshakeReply)
        {
            if (_isShaken)
                return;
            _client!.Finish(datagram);
            (_isShaken, _heardUs, _nextTryUs) = (true, _agent.NowMicros, 0);
            return;
        }

        if (_client!.Open(datagram) is not { } message)
            return;
        _heardUs = _agent.NowMicros;
        switch (message)
        {
            case Message.Ping ping:
                Send(seq => new Message.Pong(seq, ping.SentUs, NowUs, NowUs));
                break;
            case Message.HelloAck:
                // A stroke begun before a new session doesn't go on in it (the page's frameBuilder.ts, abandon).
                if (!_isKnown)
                    _abandoned = _stroke;
                _isKnown = true;
                break;
            case Message.ShownView shown:
                _view = shown.Number;
                break;
            case Message.Bye:
                // Tries again after the time that a silent PC would get.
                (_isKnown, _view) = (false, 0);
                _heardUs = _agent.NowMicros - (2_000 * Ms);
                break;
        }
    }

    private void Draw(long nowUs)
    {
        if (_done >= _length && _endsLeft == 0)
        {
            if (!Draws)
                return;
            _length = _random.Next(5, 100) * SamplesInFrame;
            (_stroke, _done, _endsLeft) = (_stroke + 1, 0, 3);
            Drawing.Begin(_stroke, _length);
        }

        _nextFrameUs = nowUs + FrameEveryUs;
        if (_done < _length)
        {
            var samples = new PenSample[SamplesInFrame];
            for (var i = 0; i < SamplesInFrame; i++, _done++)
            {
                samples[i] = Sample(_done == 0 ? PenPhase.Down : PenPhase.Move, _done);
                Drawing.Sampled(_done, nowUs);
            }

            SendFrame(samples);
            return;
        }

        SendFrame([Sample(PenPhase.Up, _length - 1)]);
        if (--_endsLeft == 0)
            _nextFrameUs = nowUs + (_random.Next(20, 500) * Ms);
    }

    private PenSample Sample(PenPhase phase, int number) => new(
        NowUs, (number + 0.5f) / Numbers, ((_stroke % Numbers) + 0.5f) / Numbers, phase == PenPhase.Up ? 0 : 0.5f,
        float.NaN, float.NaN, float.NaN, phase, default, 0);

    private void SendFrame(PenSample[] samples)
    {
        if (IsReady && _stroke != _abandoned)
            Send(seq => new Message.PenFrame(seq, (ushort)_stroke, NowUs, samples, default, _view));
    }
}

/// <summary>What the pen drew of the strokes of a <see cref="RoughIPad"/>, and the rules that it must keep.</summary>
internal sealed class Drawing(RoughAgent agent)
{
    private const long Ms = RoughAgent.Ms;

    // The watchdog's 100 ms, and the 10 ms between two of its looks (spec-v0 §4 rule 4).
    private const long LongestStillUs = 110 * Ms;

    // 250 ms, and as much again when the way there and the way back differ (spec-v0 §5, age limit).
    private const long OldestUs = 500 * Ms;

    // The newest strokes, by their number: samples of the ones before can still be on their way.
    private readonly Stroke[] _strokes = [.. Enumerable.Range(0, 16).Select(_ => new Stroke())];
    private int _newest;
    private (int Stroke, int Number)? _last;
    private bool _awaitsDown;
    private int _lastOver;
    private bool _wasDown;

    /// <summary>The first rule that was broken, or null.</summary>
    public string? Mistake { get; private set; }

    public int StrokesBegun => _newest;

    /// <summary>Samples of the newest stroke that the pen drew.</summary>
    public int DrawnOfNewest => At(_newest).Drawn;

    public int NewestLength => At(_newest).Length;

    /// <summary>Samples that the pen drew, of all strokes.</summary>
    public long Drawn { get; private set; }

    /// <summary>Strokes that were drawn from the first sample to the last.</summary>
    public int Whole { get; private set; }

    /// <summary>How often the pen came up in the middle of a stroke.</summary>
    public int Gaps { get; private set; }

    public void Begin(int stroke, int length)
    {
        _newest = stroke;
        var begun = At(stroke);
        (begun.Length, begun.Drawn) = (length, 0);
        Array.Clear(begun.SampledUs);
    }

    public void Sampled(int number, long nowUs) => At(_newest).SampledUs[number] = nowUs;

    /// <summary>The PC took the pen away: from now on only a stroke's first sample may touch.</summary>
    public void Interrupted() => _awaitsDown = true;

    /// <summary>
    /// The PC ended the session: no stroke begun until now goes on in the next one. A later one may be drawn from its
    /// second sample, when its first was lost on the way (spec-v0 §4 rule 4).
    /// </summary>
    public void SessionEnded() => _lastOver = _newest;

    /// <summary>Called all the time, also when nothing arrives.</summary>
    public void Look()
    {
        if (_wasDown && !agent.Paper.Touches && _last is { } last && last.Number < At(last.Stroke).Length - 1)
            Gaps++;
        _wasDown = agent.Paper.Touches;
        if (agent.Paper.Touches && agent.NowMicros - agent.Paper.LastUs > LongestStillUs)
            Mistake ??= $"The pen stayed down for {(agent.NowMicros - agent.Paper.LastUs) / Ms} ms without a frame";
    }

    /// <summary>Told of each state of the pen before it holds.</summary>
    public void See(PenState state, long nowUs)
    {
        if (state.Contact != PenContact.Contact)
            return;
        var (stroke, number) = (InRow(state.Y), state.X);
        if (agent.Paper.Touches && _last is { } last)
        {
            if (last.Stroke != stroke || number < last.Number)
                Mistake ??= $"A line from {last} to {(stroke, number)}";
            if (nowUs - agent.Paper.LastUs > LongestStillUs)
                Mistake ??= $"A line over a gap of {(nowUs - agent.Paper.LastUs) / Ms} ms";
        }

        if (_last is { } before && stroke < before.Stroke)
            Mistake ??= $"Stroke {stroke} after {before.Stroke}";
        if (_awaitsDown && number != 0)
            Mistake ??= $"Stroke {stroke} went on at {number} after the pen was taken away";
        if (stroke <= _lastOver)
            Mistake ??= $"Stroke {stroke} went on at {number} in a new session";
        _awaitsDown = false;
        _last = (stroke, number);
        var sampledUs = _newest - stroke < _strokes.Length ? At(stroke).SampledUs[number] : 0;
        if (sampledUs == 0)
        {
            Mistake ??= $"Sample {number} of stroke {stroke}, which nobody drew lately";
            return;
        }

        if (nowUs - sampledUs > OldestUs)
            Mistake ??= $"Sample {number} of stroke {stroke} is {(nowUs - sampledUs) / Ms} ms old";
        Drawn++;
        if (++At(stroke).Drawn == At(stroke).Length)
            Whole++;
    }

    // The newest stroke with this row. Strokes are far fewer on their way than there are rows.
    private int InRow(int row) =>
        _newest - ((((_newest - row) % RoughIPad.Numbers) + RoughIPad.Numbers) % RoughIPad.Numbers);

    private Stroke At(int stroke) => _strokes[stroke % _strokes.Length];

    private sealed class Stroke
    {
        public int Length { get; set; }

        public int Drawn { get; set; }

        public long[] SampledUs { get; } = new long[RoughIPad.Numbers];
    }
}
