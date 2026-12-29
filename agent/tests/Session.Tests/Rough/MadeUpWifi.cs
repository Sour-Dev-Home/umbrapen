using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Rough;

/// <summary>How bad a made-up network is. Times are in milliseconds.</summary>
/// <param name="Delay">The least time on the way, in each direction.</param>
/// <param name="Jitter">How much more it can be.</param>
/// <param name="LossPercent">Packets that are lost. A stream sends them again, and all that follow wait.</param>
/// <param name="IsStream">Whether everything arrives once and in order, as in a WebSocket.</param>
/// <param name="StallEvery">About how often nothing gets through for a while, or 0 for never.</param>
/// <param name="LongestStall">How long that is at most.</param>
internal sealed record Weather(
    int Delay, int Jitter, int LossPercent = 0, bool IsStream = true, int StallEvery = 0, int LongestStall = 0);

/// <summary>Carries packets between a made-up iPad and the agent, late and not always, by the agent's clock.</summary>
internal sealed class MadeUpWifi(RoughAgent agent, Random random)
{
    private const long Ms = RoughAgent.Ms;

    private readonly PriorityQueue<Action, (long DueUs, long Order)> _onTheirWay = new();
    private long _order;
    private long _nextStallUs;
    private long _stalledUntilUs;

    public required Weather Weather { get; set; }

    /// <summary>A new connection. What an older one still carries arrives all the same.</summary>
    public Connection Open(Action<byte[]> toIPad) => new(this, toIPad);

    /// <summary>Hands over what has arrived by now.</summary>
    public void Deliver()
    {
        var nowUs = agent.NowMicros;
        if (Weather.StallEvery > 0 && nowUs >= _nextStallUs)
        {
            _stalledUntilUs = nowUs + (random.Next(Weather.LongestStall) * Ms);
            _nextStallUs = _stalledUntilUs + (random.Next(1, 2 * Weather.StallEvery) * Ms);
        }

        if (nowUs < _stalledUntilUs)
            return;
        while (_onTheirWay.TryPeek(out var deliver, out var at) && at.DueUs <= nowUs)
        {
            _onTheirWay.Dequeue();
            deliver();
        }
    }

    private void Carry(Action deliver, ref long lastUs)
    {
        var dueUs = agent.NowMicros + ((Weather.Delay + random.Next(Weather.Jitter + 1)) * Ms);
        if (random.Next(100) < Weather.LossPercent)
        {
            if (!Weather.IsStream)
                return;
            dueUs += random.Next(200, 500) * Ms;
        }

        if (Weather.IsStream)
            lastUs = dueUs = Math.Max(dueUs, lastUs);
        else if (random.Next(20) == 0)
            _onTheirWay.Enqueue(deliver, (dueUs + (random.Next(40) * Ms), _order++));
        _onTheirWay.Enqueue(deliver, (dueUs, _order++));
    }

    public sealed class Connection(MadeUpWifi wifi, Action<byte[]> toIPad) : IPeer
    {
        private long _lastUpUs;
        private long _lastDownUs;

        public bool MayBeginSession => true;

        /// <summary>From the agent.</summary>
        public void Send(byte[] datagram) => wifi.Carry(() => toIPad(datagram), ref _lastDownUs);

        public void SendToAgent(byte[] datagram) => wifi.CarryUp(datagram, this, ref _lastUpUs);
    }

    private void CarryUp(byte[] datagram, Connection from, ref long lastUs) =>
        Carry(() => agent.Server.Receive(datagram, from), ref lastUs);
}
