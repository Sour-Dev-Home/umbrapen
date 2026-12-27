using Umbrapen.App;
using Umbrapen.Platform;

namespace Umbrapen.Day.Tests;

/// <summary>What can happen in a day, and what happens to the PC.</summary>
internal sealed partial class Day
{
    private const int LockKind = 0x7; // WTS_SESSION_LOCK, winuser.h
    private const int NewKind = 0xFF; // One that Umbrapen doesn't know.

    private static readonly Step Nothing = new(8, "nothing happens", _ => true, day => day.Wait(1, 120));

    private static readonly Step[] AllSteps =
    [
        Nothing,
        new(1, "nobody touches anything for long", _ => true, day => day.Wait(600, 1_800)),

        // On the iPad (Day.Ipads.cs).
        new(30, "draws a stroke", day => day.Drawing is not null, day => day.DrawAStroke()),
        new(5, "holds the pencil still", day => day.Drawing is not null, day => day.HoldStill()),
        new(16, "begins a long stroke", day => day.Drawing is not null, day => day.BeginAStroke()),
        new(8, "taps to undo", day => day.Drawing is not null, day => day.TapToUndo()),
        new(3, "moves the view", day => day.Drawing is not null, day => day.MoveTheView()),
        new(8, "the Wi-Fi hesitates", day => day.Drawing is not null, day => day.Hesitate()),
        new(6, "an iPad loses the Wi-Fi", day => day.Drawing is not null, day => day.LoseTheWiFi()),
        new(6, "leaves the app", day => day.Drawing is not null, day => day.LeaveTheApp()),
        new(10, "opens the app", day => day.Pick(ipad => !ipad.IsWorking && ipad.Stored is not null) is not null,
            day => day.OpenTheApp()),

        // What must not get in (Day.Strangers.cs).
        new(8, "a key that doesn't count", day => day.HasPort, day => day.TryAKey()),
        new(8, "packets of an old session", day => day.HasOldVisit, day => day.SendOldPackets()),

        // In the window (Day.Window.cs).
        new(14, "adds an iPad", day => day.IsUserFree && day.Pc.Umbrapen.Window.Devices.Count < 4, day => day.AddAnIpad()),
        new(4, "changes his mind about a code", day => day.IsUserFree, day => day.CancelACode()),
        new(1, "lets a code run out", day => day.IsUserFree, day => day.LetACodeRunOut()),
        new(7, "removes an iPad", day => day.IsUserHere && day.HasDevices, day => day.RemoveAnIpad()),
        new(3, "clicks with the pen", day => day.IsUserFree && day.Drawing is not null, day => day.ClickWithThePen()),
        new(14, "clicks Connect iPad", day => day.IsUserFree && day.Pc.Umbrapen.Window.CanConnect,
            day => day.ConnectAnIpad()),
        new(8, "clicks Stop waiting", day => day.IsUserFree && day.Pc.Umbrapen.Window.WaitingText is not null,
            day => day.StopWaiting()),
        new(6, "changes a setting", day => day.IsUserHere, day => day.ChangeASetting()),
        new(5, "pauses", day => day.IsUserFree, day => day.Pause()),
        new(30, "goes on", day => day.IsUserHere && day.Pc.Truth.IsPaused, day => day.GoOn()),
        // Only the first page has the button.
        new(1, "reports a problem", day => day.IsUserHere && day.Window.Page == WindowPage.Home,
            day => day.ReportAProblem()),

        // On the PC.
        new(5, "the PC is locked", day => day.IsUserHere, day => day.Lock()),
        new(60, "the PC is unlocked", day => !day.IsUserHere, day => day.Unlock()),
        new(3, "clicks before the unlock is heard", day => day.IsUserFree && day.HasDevices,
            day => day.ClickBeforeTheUnlockIsHeard()),
        new(3, "comes back after a lock ended a click", day => day.IsUserFree && day.Drawing is not null,
            day => day.ComeBackAfterALockEndedAClick()),
        new(5, "an iPad tries right after the user has gone",
            day => day.IsUserFree && day.Pc.Umbrapen.Window.CanConnect && day.Pick(day.IsPaired) is not null,
            day => day.TryRightAfterTheUserHasGone()),
        new(2, "an administrator prompt", day => day.IsUserHere, day => day.AskForAnAdministrator()),
        new(4, "the PC sleeps", _ => true, day => day.Sleep()),
        new(1, "the PC doesn't fall asleep after all", _ => true, day => day.GiveUpSleep()),
        new(2, "the PC has no time for the server", _ => true, day => day.Stall()),
        new(2, "the window's thread waits", _ => true, day => day.KeepTheWindowBusy()),
        new(4, "the network changes", day => day.Pc.Place == Place.Home, day => day.ChangeTheNetwork()),
        new(20, "back at home", day => day.Pc.Place != Place.Home, day => day.GoHome()),
        new(2, "the firewall or the port is in the way", day => !day.IsPortBlocked, day => day.BlockThePort()),
        new(20, "the port is free again", day => day.IsPortBlocked, day => day.FreeThePort()),
        new(4, "a file will be busy", _ => true, day => day.KeepAFileBusy()),

        // The end of Umbrapen.
        new(4, "Umbrapen is killed", day => day.MayEnd, day => day.Kill()),
        new(3, "the next save is the last", day => day.MayEnd, day => day.KillAtTheNextSave()),
        new(3, "quits and starts again", day => day.MayEnd, day => day.Quit()),
    ];

