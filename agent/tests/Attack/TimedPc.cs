using Umbrapen.App;

namespace Umbrapen.Attack;

/// <summary>
/// An Umbrapen of its own whose 10 minutes pass in half a minute, to see that the port closes when they are over. Its
/// clock goes on by 0.8 s before each tick and each look. So no gap between two ticks is ever long enough to be taken for
/// a sleep, which would close the port for another reason.
/// </summary>
internal sealed class TimedPc : IDisposable
{
    private const long StepUs = 800_000;
    private const int StepMs = 40;
    private const long GoOnForUs = 700_000_000; // Well past the 10 minutes, should the port stay open.

    private readonly MadeUpPc _pc;
    private long _nowUs = Note.NowUs;
    private int _isStarted;
    private long _openedUs; // On this clock
    private long _elapsedUs;
    private long _closedAtUs; // On everybody's

    public TimedPc() => _pc = new MadeUpPc(TestNetwork.TimedPort, new PcWorld(() => Volatile.Read(ref _nowUs)));

    /// <summary>Clicks on "Connect iPad" and lets the time pass.</summary>
    public void Start()
    {
        if (Interlocked.Exchange(ref _isStarted, 1) == 0)
            new Thread(Run) { IsBackground = true, Name = "timed" }.Start();
    }

    public Note Result(string name) => new()
    {
        What = name,
        Numbers =
        {
            ["elapsedSeconds"] = Volatile.Read(ref _elapsedUs) / 1e6,
            ["isOpen"] = _pc.IsOpen ? 1 : 0,
            ["closedAtUs"] = Volatile.Read(ref _closedAtUs),
            ["isTimeOver"] = _pc.LastEnd == WaitEnd.TimeOver ? 1 : 0,
        },
    };

    public void Dispose() => _pc.Dispose();

    private void Run()
    {
        _pc.Step();
        _pc.Click();
        _openedUs = _pc.IsOpen ? _nowUs : 0;
        while (_elapsedUs < GoOnForUs && _closedAtUs == 0)
        {
            Thread.Sleep(StepMs);
            Volatile.Write(ref _nowUs, _nowUs + StepUs);
            _pc.Step();
            if (_openedUs == 0)
            {
                _openedUs = _pc.IsOpen ? _nowUs : 0;
                continue;
            }

            Volatile.Write(ref _elapsedUs, _nowUs - _openedUs);
            if (!_pc.IsOpen)
                Volatile.Write(ref _closedAtUs, Note.NowUs);
        }
    }
}
