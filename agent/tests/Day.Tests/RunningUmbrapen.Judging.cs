using Umbrapen.App;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Day.Tests;

/// <summary>What this run of Umbrapen does, held against <see cref="Truth"/>.</summary>
internal sealed partial class RunningUmbrapen
{
    // The watchdog looks every 10 ms (spec-v0 §6, Pen), and so does the day.
    private const long ContactUs = (100 + 10) * DayClock.Ms;
    private const long RangeUs = (250 + 10) * DayClock.Ms;

    // Input more than 250 ms old is dropped, and the PC's estimate of the iPad's clock can be off by as much (§5).
    private const long OldestInputUs = 500 * DayClock.Ms;
    private const long SurelyTakenUs = 100 * DayClock.Ms;

    // A connection that was asked for may wait for the PC's unlock, a second, and then for the next look, another.
    private const long OpensWithinUs = 3 * DayClock.Second;

    private Packet? _delivering;

    // Whose touch waits for its time (ADR 0014, "The hover before a touch"). The pen's own tick sends it.
    private Packet? _waiting;
    private NetworkAdapter? _portPlace;
    private long? _neededSinceUs;
    private bool _hasSaidWhy;
    private long _touchUs = long.MinValue / 2;
    private long _nearUs = long.MinValue / 2;
    private bool _wasDown;

    /// <summary>Whether a stroke that begins now must be drawn.</summary>
    public bool IsReadyFor(Ipad ipad) =>
        ipad.Visit is { IsWorking: true, IsOver: false, Line: { IsStalled: false, IsCut: false } } visit
        && visit == _pc.Truth.Current && visit.View == View && !_pc.Truth.IsPaused && _pc.Truth.HeldTicks == 0
        && !_pc.Truth.HaveTicksStopped && Server.Status.Pairing is PairingStep.None or PairingStep.Code
        && _pc.Pen.Refusals == 0 && _pc.Place.Listens == Port;

    /// <summary>Something is about to touch, hover or press a key.</summary>
    public void JudgeMovement(string what)
    {
        var (truth, judge) = (_pc.Truth, _pc.Judge);
        if (_delivering is not { } packet)
        {
            judge.Broke(Rule.OnlyALiveSessionMoves, $"{what} moved by itself");
            return;
        }

        judge.Require(Rule.OnlyPairedKeys, truth.IsPaired(packet.Visit.Id), $"{what} moved for a key that isn't paired");
        judge.Require(
            Rule.OnlyALiveSessionMoves, packet.Visit == truth.Current && truth.IsConnected,
            $"{what} moved for a session that is over");
        judge.Require(Rule.UpWhilePaused, !truth.IsPaused, $"{what} moved");
        judge.Require(
            // One that waits was taken a moment ago, when the ticks still came.
            Rule.UpWhileLocked, truth.HeldTicks == 0 && (!truth.HaveTicksStopped || packet == _waiting),
            $"{what} moved, {truth.HeldTicks} ticks too early");
        judge.Require(
            Rule.NothingDuringAQuestion, Server.Status.Pairing is PairingStep.None or PairingStep.Code,
            $"{what} moved");
    }

    /// <summary>
    /// Keeps the packet that began the touch that waits. A later one of the same stroke doesn't take its place.
    /// </summary>
    private void NoteWaiting(Packet packet)
    {
        if (!_pen.HoldsTouch)
            _waiting = null;
        else if (_waiting is null || (StrokeOf(packet) is { } stroke && stroke != StrokeOf(_waiting)))
            _waiting = packet;

        static ushort? StrokeOf(Packet packet) => (packet.What as Message.PenFrame)?.Stroke;
    }

    /// <summary>The pen moves by itself only for a touch that waits, and every rule still holds for that one.</summary>
    private void TickPen()
    {
        _delivering = _waiting;
        try
        {
            _pen.Tick();
        }
        finally
        {
            _delivering = null;
            if (!_pen.HoldsTouch)
                _waiting = null;
        }
    }

    private void TellTick() => _pc.Truth.Tick(_pc.IsOpen);

