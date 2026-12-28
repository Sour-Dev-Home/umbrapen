using System.ComponentModel;
using System.Text.RegularExpressions;
using Umbrapen.App;
using Umbrapen.Session.Pairing;

namespace Umbrapen.Day.Tests;

/// <summary>What the window says, held against <see cref="Truth"/>.</summary>
internal sealed partial class RunningUmbrapen
{
    // What the window had to show at the last look.
    private string _shown = "";

    private void JudgeWindow()
    {
        var (truth, window) = (_pc.Truth, Window);
        FindOutAboutNewKeys();
        Require(window.IsPaused == truth.IsPaused, $"Paused: {window.IsPaused}");
        string[] paired = [.. truth.Keys.Where(key => key.Value == KeyState.Saved).Select(key => key.Key)];
        Require(
            window.Devices.Select(device => Convert.ToHexString(device.KeyId.Span)).SequenceEqual(paired),
            $"The list has {window.Devices.Count} iPads, and {paired.Length} are paired");
        Require((window.Page == WindowPage.Code) == (window.CodeText is not null), $"Its code is on {window.Page}");
        Require(
            window.Page != WindowPage.Question || Server.Status.Pairing == PairingStep.Question,
            "It asks, and nobody waits for the answer");
        // A session that has just run out is found at the next tick, and the window may be refreshed before that.
        var isEdge = truth.Current is { IsOver: false } current && truth.IsSilent(current, 0);
        if (isEdge || truth.HaveTicksStopped)
            return;
        var connected = truth.IsConnected && !truth.IsPaused;
        Require(window.IsConnected == connected, $"Connected: {window.IsConnected}");
        HomeState? home = truth.IsPaused ? HomeState.Paused
            : connected ? HomeState.Connected
            : paired.Length == 0 ? HomeState.Add
            : null;
        Require(home is null || window.Home == home, $"It shows {window.Home} instead of {home}");
        if (home is null)
            JudgeClick();
        Require(window.Home != HomeState.Open || Port is not null, "It waits for an iPad with a closed port");
        // Only a change can show that the window follows.
        var shown = $"{home} {string.Join(' ', paired)}";
        if (shown != _shown)
            _pc.Judge.Saw(Rule.WindowSaysTheState);
        _shown = shown;
        Require(
            window.HomeTitle != "Ready to draw" || (connected && window.PenOffText is null),
            "It says that the pen is ready");
        Require(window.KeptOutText is null || !truth.IsPaused, "Paused, it says what keeps an iPad out");
        Require(
            window.KeptOutText != ProblemTexts.FromOutside || _hasTurnedAway,
            "It says that somebody was turned away, and nobody was");
        Require(!_pc.IsOpen || truth.HeldTicks > 10 || window.PenOffText is null, "It says that the pen is off");
    }

    /// <summary>
    /// After "Connect iPad" the window waits, until an iPad comes, the user ends it, or the window says that it stopped.
    /// </summary>
    private void JudgeClick()
    {
        var (truth, isWaiting) = (_pc.Truth, Window.Home == HomeState.Waiting);
        if (!truth.IsClickOpen)
        {
            // Without a click it waits for an iPad that was here, with the port open and no code.
            Require(
                !isWaiting || truth.HasClickJustEnded || (Port is not null && truth.MayAwaitAnIPad),
                "It waits, and nobody asked for it, nor was an iPad just here");
            Require(
                Window.HomeTitle != "Stopped waiting" || !truth.HasIpadComeSinceClick,
                "It says that it stopped waiting, and an iPad has come since the click");
            return;
        }

        // Over, but the port is still open for an iPad that has only just gone. The window says it after that.
        if (Window.Home is HomeState.Open or HomeState.Waiting && truth.MayStopWaiting)
            return;
        if (isWaiting)
        {
            if (!truth.IsPenFree)
                _pc.Judge.Saw(Rule.NoClickIsForgotten);
            return;
        }

        // After a visit so short that the connection never saw it, there is nothing left to say.
        _pc.Judge.Test(
            Rule.NoClickIsForgotten,
            truth.MayStopWaiting && (Window.HomeTitle == "Stopped waiting") != truth.HasIpadComeSinceClick,
            $"It shows \"{Window.HomeTitle}\", an iPad has come: {truth.HasIpadComeSinceClick}");
        truth.ClickEnded();
    }

    private void Require(bool holds, string detail) => _pc.Judge.Require(Rule.WindowSaysTheState, holds, detail);

    /// <summary>
    /// The user sees on the list whether an iPad that never heard the end of its pairing is paired. Before the end
    /// nobody knows.
    /// </summary>
    private void FindOutAboutNewKeys()
    {
        foreach (var id in _pc.Truth.Keys.Where(key => key.Value == KeyState.Unsure).Select(key => key.Key).ToList())
        {
            var isListed = Window.Devices.Any(device => Convert.ToHexString(device.KeyId.Span) == id);
            _pc.Truth.Keys[id] = isListed ? KeyState.Saved : KeyState.Gone;
        }

        if (!_pc.Truth.HasDevices)
            _pc.Truth.ClickEnded();
    }

    /// <summary>Reads each text of the window again whenever it changes, as somebody at the PC does.</summary>
    private void ReadEveryText()
    {
        foreach (var part in new INotifyPropertyChanged[] { Window, Window.Pen, Window.ProblemReport! })
        {
            foreach (var text in part.GetType().GetProperties().Where(one => one.PropertyType == typeof(string)))
                Look(part, text.Name);
            part.PropertyChanged += (_, changed) => Look(part, changed.PropertyName);
        }

        void Look(INotifyPropertyChanged part, string? name)
        {
            // The code itself holds the address, and nothing else may.
            if (name is null or nameof(WindowModel.CodeText)
                || part.GetType().GetProperty(name)?.GetValue(part) is not string text)
            {
                return;
            }

            _pc.Judge.Test(Rule.PlainWords, !Odd().IsMatch(text), $"{name} is \"{text}\"");
        }
    }

    // A line of a stack trace, an exception's name, JSON, a file's or a web address, an IPv4 address.
    [GeneratedRegex("""
        \bat [\w.<>]+\(|\w+Exception\b|[{}]|"\w+":|\b[A-Za-z]:\\|://|\b\d{1,3}(\.\d{1,3}){3}\b
        """, RegexOptions.CultureInvariant)]
    private static partial Regex Odd();
}