    private Pc Pc => pc;

    private RunningUmbrapen Umbrapen => pc.Umbrapen;

    private WindowModel Window => pc.Umbrapen.Window;

    private bool IsUserHere => pc.IsOpen;

    /// <summary>Whether somebody could add or connect an iPad.</summary>
    private bool IsUserFree => pc.IsOpen && !pc.Truth.IsPaused;

    private bool HasDevices => Window.Devices.Count > 0;

    private bool HasPort => Umbrapen.Port is not null;

    private bool IsPortBlocked => pc.IsPortTaken || pc.Firewall != FirewallAccess.Allowed;

    /// <summary>Back to a morning like the first one, so that days can be compared.</summary>
    public void End()
    {
        FreeThePort();
        pc.NextSave = NextSave.Usual;
        pc.Place = Place.Home;
        if (!pc.IsOpen)
            Unlock();
        if (pc.Truth.IsPaused)
            GoOn();
        PutPencilsDown();
        while (HasDevices)
            Remove(Window.Devices[0]);
        Umbrapen.Click(Window.Pen.Reset);
        foreach (var ipad in pc.Ipads)
            ipad.Forget();
        pc.Pass(3 * DayClock.Minute);
        pc.Truth.Keys.Clear();
        _strange.Clear();
    }

    private void Wait(int fromSeconds, int toSeconds) => pc.Pass(_random.Next(fromSeconds, toSeconds) * DayClock.Second);

    private bool OneIn(int times) => _random.Next(times) == 0;

    private void Lock()
    {
        pc.IsOpen = false;
        if (OneIn(3))
        {
            Say("without a message");
        }
        else
        {
            Umbrapen.Hear(DesktopWatch.SessionChange, OneIn(4) ? NewKind : LockKind, pc.Truth.Locked);
        }

        Wait(1, OneIn(4) ? 300 : 10);
        // The window may say it once ten ticks found the PC locked, and refreshes four times a second.
        pc.Pass(DayClock.Second);
        if (pc.Truth.IsPaused || pc.Clock.NowMicros < Umbrapen.WindowBusyUntilUs + DayClock.Second
            || pc.Clock.NowMicros < Umbrapen.StalledUntilUs + (2 * DayClock.Second))
        {
            return;
        }

        pc.Judge.Test(
            Rule.WindowSaysTheState, Window.PenOffText is not null || pc.Truth.HaveTicksStopped,
            "It doesn't say that the pen is off");
    }

