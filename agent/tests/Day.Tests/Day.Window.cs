using System.Buffers.Text;
using Umbrapen.App;
using Umbrapen.Core.Pen;

namespace Umbrapen.Day.Tests;

/// <summary>What the user does in Umbrapen's window.</summary>
internal sealed partial class Day
{
    // How the window tells it (WindowModel.Remove).
    private const string UntilRestart = "only until a restart";
    private const string NotRemoved = "NOT removed";

    // How long a button in the place of another one ignores clicks.
    private const long ButtonsSettleUs = 500 * DayClock.Ms;

    private void AddAnIpad()
    {
        if (ShowCode() is not { } code)
            return;
        if (OneIn(3))
            Wait(1, 100);
        var ipad = pc.Ipads[_random.Next(pc.Ipads.Count)];
        Say(ipad.Name);
        ipad.ScanToPair(code);
        if (OneIn(5))
        {
            Say("and something comes between");
            return;
        }

        for (var i = 0; i < 300 && Window.Page != WindowPage.Question; i++)
            pc.Pass(Pc.StepUs);
        if (Window.Page != WindowPage.Question)
        {
            Say("but it isn't asked");
            Cancel();
            return;
        }

        PutPencilsDown();
        Answer();
    }

    private void Answer()
    {
        if (OneIn(12))
        {
            Say("and nobody answers");
            Wait(55, 80);
        }

        var isAllowed = !OneIn(6);
        Say(isAllowed ? "and says yes" : "and says no");
        Umbrapen.Click(() =>
        {
            Window.Answer(isAllowed);
            if (!isAllowed)
                pc.Truth.CodeGone();
        });
        pc.Pass(DayClock.Second);
        Say($"then the window shows {Window.Page}");
        if (!Umbrapen.IsGone && IsUserHere)
            Cancel();
    }

    private void CancelACode()
    {
        if (ShowCode() is not { } code)
            return;
        Distrust("a code that was cancelled", CodeId(code), CodeSecret(code));
        pc.Pass(_random.Next(1, 400) * Pc.StepUs);
        Cancel();
    }

    private void LetACodeRunOut()
    {
        if (ShowCode() is not { } code)
            return;
        Distrust("a code that ran out", CodeId(code), CodeSecret(code));
        Wait(121, 200);
        Say($"then the window shows {Window.Page}");
        pc.Judge.Require(Rule.WindowSaysTheState, Window.Page != WindowPage.Code, "It still shows a code that is over");
    }

    /// <summary>The code's text, or null when the PC can't listen or the click didn't count.</summary>
    private string? ShowCode()
    {
        PutPencilsDown();
        LookAtTheButtons();
        if (!IsUserFree)
            return null;
        Umbrapen.Click(() =>
        {
            Window.AddDevice();
            if (Window.CodeText is { } code)
            {
                pc.Truth.CodeShown(Convert.ToHexString(CodeId(code)));
            }
            else
            {
                pc.Judge.Require(
                    Rule.PortStaysWhileNeeded, pc.IsInTheWay || Window.PenHint is not null, "It shows no code");
                if (Window.PenHint is null)
                    Refused();
            }
        });
        Say(Window.CodeText is null ? "but there is no code" : "with a code");
        return Window.CodeText;
    }

    private void Cancel() => Umbrapen.Click(() =>
    {
        Window.GoHome();
        pc.Truth.CodeGone();
    });

    private static byte[] CodeId(string code) => Decoded(code)[1..17];

    private static byte[] CodeSecret(string code) => Decoded(code)[17..];

    private static byte[] Decoded(string code) =>
        Base64Url.DecodeFromChars(code.AsSpan(code.IndexOf('#', StringComparison.Ordinal) + 1));

    private void RemoveAnIpad()
    {
        PutPencilsDown();
        // Something in between may have removed it, or ended Umbrapen.
        if (HasDevices)
            Remove(Window.Devices[_random.Next(Window.Devices.Count)]);
    }

