using System.Net;
using System.Net.Sockets;
using Umbrapen.App;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Day.Tests;

/// <summary>What happens to the next file that Umbrapen saves.</summary>
internal enum NextSave
{
    Usual,

    /// <summary>Another program has the file open for a moment.</summary>
    Busy,

    /// <summary>Another program doesn't let go of it.</summary>
    Blocked,

    KillWhileWriting,
    KillBeforeReplacing,
    KillAfterReplacing,
}

/// <summary>
/// A PC that is made up, with its real files, the iPads around it and Umbrapen on it, which can be killed and started
/// again. Everything happens on one thread and at one time.
/// </summary>
internal sealed class Pc : IDesktop, IDisposable
{
    public const long StepUs = 10 * DayClock.Ms;

    // Enough that some are long over, and few enough that a day needs no memory for them.
    private const int Remembered = 12;

    private readonly Queue<Visit> _visits = new();

    public Pc(int seed)
    {
        Truth = new Truth(Clock);
        Pen = new MadeUpPen(Judge, () => Umbrapen!.JudgeMovement("the pen"));
        // Their clocks have nothing to do with the PC's, and none of them is slow or fast.
        Ipads =
        [
            new Ipad(this, "Drawing iPad", ClientKind.Native, 7 * DayClock.Minute, new Random(seed + 1)),
            new Ipad(this, "Old iPad", ClientKind.Web, -11 * DayClock.Minute, new Random(seed + 2)),
            new Ipad(this, "Drawing iPad", ClientKind.Native, 0, new Random(seed + 3)),
        ];
        Umbrapen = new RunningUmbrapen(this);
    }

    public DayClock Clock { get; } = new();

    public Judge Judge { get; } = new();

    public Truth Truth { get; }

    public Disk Disk { get; } = new();

    public MadeUpPen Pen { get; }

    public IReadOnlyList<Ipad> Ipads { get; }

    public RunningUmbrapen Umbrapen { get; private set; }

    /// <summary>Whether the PC is unlocked and shows the user's desktop.</summary>
    public bool IsOpen { get; set; } = true;

    public Place Place { get; set; } = Place.Home;

    public FirewallAccess Firewall { get; set; } = FirewallAccess.Allowed;

    /// <summary>Another program has the port.</summary>
    public bool IsPortTaken { get; set; }

    public NextSave NextSave { get; set; }

    /// <summary>The pen settings that are surely in the file.</summary>
    public PenSettings SavedSettings { get; set; } = PenSettings.Default;

    /// <summary>Those that were being saved when Umbrapen was killed: they may be in the file or not.</summary>
    public PenSettings? SettingsBeingSaved { get; set; }

    /// <summary>How often a kill came in the middle of a save.</summary>
    public int KillsWhileSaving { get; set; }

    /// <summary>Sessions from before, also those that are long over.</summary>
    public IReadOnlyCollection<Visit> Visits => _visits;

    /// <summary>How often Umbrapen was started.</summary>
    public int Starts { get; private set; } = 1;

    /// <summary>Whether something that the user can see speaks against listening.</summary>
    public bool IsInTheWay =>
        Place.Listens is null || Firewall != FirewallAccess.Allowed || IsPortTaken;

    public void Pass(long us)
    {
        for (var left = us; left > 0; left -= StepUs)
        {
            Clock.Pass(StepUs);
            foreach (var ipad in Ipads)
                ipad.Step();
            Umbrapen.Step();
            if (Umbrapen.IsDying)
                Restart();
            Judge.Rule();
        }
    }

    /// <summary>Time in which nothing on the PC runs.</summary>
    public void SleepFor(long us) => Clock.Pass(us);

    /// <summary>
    /// Umbrapen is gone without a word: nobody closes, lifts or saves anything any more. What Windows does with what is
    /// left is made up here: it closes the files and connections and takes the pen's device away.
    /// </summary>
    public void Kill()
    {
        Pen.ProgramIsKilled();
        Umbrapen.Dispose();
    }

    public void Restart()
    {
        if (!Umbrapen.IsGone)
            Kill();
        Truth.EndCurrent();
        Starts++;
        Umbrapen = new RunningUmbrapen(this);
        Judge.Rule();
    }

    public Line? OpenLine(IPAddress address) =>
        !Umbrapen.IsGone && !Umbrapen.IsPortBroken && Umbrapen.Port is { } port && port.Address.Equals(address)
            ? Umbrapen.Connect(new Line(Umbrapen, Clock, address))
            : null;

    /// <summary>Whether nothing on the PC keeps out an iPad with this key and this address.</summary>
    public bool CouldLetIn(StoredKey stored) => !Umbrapen.IsGone && !Umbrapen.IsPortBroken && Umbrapen.Port is { } port
        && port.Address.Equals(stored.Address) && !Truth.IsPaused && !Truth.HaveTicksStopped
        && Truth.Keys.GetValueOrDefault(stored.Id, KeyState.Gone) == KeyState.Saved
        && (!Truth.IsConnected || Truth.Current!.Id == stored.Id);

    public void Remember(Visit visit)
    {
        _visits.Enqueue(visit);
        // One that is still in use goes to the end again.
        for (var i = _visits.Count; i > 0 && _visits.Count > Remembered; i--)
        {
            var oldest = _visits.Dequeue();
            if (oldest == Truth.Current || Ipads.Any(ipad => ipad.Visit == oldest))
                _visits.Enqueue(oldest);
            else
                oldest.Dispose();
        }
    }

    /// <summary>What <see cref="ConnectionParts"/> asks for: a listener that only pretends.</summary>
    public NetworkAdapter Listen(NetworkAdapter adapter)
    {
        Judge.Require(
            Rule.PortOnlyWhereAllowed,
            adapter == Place.Listens && Firewall == FirewallAccess.Allowed && !Truth.IsPaused,
            $"It opened {Place.Name}, firewall {Firewall}, paused {Truth.IsPaused}");
        return IsPortTaken ? throw new SocketException((int)SocketError.AddressAlreadyInUse) : adapter;
    }

    public void Dispose()
    {
        Umbrapen.Dispose();
        foreach (var visit in _visits)
            visit.Dispose();
        Disk.Dispose();
    }
}
