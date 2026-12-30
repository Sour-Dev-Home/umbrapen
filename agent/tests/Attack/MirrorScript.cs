using Umbrapen.Session.Sessions;

namespace Umbrapen.Attack;

/// <summary>
/// The PC's part in <see cref="MirrorCycles"/>: waits for the iPad of each cycle, says yes, lets the pictures run for a
/// moment and ends them. Beside it a thread notes from when to when an offer waited or was taken. Those who ask for
/// <c>/mirror</c> aren't told: the judge compares the times.
/// </summary>
internal sealed class MirrorScript(MadeUpPc pc, string name)
{
    private const int LookEveryMs = 1;
    private const int ComesWithinMs = 25_000;
    private const int IsOverWithinMs = 20_000;
    private const int NothingOfferedMs = 600;
    private const int PicturesRunMs = 800;
    private const int LastPictureMs = 100; // ADR 0016: nothing is made later than that after an end.
    private const int AfterMs = 800;

    private static readonly TimeSpan AskWithin = TimeSpan.FromSeconds(4);

    private readonly string[] _cycles = MirrorCycles.Of(name);
    private readonly List<(long FromUs, long ToUs, long Code)> _seen = [];
    private readonly List<(long AtUs, long TookUs, long Cycle)> _ends = [];
    private readonly List<(long Cycle, long Before, long Later)> _made = [];
    private volatile int _cycle;
    private volatile bool _isAsking;
    private volatile bool _isOver;
    private int _failed = -1;
    private int _questions;
    private int _isStarted;

    /// <summary>Starts it once, on two threads of its own.</summary>
    public void Start()
    {
        if (Interlocked.Exchange(ref _isStarted, 1) != 0)
            return;
        new Thread(Watch) { IsBackground = true, Name = name + " watch" }.Start();
        new Thread(Run) { IsBackground = true, Name = name }.Start();
    }

    /// <summary>Everything it saw.</summary>
    public Note[] Notes() => [States(), Ends(), Made()];

    /// <summary>
    /// <see cref="Note.DueUs"/> is when each state began, <see cref="Note.DelayUs"/> how long it lasted for certain, and
    /// <see cref="Note.EachSecond"/> which one, as <see cref="MirrorCycles.Code"/>.
    /// </summary>
    private Note States()
    {
        lock (_seen)
        {
            return new Note
            {
                What = $"pc.{name}.states",
                Numbers = { ["failed"] = _failed, ["isOver"] = _isOver ? 1 : 0, ["questions"] = _questions },
                DueUs = [.. _seen.Select(one => one.FromUs)],
                DelayUs = [.. _seen.Select(one => one.ToUs - one.FromUs)],
                EachSecond = [.. _seen.Select(one => one.Code)],
            };
        }
    }

    /// <summary>When the PC made each of its ends, how long that call took, and in which cycle.</summary>
    private Note Ends()
    {
        lock (_seen)
        {
            return new Note
            {
                What = $"pc.{name}.ends",
                DueUs = [.. _ends.Select(one => one.AtUs)],
                DelayUs = [.. _ends.Select(one => one.TookUs)],
                EachSecond = [.. _ends.Select(one => one.Cycle)],
            };
        }
    }

    /// <summary>
    /// By the source's own count, for each cycle in <see cref="Note.DueUs"/>: <see cref="Note.EachSecond"/> is how many
    /// pictures it made until the end, and <see cref="Note.DelayUs"/> how many later than 100 ms after it.
    /// </summary>
    private Note Made()
    {
        lock (_seen)
        {
            return new Note
            {
                What = $"pc.{name}.made",
                DueUs = [.. _made.Select(one => one.Cycle)],
                EachSecond = [.. _made.Select(one => one.Before)],
                DelayUs = [.. _made.Select(one => one.Later)],
            };
        }
    }

    private void Run()
    {
        try
        {
            if (name == "mirror-path")
                RemoveOne();
            for (var i = 0; i < _cycles.Length; i++)
            {
                if (!RunOne(i, _cycles[i]))
                {
                    _failed = i;
                    break;
                }
            }
        }
        catch (Exception failure)
        {
            pc.Problems.Enqueue($"{name}: {failure.GetType().Name}");
            _failed = _cycle;
        }

        _isOver = true;
    }

    /// <summary>An iPad that was connected is removed, and only then the others are paired.</summary>
    private void RemoveOne()
    {
        pc.World.Pair(PcWorld.Gone);
        Until(() => IsConnected(PcWorld.Gone), ComesWithinMs);
        pc.Remove(PcWorld.Gone);
        pc.World.Pair(PcWorld.First);
        pc.World.Pair(PcWorld.Second);
    }