    private void Remove(DeviceRow device)
    {
        var (id, umbrapen) = (Convert.ToHexString(device.KeyId.Span), Umbrapen);
        var held = pc.Ipads.Select(ipad => ipad.Stored).FirstOrDefault(stored => stored?.Id == id);
        if (OneIn(4))
            pc.NextSave = NextSave.Blocked;
        umbrapen.Click(() =>
        {
            if (!Window.MayRemove(device))
                return;
            umbrapen.Remove(device);
            var isRefused = Window.Notice?.Contains(NotRemoved, StringComparison.Ordinal) == true;
            var isUntilRestart = Window.Notice?.Contains(UntilRestart, StringComparison.Ordinal) == true;
            Say(isRefused ? "but it is refused" : isUntilRestart ? "but only until a restart" : "for good");
            if (!isRefused)
                pc.Truth.Removed(id, isForGood: !isUntilRestart && !umbrapen.IsDying);
        });
        if (held is not null)
            Distrust("a removed key", held.KeyId, held.Key);
        // One that was killed while it saved starts again.
        pc.Pass(Pc.StepUs);
        // The next save would hide a list that wasn't saved.
        if (MayEnd && umbrapen == Umbrapen && OneIn(4))
        {
            Say("and quits");
            Quit();
        }
    }

    /// <summary>A paired iPad's pen on our own window must neither add nor connect an iPad.</summary>
    private void ClickWithThePen()
    {
        var ipad = Drawing!;
        ipad.Pencil.Begin(100);
        pc.Pass(30 * Pc.StepUs);
        if (!pc.Pen.IsDown || !IsUserFree)
            return;
        // One that the user asked for before may still be there.
        var (page, code) = (Window.Page, Window.CodeText);
        Umbrapen.Click(Window.AddDevice);
        Say($"on {page}");
        pc.Judge.Test(
            Rule.PenGivesNoAccess, Window.Page == page && Window.CodeText == code,
            $"It shows {Window.Page} after {page}");
        ipad.Pencil.Lift();
    }

    private void ConnectAnIpad()
    {
        PutPencilsDown();
        if (Window.CanConnect && IsUserFree)
            ClickConnect();
    }

    private void ClickConnect()
    {
        ClickOnConnect();
        Say(HasPort ? "and it waits" : "but the port is closed");
        foreach (var ipad in pc.Ipads.Where(ipad => ipad.Stored is not null && !OneIn(4)))
            ipad.ComeToFront();
        if (OneIn(2))
            Wait(1, 10);
    }

    private void ClickOnConnect()
    {
        // Only the first page has the button.
        if (Window.Page != WindowPage.Home)
            Cancel();
        LookAtTheButtons();
        if (!IsUserFree || !Window.CanConnect)
            return;
        ClickTwice(() =>
        {
            Window.ConnectDevice();
            // The window may only now have seen an iPad that is connected.
            if (Window.PenHint is not null || Window.IsConnected)
                return;
            pc.Truth.Clicked(pc.Place.Listens);
            if (pc.IsInTheWay && Window.Notice is not null)
                Refused();
        });
    }

    /// <summary>Nobody means a button that they haven't seen for half a second.</summary>
    private void LookAtTheButtons()
    {
        // Something may change them again and again, but not for so long.
        for (var i = 0; i < 1_000 && pc.Clock.NowMicros - Umbrapen.ButtonsSinceUs < ButtonsSettleUs; i++)
            pc.Pass(Pc.StepUs);
    }

    /// <summary>
    /// Sometimes a double-click, whose second click lands on the button that took the first one's place. "Pause" is left
    /// out: that one counts at once.
    /// </summary>
    private void ClickTwice(Action click)
    {
        var before = MainButton(Window.Home);
        Umbrapen.Click(click);
        if (!OneIn(3) || MainButton(Window.Home) == before)
            return;
        // Less than half a second.
        pc.Pass(_random.Next(0, 45) * Pc.StepUs);
        Umbrapen.Click(() =>
        {
            Action? second = Window.Home switch
            {
                HomeState.Waiting => Window.StopWaiting,
                HomeState.Idle or HomeState.Open => Window.ConnectDevice,
                HomeState.Paused => Window.PressPause,
                HomeState.Add => Window.AddDevice,
                _ => null,
            };
            if (second is null)
                return;
            var (home, port) = (Window.Home, Umbrapen.Port);
            second();
            pc.Judge.Test(
                Rule.SecondClickDoesNothing, Window.Home == home && Umbrapen.Port == port,
                $"It shows {Window.Home} after {home}");
        });

        // These two have the same one, "Connect iPad".
        static HomeState MainButton(HomeState home) => home == HomeState.Open ? HomeState.Idle : home;
    }