    private void Unlock()
    {
        pc.IsOpen = true;
        if (!OneIn(3))
            Umbrapen.Hear(DesktopWatch.SessionChange, DesktopWatch.Unlock, pc.Truth.Unlocked);
    }

    /// <summary>The user is faster than the message of Windows.</summary>
    private void ClickBeforeTheUnlockIsHeard()
    {
        pc.IsOpen = false;
        Umbrapen.Hear(DesktopWatch.SessionChange, LockKind, pc.Truth.Locked);
        PutPencilsDown();
        Wait(0, 8);
        pc.IsOpen = true;
        pc.Pass(_random.Next(1, 200) * Pc.StepUs);
        if (IsUserFree && Window.CanConnect)
        {
            Say("and the user clicks Connect iPad");
            ClickConnect();
        }

        pc.Pass(_random.Next(0, 200) * Pc.StepUs);
        Umbrapen.Hear(DesktopWatch.SessionChange, DesktopWatch.Unlock, pc.Truth.Unlocked);
    }

    /// <summary>
    /// A lock ends the click, but the port is still open for the iPad that has just gone. Nothing is left to say about
    /// the click once that one has come back.
    /// </summary>
    private void ComeBackAfterALockEndedAClick()
    {
        var ipad = Drawing!;
        foreach (var one in pc.Ipads)
            one.Leave(saysGoodbye: false);
        // The PC notices after 3 s.
        Wait(5, 15);
        if (!IsUserFree || !Window.CanConnect)
            return;
        ClickOnConnect();
        pc.IsOpen = false;
        Wait(2, 10);
        pc.IsOpen = true;
        ipad.ComeToFront();
        Wait(5, 15);
        Say(ipad.IsWorking ? "and is connected" : "and isn't connected");
        ipad.Leave(saysGoodbye: false);
        Wait(130, 200);
    }

    /// <summary>As a stolen iPad that is still paired and never stops trying: the port is open until the next look.</summary>
    private void TryRightAfterTheUserHasGone()
    {
        foreach (var one in pc.Ipads)
            one.Leave(saysGoodbye: false);
        // Or the 2 minutes of one that was here would let it in.
        Wait(130, 140);
        if (!IsUserFree || !Window.CanConnect || Pick(IsPaired) is not { } ipad)
            return;
        ClickOnConnect();
        pc.Pass(_random.Next(100, 500) * Pc.StepUs);
        if (!HasPort)
            return;
        if (OneIn(3))
        {
            Say("and locked the PC");
            pc.IsOpen = false;
            Umbrapen.Hear(DesktopWatch.SessionChange, LockKind, pc.Truth.Locked);
        }
        else
        {
            var isTold = OneIn(2);
            Say(isTold ? "and the PC slept" : "and the PC slept without a message");
            if (isTold)
                Umbrapen.Hear(DesktopWatch.PowerChange, DesktopWatch.Suspend, pc.Truth.FallsAsleep);
            pc.SleepFor(_random.Next(3, 600) * DayClock.Second);
            Umbrapen.LookLater(_random.Next(10, 100) * Pc.StepUs);
            // The server's timer can be late too.
            if (OneIn(2))
                Umbrapen.StalledUntilUs = pc.Clock.NowMicros + (_random.Next(5, 30) * Pc.StepUs);
        }

        ipad.ComeToFront();
        pc.Pass(_random.Next(5, 200) * Pc.StepUs);
        Say(ipad.IsWorking ? "and is connected" : "and isn't connected");
    }

    private bool IsPaired(Ipad ipad) => ipad.Stored is { } stored && pc.Truth.IsPaired(stored.Id);

    private void AskForAnAdministrator()
    {
        pc.IsOpen = false;
        Wait(1, 20);
        pc.IsOpen = true;
    }