    private bool RunOne(int i, string cycle)
    {
        var who = name == "mirror-attacked" ? PcWorld.Again : PcWorld.First;
        pc.World.Pair(who);
        if (!Until(() => IsConnected(who) && pc.World.Stroke == MirrorCycles.FirstStroke + i, ComesWithinMs))
            return false;
        _cycle = i;
        if (!name.EndsWith("own", StringComparison.Ordinal))
            Thread.Sleep(NothingOfferedMs);
        var (atStart, inTime) = (pc.Made, -1L);
        _isAsking = true;
        var isOffered = pc.Show(AskWithin);
        _isAsking = false;
        if (!isOffered)
            return false;
        if (MirrorCycles.IsOfThePc(cycle))
        {
            if (!Until(() => pc.Server.CurrentMirroring is { IsConnected: true }, IsOverWithinMs))
                return false;
            Thread.Sleep(PicturesRunMs);
            var atUs = Note.NowUs;
            End(cycle);
            lock (_seen)
                _ends.Add((atUs, Note.NowUs - atUs, i));
            // Not only once the server says that it is over: a source that goes on until then is what is looked for.
            Thread.Sleep(LastPictureMs);
            inTime = pc.Made;
        }

        if (!Until(() => !pc.Server.IsMirroring, IsOverWithinMs))
            return false;
        if (inTime < 0)
        {
            Thread.Sleep(LastPictureMs);
            inTime = pc.Made;
        }

        Thread.Sleep(AfterMs);
        lock (_seen)
            _made.Add((i, inTime - atStart, pc.Made - inTime));
        Recover(cycle);
        return true;
    }

    private void End(string cycle)
    {
        switch (cycle)
        {
            case MirrorCycles.Stop:
                pc.Server.StopPictures();
                break;
            case MirrorCycles.Pause:
                pc.Pause();
                break;
            case MirrorCycles.Lock:
                pc.Server.SessionChanged();
                break;
            case MirrorCycles.Sleep:
                pc.Server.Suspending();
                break;
            case MirrorCycles.NewCode:
                _ = pc.ShowCode();
                break;
            case MirrorCycles.OtherMonitor:
                pc.World.Reach = null;
                pc.Server.ScreenChanged();
                break;
            case MirrorCycles.Removed:
                pc.Remove(PcWorld.First);
                break;
            default:
                throw new ArgumentException("Not an end of the PC's.", nameof(cycle));
        }
    }

    private void Recover(string cycle)
    {
        if (cycle == MirrorCycles.Pause)
        {
            // Long enough for the look that closes the port, and for tries that find it closed.
            Thread.Sleep(2_000);
            pc.Resume();
        }
        else if (cycle == MirrorCycles.Sleep)
        {
            pc.Server.Resumed();
        }
        else if (cycle == MirrorCycles.NewCode)
        {
            pc.Server.HidePairingCode();
        }
        else if (cycle == MirrorCycles.OtherMonitor)
        {
            pc.World.Reach = MadeUpPictures.Monitor;
        }
    }

    private bool IsConnected(byte who) =>
        pc.Server.Status.ConnectedKeyId is { } key && key.AsSpan().SequenceEqual(PcWorld.KeyOf(who).Id);

    /// <summary>Waits, and clicks on "Connect iPad" whenever the port is closed, as after a pause.</summary>
    private bool Until(Func<bool> isSo, int withinMs)
    {
        for (var untilUs = Note.NowUs + (withinMs * 1_000L); Note.NowUs < untilUs; Thread.Sleep(5))
        {
            if (isSo())
                return true;
            if (!pc.IsOpen && !pc.Server.Status.IsPaused)
                pc.Click();
        }

        return false;
    }

    private void Watch()
    {
        // Each iPad's cycle begins without an offer; after the first one the path counts as "after an end".
        var (cycle, wasOffered) = (-1, false);
        (object? Mirroring, long Code) last = (null, -1);
        while (!_isOver)
        {
            if (cycle != _cycle)
                (cycle, wasOffered) = (_cycle, false);
            // Before and after the look, so that a state surely held from its first time to its last.
            var beforeUs = Note.NowUs;
            var mirroring = pc.Server.CurrentMirroring;
            PathState? state = mirroring switch
            {
                { CanBind: true } => mirroring.MustStop(Note.NowUs) ? null : PathState.Offered,
                { IsConnected: true } => PathState.Taken,
                _ => wasOffered ? PathState.After : PathState.None,
            };
            wasOffered |= state is PathState.Offered or PathState.Taken;
            if (pc.Server.IsAskingToMirror && !_isAsking)
                _questions++;
            // One that ended is still there until the next tick, and says the same as none.
            var isThere = state is PathState.Offered or PathState.Taken;
            var now = (isThere ? mirroring : (object?)null, state is { } known ? MirrorCycles.Code(cycle, known) : -1);
            var afterUs = Note.NowUs;
            lock (_seen)
            {
                if (now.Item2 >= 0 && now == last)
                    _seen[^1] = _seen[^1] with { ToUs = Math.Max(beforeUs, _seen[^1].FromUs) };
                else if (now.Item2 >= 0)
                    _seen.Add((afterUs, afterUs, now.Item2));
            }

            last = now;
            Thread.Sleep(LookEveryMs);
        }
    }
}