    /// <summary>The window said why no iPad can connect.</summary>
    private void Refused()
    {
        pc.Truth.PortClosed();
        pc.Truth.ClickEnded();
    }

    private void StopWaiting()
    {
        // Sometimes at once: the connection may not have looked since a pause or what came before.
        if (!OneIn(3))
            pc.Pass(DayClock.Second);
        LookAtTheButtons();
        if (Window.WaitingText is null)
            return;
        ClickTwice(() =>
        {
            Window.StopWaiting();
            pc.Truth.StoppedWaiting();
        });
    }

    private void ChangeASetting()
    {
        PutPencilsDown();
        var (umbrapen, pen) = (Umbrapen, Window.Pen);
        umbrapen.Click(() =>
        {
            switch (_random.Next(6))
            {
                case 0: pen.IsTapsOn = !pen.IsTapsOn; break;
                case 1: pen.IsToolsOn = !pen.IsToolsOn; break;
                case 2: pen.IsViewOn = !pen.IsViewOn; break;
                case 3: pen.IsOneFingerOn = !pen.IsOneFingerOn; break;
                case 4: pen.Reset(); break;
                default: pen.ChooseFeel(_random.GetItems([PenFeel.Soft, PenFeel.Normal, PenFeel.Firm, PenFeel.Custom], 1)[0]); break;
            }
        });
        var shown = new PenSettings(
            pen.Feel, pen.IsTapsOn, pen.IsToolsOn, pc.SavedSettings.Custom, pen.IsViewOn, pen.IsOneFingerOn);
        pc.Pass(SettleUs);
        if (umbrapen != Umbrapen)
            return;
        var isSaved = shown == pc.SavedSettings with { Custom = shown.Custom };
        Say(isSaved ? "and it is saved" : "but it isn't saved");
        // Whatever keeps the file: the disk is the real one, so a scanner on this PC can do it too.
        pc.Judge.Require(
            Rule.NothingSavedIsLost,
            isSaved || Window.SaveText is not null || pc.Clock.NowMicros < umbrapen.WindowBusyUntilUs,
            "The window doesn't say that a setting isn't saved");
    }

    private void Pause()
    {
        if (Drawing is { } ipad)
        {
            // Or most pauses would find nothing to lift.
            ipad.Pencil.Begin(200);
            pc.Pass(20 * Pc.StepUs);
            if (!IsUserFree)
                return;
        }

        Say(pc.Pen.IsDown ? "with the pen down" : "with the pen up");
        Umbrapen.Click(() =>
        {
            Window.SetPaused(true);
            pc.Truth.Paused();
        });
        // Sometimes so short that the port stays open.
        if (OneIn(3))
            pc.Pass(_random.Next(1, 60) * Pc.StepUs);
        else
            Wait(1, OneIn(4) ? 600 : 20);
        if (OneIn(2) && IsUserHere)
            GoOn();
    }

    private void GoOn() => ClickTwice(() =>
    {
        Window.SetPaused(false);
        pc.Truth.Resumed();
    });

    private void ReportAProblem()
    {
        Umbrapen.Click(Window.OpenReport);
        var text = Window.ProblemReport!.Text;
        pc.Judge.Require(Rule.PlainWords, text.Length > 0, "The report is empty");
        foreach (var ipad in pc.Ipads)
        {
            pc.Judge.Require(
                Rule.PlainWords, !text.Contains(ipad.Name, StringComparison.OrdinalIgnoreCase), "It has a name in it");
        }

        Umbrapen.Click(Window.CloseReport);
    }
}
