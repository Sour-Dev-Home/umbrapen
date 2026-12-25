using System.Collections.Concurrent;
using System.Diagnostics;

namespace Umbrapen.Session.Tests.Rough;

/// <summary>
/// The time that many threads share: one thread moves it on, the others sleep until it is their turn. So they get about
/// the same share on a small machine as on a large one, and a thread that never comes back is found.
/// </summary>
/// <param name="most">More turns than the test can need. A thread that still isn't back then is stuck.</param>
internal sealed class Turns(int most)
{
    // A call takes far less than a millisecond, so this much without any progress is no busy PC.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly object _gate = new();
    private readonly ConcurrentDictionary<string, string> _places = new();
    private readonly List<Thread> _threads = [];
    private int _now;
    private int _leadersTurn;
    private volatile bool _isOver;

    public bool IsOver => _isOver;

    public int Now => Volatile.Read(ref _now);

    public void Start(string name, Action work)
    {
        var thread = new Thread(() => work()) { IsBackground = true, Name = name };
        _places[name] = "in a call";
        _threads.Add(thread);
        thread.Start();
    }

    /// <summary>Everybody who waits goes on, and nobody waits any more.</summary>
    public void End()
    {
        _isOver = true;
        Wake();
    }

    /// <summary>The next turn, but never far ahead of the thread that calls <see cref="Lead"/>.</summary>
    public void Next()
    {
        Interlocked.Increment(ref _now);
        Wake();
        Wait(() => Volatile.Read(ref _leadersTurn) >= _now - 2);
    }

    public void Lead(int turn)
    {
        Volatile.Write(ref _leadersTurn, turn);
        Wake();
        WaitFor(turn);
    }

    public void Pass(int turns) => WaitFor(Now + turns);

    public void WaitFor(int turn) => Wait(() => Now >= turn);

    /// <summary>Waits for all threads to end. Null when they did, else which ones are stuck, and in what.</summary>
    public string? JoinAll()
    {
        var (last, since) = (-1, Stopwatch.StartNew());
        while (true)
        {
            var alive = _threads.Where(thread => !thread.Join(20)).ToList();
            if (alive.Count == 0)
                return null;
            if (Now != last)
                (last, since) = (Now, Stopwatch.StartNew());
            if (since.Elapsed < Patience && Now < most)
                continue;
            var places = alive.Select(thread => $"{thread.Name} {_places[thread.Name!]}");
            var stuck = $"At turn {Now} still running: {string.Join(", ", places)}";
            End();
            return stuck;
        }
    }

    private void Wake()
    {
        lock (_gate)
            Monitor.PulseAll(_gate);
    }

    private void Wait(Func<bool> isDue)
    {
        var name = Thread.CurrentThread.Name!;
        _places[name] = "waiting for its turn";
        lock (_gate)
        {
            while (!_isOver && !isDue())
                Monitor.Wait(_gate);
        }

        _places[name] = "in a call";
    }
}
