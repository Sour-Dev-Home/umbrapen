using Umbrapen.Injection;

namespace Umbrapen.Day.Tests;

/// <summary>
/// Windows' side of the pen, which moves nothing. It knows whether the pen touches, whichever program and device put it
/// there, and asks before every movement whether it may happen.
/// </summary>
/// <param name="judge">Who hears of a wrong order.</param>
/// <param name="mayMove">Judges a movement, before it counts. A pen may always be lifted.</param>
internal sealed class MadeUpPen(Judge judge, Action mayMove)
{
    private const int Refused = 5; // ERROR_ACCESS_DENIED, winerror.h

    private Device? _touching;
    private int _program;

    public bool IsDown => _touching is not null;

    /// <summary>Whether the pen hovers or touches.</summary>
    public bool IsInRange { get; private set; }

    public int Downs { get; private set; }

    public int Ups { get; private set; }

    /// <summary>How many of the next inputs Windows refuses.</summary>
    public int Refusals { get; set; }

    /// <summary>
    /// The program was killed. Its device is gone, and with it, we take it, its touch: this test has no Windows that
    /// could show it, so a touch that ends here is counted apart and proves nothing.
    /// </summary>
    public int EndedByKill { get; private set; }

    public IPenDevice Plug() => new Device(this, _program);

    public void ProgramIsKilled()
    {
        if (IsDown)
            EndedByKill++;
        (_touching, IsInRange) = (null, false);
        _program++;
    }

    private int Take(Device device, in PenFrame frame)
    {
        // What a killed program would still have done.
        if (device.Program != _program)
            return 0;
        if (Refusals > 0)
        {
            Refusals--;
            return Refused;
        }

        var isUp = frame.Flags.HasFlag(PointerFlags.Up);
        var touches = frame.Flags.HasFlag(PointerFlags.InContact);
        if (!isUp && frame.Flags.HasFlag(PointerFlags.InRange))
            mayMove();
        if (frame.Flags.HasFlag(PointerFlags.Down))
        {
            judge.Require(Rule.DownThenUp, !IsDown, "A second down before the up");
            (_touching, Downs) = (device, Downs + 1);
        }
        else if (isUp)
        {
            judge.Test(Rule.DownThenUp, _touching == device, "An up without a down");
            (_touching, Ups) = (null, Ups + 1);
        }
        else if (touches != (_touching == device))
        {
            judge.Broke(Rule.DownThenUp, touches ? "A touch without a down" : "A touch that ends without an up");
        }

        IsInRange = frame.Flags.HasFlag(PointerFlags.InRange);
        return 0;
    }

    /// <summary>Windows ends a touch when its device is removed.</summary>
    private void Unplug(Device device)
    {
        if (_touching != device)
            return;
        (_touching, IsInRange, Ups) = (null, false, Ups + 1);
    }

    private sealed class Device(MadeUpPen pen, int program) : IPenDevice
    {
        public int Program => program;

        public int Inject(in PenFrame frame) => pen.Take(this, frame);

        public void Dispose() => pen.Unplug(this);
    }
}