    /// <summary>What a packet has changed.</summary>
    private void Learn(Packet packet, ServerStatus before, byte[]? answer)
    {
        var (truth, visit, nowUs) = (_pc.Truth, packet.Visit, _pc.Clock.NowMicros);
        if (packet.What is Message.PairingKeyAck ack && Convert.ToHexString(ack.KeyId.Span) is var id
            && !truth.Keys.ContainsKey(id))
        {
            truth.Acknowledged(id);
        }

        if (IsDying || truth.IsPaused)
            return;
        var after = Server.Status;
        if (packet.What is null)
            JudgeHandshake(visit, answer);
        if (after.Sessions != before.Sessions)
            JudgeNewSession(visit);
        if (after.Pairing == PairingStep.Question && before.Pairing != PairingStep.Question)
            truth.CodeUsed();
        if (!visit.IsOver)
            truth.Heard(packet);
        if (visit != truth.Current || packet.What is not Message.PenFrame frame || nowUs - packet.SentUs > OldestInputUs)
            return;
        if (after.Pairing is PairingStep.Question or PairingStep.Saving)
        {
            _pc.Judge.Saw(Rule.NothingDuringAQuestion);
            visit.TakenStroke = null;
        }

        _nearUs = nowUs;
        if (frame.Real.Span[^1].Phase is not (PenPhase.Down or PenPhase.Move))
            return;
        _touchUs = nowUs;
        // Not one that may have been too old for the PC.
        if (truth.IsPenFree && after.Pairing is PairingStep.None or PairingStep.Code && nowUs - packet.SentUs < SurelyTakenUs)
            visit.TakenStroke = frame.Stroke;
    }

    private void JudgeHandshake(Visit visit, byte[]? answer)
    {
        var isKnown = !visit.IsForged && (_pc.Truth.IsPaired(visit.Id)
            || (visit.Id == _pc.Truth.CodeId && (_pc.Truth.IsCodeAlive || answer?[0] == (byte)PacketKind.Refused)));
        if (isKnown)
            return;
        _pc.Judge.Test(
            Rule.OnlyPairedKeys, answer is null,
            $"A key that is {_pc.Truth.Keys.GetValueOrDefault(visit.Id, KeyState.Gone)} got an answer");
    }

    private void JudgeNewSession(Visit visit)
    {
        var truth = _pc.Truth;
        _pc.Judge.Require(
            Rule.OneSession, !truth.IsConnected || truth.Current!.Id == visit.Id, "Another iPad took the pen");
        _pc.Judge.Require(Rule.OnlyPairedKeys, truth.IsPaired(visit.Id), "A key that isn't paired got a session");
        var nowUs = _pc.Clock.NowMicros;
        (visit.HeardUs, visit.AnsweredUs) = (nowUs, nowUs);
        truth.Connected(visit);
    }

    private void JudgePen()
    {
        var (truth, judge, pen, nowUs) = (_pc.Truth, _pc.Judge, _pc.Pen, _pc.Clock.NowMicros);
        var isSilent = nowUs - _touchUs > ContactUs;
        var rule = truth.IsPaused ? Rule.UpWhilePaused
            : truth.HeldTicks > 0 ? Rule.UpWhileLocked
            : isSilent ? Rule.UpInSilence
            : !truth.IsConnected ? Rule.UpWhenAlone
            : null;
        if (pen.IsDown && rule is not null)
            judge.Broke(rule, $"It is down {(nowUs - _touchUs) / DayClock.Ms} ms after the last touch");
        else if (pen.IsInRange && nowUs - _nearUs > RangeUs)
            judge.Broke(Rule.UpInSilence, $"It hovers {(nowUs - _nearUs) / DayClock.Ms} ms after the last frame");
        else if (_wasDown && !pen.IsDown && (rule is not null || nowUs - _touchUs >= ContactUs - Pc.StepUs))
            judge.Saw(rule ?? Rule.UpInSilence);
        _wasDown = pen.IsDown;
    }

    private void JudgeSession()
    {
        var (truth, connected) = (_pc.Truth, Server.Status.ConnectedKeyId);
        var id = connected is null ? null : Convert.ToHexString(connected);
        _pc.Judge.Require(
            Rule.OneSession, id == (truth.IsConnected ? truth.Current!.Id : null),
            id is null ? "The PC ended a session that goes on" : "The PC holds on to a session that is over");
        _pc.Judge.Require(Rule.OneUndoForATap, !Keyboard.IsAnyDown, "A key is still down after a tick");
    }

