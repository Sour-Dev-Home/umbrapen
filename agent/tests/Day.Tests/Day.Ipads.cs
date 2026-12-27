namespace Umbrapen.Day.Tests;

/// <summary>What happens on the iPads.</summary>
internal sealed partial class Day
{
    // Long enough for a view or a setting to reach the iPad before it draws on.
    private const long SettleUs = 300 * DayClock.Ms;

    /// <summary>The iPad that has the pen, or null.</summary>
    private Ipad? Drawing => pc.Ipads.FirstOrDefault(ipad => ipad.IsWorking);

    /// <summary>One of the iPads that this is so for, or null.</summary>
    private Ipad? Pick(Func<Ipad, bool> which)
    {
        var fitting = pc.Ipads.Where(which).ToList();
        return fitting.Count == 0 ? null : fitting[_random.Next(fitting.Count)];
    }

    private void DrawAStroke() => DrawWhole(_random.Next(2, OneIn(10) ? 400 : 60), rest: 0);

    /// <summary>For 5 s and longer: the pen must stay down (spec-v0 §4, rule 4).</summary>
    private void HoldStill() => DrawWhole(_random.Next(2, 30), _random.Next(100, 700));

    /// <summary>A stroke during which nothing else happens, so it must arrive when the PC is ready for it.</summary>
    private void DrawWhole(int frames, int rest)
    {
        var ipad = Drawing!;
        ipad.Pencil.Lift();
        pc.Pass(SettleUs);
        var isReady = Umbrapen.IsReadyFor(ipad) && !ipad.Pencil.IsBusy;
        var (visit, downs, ups) = (ipad.Visit, pc.Pen.Downs, pc.Pen.Ups);
        ipad.Pencil.Begin(frames, rest, OneIn(4) ? _random.Next(1, 40) : 0);
        while (ipad.Pencil.IsBusy && ipad.Visit == visit && visit is not null)
        {
            pc.Pass(Pc.StepUs);
            isReady &= Umbrapen.IsReadyFor(ipad);
        }

        pc.Pass(2 * Pc.StepUs);
        Say(isReady ? "on a ready PC" : "on a PC that isn't ready");
        if (!isReady)
            return;
        pc.Judge.Test(
            Rule.StrokesArrive, pc.Pen.Downs == downs + 1 && pc.Pen.Ups == ups + 1,
            $"{pc.Pen.Downs - downs} downs and {pc.Pen.Ups - ups} ups");
    }

    /// <summary>The next steps come while it draws.</summary>
    private void BeginAStroke()
    {
        Drawing!.Pencil.Begin(_random.Next(50, 1_500), OneIn(4) ? _random.Next(300) : 0, OneIn(4) ? 20 : 0);
        pc.Pass(_random.Next(1, 40) * Pc.StepUs);
    }

    private void TapToUndo()
    {
        var ipad = Drawing!;
        if (OneIn(4))
            ipad.Pencil.Begin(100);
        else
            ipad.Pencil.Lift();
        // The pen's last frame is 250 ms ago then, and the last tap 100 ms.
        pc.Pass(SettleUs);
        // Until the connection looks, up to a second later, an iPad of the network before may still draw and tap.
        if (!ipad.IsWorking || Umbrapen.Port != pc.Place.Listens)
            return;
        if (OneIn(8))
            Umbrapen.Keyboard.TakesOnly = _random.Next(4);
        var isReady = Umbrapen.IsReadyFor(ipad);
        var isExpected = isReady && Umbrapen.IsTapsOn && !ipad.Pencil.IsBusy;
        var isUnseen = isReady && Umbrapen.IsTapsOn && ipad.Pencil.IsBusy
            && ipad.Visit!.TakenStroke != ipad.Pencil.Stroke;
        var before = Umbrapen.Keyboard.Presses;
        ipad.Tap();
        var pressed = Umbrapen.Keyboard.Presses - before;
        Umbrapen.Keyboard.TakesOnly = pressed == 0 ? -1 : Umbrapen.Keyboard.TakesOnly;
        Say($"{pressed} pressed");
        // Accepted (ADR 0013): the PC dropped every frame of this contact while the pen was off, and the tap comes before
        // the next one.
        if (isUnseen)
        {
            pc.Judge.Require(Rule.OneUndoForATap, pressed <= 1, $"{pressed} pressed");
            return;
        }

        pc.Judge.Test(
            Rule.OneUndoForATap, pressed == (isExpected ? 1 : 0), $"{pressed} pressed, expected: {isExpected}");
    }

    private void MoveTheView()
    {
        PutPencilsDown();
        if (Drawing is not { } ipad)
            return;
        ipad.MoveView(_random.NextSingle(), _random.NextSingle(), OneIn(3) ? 1 : 0.5f);
        pc.Pass(SettleUs);
    }

    /// <summary>Everything arrives late and at once. Often it is too old by then.</summary>
    private void Hesitate()
    {
        var ipad = Drawing!;
        if (OneIn(2))
            ipad.Pencil.Begin(_random.Next(20, 300));
        pc.Pass(_random.Next(1, 20) * Pc.StepUs);
        var ms = _random.Next(20, OneIn(3) ? 2_900 : 400);
        Say($"for {ms} ms");
        ipad.Visit?.Line.Stall(ms * DayClock.Ms);
        pc.Pass((ms * DayClock.Ms) + (20 * Pc.StepUs));
    }

    private void LoseTheWiFi()
    {
        var ipad = Drawing!;
        if (!OneIn(3))
            ipad.Pencil.Begin(_random.Next(20, 600));
        pc.Pass(_random.Next(1, 20) * Pc.StepUs);
        var seconds = _random.Next(1, OneIn(4) ? 400 : 20);
        Say($"for {seconds} s, {(ipad.Pencil.Touches ? "in a stroke" : "between strokes")}");
        ipad.LoseWiFi(seconds * DayClock.Second);
        if (OneIn(2))
            Wait(1, 30);
    }

    private void LeaveTheApp()
    {
        var saysGoodbye = OneIn(2);
        if (OneIn(2))
        {
            Drawing!.Pencil.Begin(100);
            pc.Pass(20 * Pc.StepUs);
            if (Drawing is null)
                return;
            Say(pc.Pen.IsDown ? "with the pen down" : "with the pen up");
        }

        Say(saysGoodbye ? "and says goodbye" : "without a word");
        var (ipad, visit) = (Drawing!, Drawing!.Visit!);
        ipad.Leave(saysGoodbye);
        // What was still on its way, right behind the goodbye.
        if (IsOld(visit))
            SendOldPackets(visit);
    }

    private void OpenTheApp()
    {
        var ipad = Pick(one => !one.IsWorking && one.Stored is not null)!;
        ipad.ComeToFront();
        Wait(1, 6);
        Say(ipad.IsWorking ? "and is connected" : "and isn't connected");
    }

    /// <summary>All pencils up, and as long as a click must be from the pen's last input.</summary>
    private void PutPencilsDown()
    {
        foreach (var ipad in pc.Ipads)
            ipad.Pencil.Lift();
        pc.Pass(2_600 * DayClock.Ms);
    }
}
