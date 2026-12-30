using Umbrapen.Session.Sessions;

namespace Umbrapen.Attack;

/// <summary>
/// An Umbrapen of its own that shows its pictures to an iPad which is then left alone. Its clock is as fast as that of
/// <see cref="TimedPc"/>, but only once the pictures run, because a real iPad connects and answers in real time.
/// </summary>
internal sealed class TimedMirrorPc : IDisposable
{
    private const long StepUs = 800_000;
    private const int StepMs = 25;
    private const long WaitsForUs = 2_000_000; // In real time.
    private const long GoOnForUs = 2_400_000_000; // Well past twice 10 minutes, and 10 more before them.
    private const long AfterItsEndUs = 200_000_000;

    private readonly MadeUpPc _pc;
    private readonly List<(long AtUs, MirrorState State, long Made)> _states = [];
    private long _nowUs = Note.NowUs;
    private int _isStarted;
    private long _yesUs;
    private long _madeInTheDark;

    public TimedMirrorPc() => _pc = new MadeUpPc(
        TestNetwork.MirrorTimedPort, new PcWorld(() => Volatile.Read(ref _nowUs)), mirrors: true);

    public void Start()
    {
        if (Interlocked.Exchange(ref _isStarted, 1) == 0)
            new Thread(Run) { IsBackground = true, Name = "timed mirroring" }.Start();
    }

    /// <summary>
    /// <see cref="Note.DueUs"/> is when each state began, on this clock and since the yes, <see cref="Note.EachSecond"/>
    /// which one, and <see cref="Note.DelayUs"/> how many pictures had been made by then.
    /// </summary>
    public Note Result(string name)
    {
        lock (_states)
        {
            return new Note
            {
                What = name,
                Numbers =
                {
                    ["elapsedSeconds"] = _yesUs == 0 ? 0 : (Volatile.Read(ref _nowUs) - _yesUs) / 1e6,
                    ["made"] = _pc.Made, ["madeInTheDark"] = _madeInTheDark,
                },
                DueUs = [.. _states.Select(one => one.AtUs - _yesUs)],
                EachSecond = [.. _states.Select(one => (long)one.State)],
                DelayUs = [.. _states.Select(one => one.Made)],
            };
        }
    }

    public void Dispose() => _pc.Dispose();

    private void Run()
    {
        _pc.World.Pair(PcWorld.First);
        StepBy(0);
        _pc.Click();
        while (!_pc.Server.IsMirroringAgreed || _pc.Made < 10)
        {
            Follow();
            if (_yesUs == 0 && _pc.Server.Status.ConnectedKeyId is not null && _pc.Show(TimeSpan.FromMilliseconds(5)))
                _yesUs = _nowUs;
        }

        while (_nowUs - _yesUs < GoOnForUs && _pc.Server.MirrorState != MirrorState.None)
            StepBy(StepUs);
        for (var untilUs = _nowUs + AfterItsEndUs; _nowUs < untilUs;)
            StepBy(StepUs);
        // Then in real time again, for whoever still asks.
        while (true)
            Follow();
    }

    /// <summary>As fast as real time.</summary>
    private void Follow()
    {
        var beforeUs = Note.NowUs;
        Thread.Sleep(StepMs);
        Go(Note.NowUs - beforeUs);
    }

    /// <summary>
    /// Fast, but no faster than the iPad answers: the 3 s that it has for an answer are a tenth of a second here, and a
    /// container that stands still for so long would end everything.
    /// </summary>
    private void StepBy(long us)
    {
        Thread.Sleep(StepMs);
        for (var untilUs = Note.NowUs + WaitsForUs; Note.NowUs < untilUs && IsWaiting(); Thread.Sleep(1))
        {
        }

        Go(us);
    }

    /// <summary>Whether two packets wait for an answer. Asked for a far time, so that only this holds one back.</summary>
    private bool IsWaiting() =>
        _pc.Server.CurrentMirroring is { IsConnected: true } mirroring && !mirroring.PausedDue(long.MaxValue / 2);

    private void Go(long us)
    {
        Volatile.Write(ref _nowUs, _nowUs + us);
        _pc.Step();
        if (_yesUs == 0)
            return;
        var state = _pc.Server.MirrorState;
        lock (_states)
        {
            if (_states.Count == 0 || _states[^1].State != state)
                _states.Add((_nowUs, state, _pc.Made));
            // One that was being made when the state began may still be finished.
            else if (state is not (MirrorState.Running or MirrorState.Away))
                _madeInTheDark = Math.Max(_madeInTheDark, _pc.Made - _states[^1].Made - 1);
        }
    }
}