    private void Sleep()
    {
        var isTold = !OneIn(3);
        if (isTold)
            Umbrapen.Hear(DesktopWatch.PowerChange, DesktopWatch.Suspend, pc.Truth.FallsAsleep);
        pc.Pass(_random.Next(0, 200) * Pc.StepUs);
        // Sometimes so short that nobody notices.
        var seconds = OneIn(4) ? _random.Next(1, 5) : _random.Next(5, 8_000);
        Say($"for {seconds} s{(isTold ? "" : ", without a message")}");
        pc.SleepFor(seconds * DayClock.Second);
        // Then an iPad can be faster than the connection's timer.
        if (OneIn(2))
            Umbrapen.LookLater(_random.Next(5, 100) * Pc.StepUs);
        if (OneIn(2))
            pc.IsOpen = false;
        if (OneIn(3))
            pc.Pass(_random.Next(1, 100) * Pc.StepUs);
        if (!OneIn(3))
            Umbrapen.Hear(DesktopWatch.PowerChange, DesktopWatch.ResumeAutomatic, pc.Truth.WokeUp);
    }

    private void GiveUpSleep()
    {
        Umbrapen.Hear(DesktopWatch.PowerChange, DesktopWatch.Suspend, pc.Truth.FallsAsleep);
        Wait(5, 90);
    }

    private void Stall()
    {
        var us = _random.Next(2, 60) * 100 * DayClock.Ms;
        if (OneIn(2))
        {
            Umbrapen.StalledUntilUs = pc.Clock.NowMicros + us;
            pc.Pass(_random.Next(1, 700) * Pc.StepUs);
            return;
        }

        // The window works, so the user may click just before the server is back and has noticed anything.
        // Sometimes with a port that is still open for a code.
        if (IsUserFree && OneIn(2))
            ShowCode();
        else
            PutPencilsDown();
        Umbrapen.StalledUntilUs = pc.Clock.NowMicros + us;
        pc.Pass(us - (_random.Next(1, 90) * Pc.StepUs));
        if (!IsUserFree || !Window.CanConnect)
            return;
        Say("and the user clicks Connect iPad");
        ClickConnect();
    }

    private void KeepTheWindowBusy() =>
        Umbrapen.WindowBusyUntilUs = pc.Clock.NowMicros + (_random.Next(1, 40) * 100 * DayClock.Ms);

    private void ChangeTheNetwork()
    {
        var places = OneIn(3) ? Place.Others : OneIn(6) ? [Place.HomeWithVpn] : Place.Closed;
        pc.Place = places[_random.Next(places.Length)];
        Say(pc.Place.Name);
        if (OneIn(2))
            Wait(1, 30);
    }

    private void GoHome() => pc.Place = Place.Home;

    private void BlockThePort()
    {
        if (OneIn(3))
            pc.IsPortTaken = true;
        else
            pc.Firewall = OneIn(2) ? FirewallAccess.Missing : FirewallAccess.OtherRules;
        Say($"taken {pc.IsPortTaken}, firewall {pc.Firewall}");
    }

    private void FreeThePort() => (pc.IsPortTaken, pc.Firewall) = (false, FirewallAccess.Allowed);

    private void KeepAFileBusy()
    {
        // A file that stays busy costs a tenth of a second of real time.
        pc.NextSave = OneIn(4) ? NextSave.Blocked : NextSave.Busy;
        Say(pc.NextSave.ToString());
    }

    private void Kill()
    {
        Say(pc.Pen.IsDown ? "with the pen down" : "with the pen up");
        pc.Kill();
        StartAgain();
    }

    private void Quit()
    {
        Umbrapen.Quit();
        // The last save can be the one that kills it.
        if (!Umbrapen.IsDying)
            StartAgain();
        else
            pc.Restart();
    }

    private void KillAtTheNextSave() =>
        pc.NextSave = (NextSave)_random.Next((int)NextSave.KillWhileWriting, (int)NextSave.KillAfterReplacing + 1);

    private void StartAgain()
    {
        if (OneIn(4))
            Wait(1, 60);
        if (OneIn(6))
            pc.IsOpen = false;
        pc.Restart();
    }
}