    /// <summary>The connection's look, once a second, and whether the port is as it must be after it.</summary>
    private void LookAtNetwork()
    {
        var (truth, judge, was, wasNeeded) = (_pc.Truth, _pc.Judge, Port, _pc.Truth.NeedsPort);
        var needs = wasNeeded ? truth.Needs : "";
        var visit = truth.IsConnected ? truth.Current : null;
        _hasSaidWhy = false;
        _connection.Tick();
        if (visit is { IsTooLate: true })
            judge.Test(Rule.NobodyStaysAfterTheUserLeft, visit.IsOver, "It is still connected");
        if (visit is { MayBeSentAway: true, IsOver: true })
            truth.IpadWasCut();
        truth.Looked();
        if (Port is not null)
        {
            judge.Require(
                Rule.PortOnlyWhereAllowed, Port == _pc.Place.Listens && !truth.IsPaused,
                $"It is still open {_pc.Place.Name}, paused {truth.IsPaused}");
            judge.Require(
                Rule.PortOnlyWhereAllowed,
                !truth.IsClickOpen || truth.ClickPlace is null || truth.ClickPlace == Port,
                "It is open in another network than the one of the click");
            judge.Require(Rule.PortOnlyWhileNeeded, truth.MayNeedPort, truth.MayNeedPort ? "" : truth.Needs);
        }
        else if (was is not null)
        {
            judge.Saw(was == _pc.Place.Listens ? Rule.PortOnlyWhileNeeded : Rule.PortOnlyWhereAllowed);
            judge.Require(
                Rule.PortStaysWhileNeeded, !wasNeeded || _hasSaidWhy || was != _pc.Place.Listens,
                $"It closed: {needs}");
        }

        // What the window says must be so too, but it isn't asked while its thread waits.
        var isSaid = Window.Home == HomeState.Waiting && truth.IsPenFree && _pc.Clock.NowMicros >= WindowBusyUntilUs;
        if (Port is not null || !(truth.NeedsPort || isSaid))
        {
            if (Port is not null && truth.NeedsPort && !truth.IsConnected)
                judge.Saw(Rule.PortStaysWhileNeeded);
            _neededSinceUs = null;
            return;
        }

        _neededSinceUs ??= _pc.Clock.NowMicros;
        judge.Require(
            Rule.PortStaysWhileNeeded, _pc.Clock.NowMicros - _neededSinceUs <= OpensWithinUs || truth.HeldTicks > 0,
            "It didn't open");
    }

    /// <summary>The connection says why no iPad can connect.</summary>
    private void HearLost(ConnectionProblem problem)
    {
        var clicked = _pc.Truth.IsClickOpen ? _pc.Truth.ClickPlace : null;
        var hasMoved = (_portPlace is not null && _portPlace != _pc.Place.Listens)
            || (clicked is not null && clicked != _pc.Place.Listens);
        _pc.Judge.Require(
            Rule.PortStaysWhileNeeded, _pc.IsInTheWay || hasMoved, $"It says {problem} {_pc.Place.Name}");
        _pc.Truth.PortClosed();
        // The window says it in a moment.
        _pc.Truth.ClickEnded();
        _hasSaidWhy = true;
        _posted.Enqueue(() => Window.Explain(problem));
    }

    /// <summary>What was saved is in the files that this run began with, and what was removed isn't.</summary>
    private void JudgeDevices()
    {
        var (truth, judge) = (_pc.Truth, _pc.Judge);
        judge.Require(Rule.NothingSavedIsLost, !_store.WasUnreadable, "The list of iPads can't be read");
        var listed = _store.Devices.Select(device => Convert.ToHexString(device.KeyId.Span)).ToHashSet();
        foreach (var (id, state) in truth.Keys.ToList())
        {
            if (state == KeyState.Saved)
                judge.Test(Rule.NothingSavedIsLost, listed.Contains(id), "A paired iPad is gone");
            else if (state == KeyState.Gone)
                judge.Test(Rule.RemovedStaysRemoved, !listed.Contains(id), "A removed iPad is back");
            else
                truth.Keys[id] = listed.Contains(id) ? KeyState.Saved : KeyState.Gone;
        }

        judge.Require(Rule.RemovedStaysRemoved, listed.All(truth.Keys.ContainsKey), "An iPad that nobody paired");
        // The wait for them begins with what is on the disk.
        truth.Started(_pc.IsOpen);
    }

    private void JudgeSettings()
    {
        var found = SettingsFile.Read(_pc.Disk.Settings, out _);
        var isAsSaved = found == _pc.SavedSettings || found == _pc.SettingsBeingSaved;
        _pc.Judge.Require(
            Rule.NothingSavedIsLost, !Window.Pen.WasUnreadable && isAsSaved, "The pen settings aren't the saved ones");
        (_pc.SavedSettings, _pc.SettingsBeingSaved) = (found, null);
    }
}
