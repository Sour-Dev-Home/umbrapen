/// What the hand does on the iPad, to what the session sends: the Pencil's strokes, finger taps and the bar's buttons
/// (ADR 0013 and 0014). It follows web/src/page/main.ts.
///
/// The app calls, on the session's actor:
/// - `tick` every 4 ms while it is in front, beside the session's own. Forgotten: the PC lifts a still pen after 100 ms, no
///   tap is sent, and an end is sent once and not three times.
/// - `statusChanged` from the session's `onStatus`, every time and at once, wired before the first `connect` or `pair`.
///   Forgotten: undo and redo stay grey, and the eraser stays on through a pause. A new session is noticed all the same, at
///   the next touch or tick: no stroke goes on in it, and its quiet second counts from there.
/// - `interrupted` when it stops being active, before the session's `stop`, and when it is active again. Forgotten while the
///   timer runs: a pen whose lift got lost is held down on the PC for up to 10 s.
/// - `pencil`, `finger` and `bar` for every touch, by where it began, until it ends. An `id` is one touch's from its
///   beginning to its end, finger or Pencil, and another may have it later. A hover has one of its own that no touch has. A
///   `timestamp` is `UITouch.timestamp`, in seconds, on the clock of `SessionClock.touchUs`.
public final class DrawingInput {
    private let session: ClientSession
    /// The session that the strokes so far went to. Weak, because it holds keys.
    private weak var link: SessionLink?
    private var builder = FrameBuilder()
    private var taps = TapRecognizer()
    private var rules = BarRules()
    private var presses = BarPresses()
    /// Every touch that began on the bar, until it ends: it never draws or taps, wherever it slides.
    private var fromBar: Set<Int> = []
    /// The Pencil's contacts among them, and whether each still counts as touching. It doesn't after an interruption or a
    /// change of the connection, because its end may never come; it does again once it moves.
    private var penOnBar: [Int: Bool] = [:]
    private var isConnected = false
    /// From a "paused" until the next "connected".
    private var wasPaused = false

    public init(session: ClientSession) {
        self.session = session
    }

    // MARK: What the app shows

    /// Whether the next stroke erases.
    public var isEraserOn: Bool { builder.eraser }
    /// Whether the latest stroke erases, for the app's own lines.
    public var strokeErases: Bool { builder.strokeErases }
    /// It changes with each stroke, so that the app joins no line of one to the next.
    public var strokeNumber: UInt16 { builder.stroke }
    /// The buttons that light up. It changes with a touch, a status, an interruption, and nothing else.
    public var heldButtons: Set<BarButton> { presses.held }

    /// False for a button to show in grey: a press of it does nothing.
    public func isAvailable(_ button: BarButton) -> Bool {
        isConnected || !button.needsConnection
    }

    // MARK: What happens around it

    public func statusChanged(_ status: SessionStatus) {
        // The eraser may have been pressed during a pause, and the session doesn't say "paused" again.
        let isBack = status == .connected && wasPaused
        if status == .paused || status == .connected { wasPaused = status == .paused }
        if isBack || status.endsEraser { builder.eraser = false }
        if isConnected != (status == .connected) {
            isConnected.toggle()
            presses.connectionChanged()
            endBarContacts()
            quiet()
        }
        noticeSession()
    }

    /// Touches may have stopped arriving. An open stroke ends, and nothing that was held counts.
    public func interrupted() {
        endBarContacts()
        taps.interrupted(nowUs)
        rules.interrupted(nowUs)
        presses.dropAll()
        cancelStroke()
    }

    /// Sends what is due: repeats of a still pen, copies of an end, and a tap.
    public func tick() {
        noticeSession()
        builder.tick(nowUs)
        sendFrames()
        if let tap = taps.poll(nowUs) { session.sendTap(tap.kind, timeUs: tap.timeUs) }
    }

    // MARK: Touches

    /// The Pencil on the surface: a touch with what was coalesced into it, each once and oldest first, or a hover. Never
    /// predicted ones; they are dropped. False when nothing of it was used, so the app draws no line either.
    @discardableResult
    public func pencil(_ touches: [PencilTouch], id: Int) -> Bool {
        noticeSession()
        let touches = touches.filter { !$0.traits.contains(.predicted) }
        guard let first = touches.first else { return false }
        // Its end can come after the tip touched, and says nothing about the tip.
        if first.phase == .hover || first.phase == .leave, isTouching(besides: id) { return false }
        if first.phase == .down { beganOnSurface(id) }
        let isFromBar = fromBar.contains(id)
        for touch in touches {
            let timeUs = touchTimeUs(touch.timestamp, nowUs: nowUs)
            if isFromBar {
                slidOffBar(touch.phase, id: id, timeUs)
            } else {
                // Before the builder can refuse the samples: any Pencil on the glass rules out a tap.
                penContact(touch.phase, timeUs)
            }
        }
        let samples = touches.compactMap { $0.sample(on: session.surface(), nowUs: nowUs) }
        guard !isFromBar, !samples.isEmpty else { return false }
        let isTaken = builder.add(samples, nowUs: nowUs, id: id)
        sendFrames()
        return isTaken
    }

    /// A finger on the surface, in points.
    public func finger(_ phase: TouchPhase, id: Int, x: Double, y: Double, timestamp: Double) {
        noticeSession()
        if phase == .began { beganOnSurface(id) }
        guard !fromBar.contains(id) else {
            if phase == .ended || phase == .cancelled { endOnBar(id, .cancel, nowUs) }
            return
        }
        let timeUs = touchTimeUs(timestamp, nowUs: nowUs)
        switch phase {
        case .began: taps.down(id, x: x, y: y, timeUs: timeUs)
        case .moved: taps.move(id, x: x, y: y, timeUs: timeUs)
        case .ended: taps.up(id, x: x, y: y, timeUs: timeUs)
        case .cancelled: taps.cancel(id)
        }
    }

    /// A touch that began on the bar. `button` is the one under it now: nil beside the buttons, on the grip and off the bar.
    /// Gives the button that this touch has just pressed. The eraser, undo and redo are done then; the others are the app's.
    @discardableResult
    public func bar(
        _ phase: TouchPhase, id: Int, kind: TouchKind, on button: BarButton?, timestamp: Double
    ) -> BarButton? {
        noticeSession()
        let timeUs = touchTimeUs(timestamp, nowUs: nowUs)
        switch phase {
        case .began:
            // An older touch had this id, and its end was lost.
            presses.cancelled(id: id)
            fromBar.insert(id)
            // A palm that lands beside the Pencil doesn't undo the Pencil's press.
            if let button, isAvailable(button), rules.allows(kind, timeUs: timeUs) {
                presses.began(button, id: id, kind: kind)
            }
            if kind == .pencil { beganOnBar(id, timeUs) }
        case .moved:
            presses.moved(id: id, on: button)
            if kind == .pencil { movedOnBar(id, timeUs) }
        case .ended:
            // Asked before the Pencil's own lift is noted.
            let isAllowed = rules.allows(kind, timeUs: timeUs)
            let pressed = presses.ended(id: id, on: button)
            endOnBar(id, .up, timeUs)
            guard isAllowed, let pressed, press(pressed, timeUs) else { return nil }
            return pressed
        case .cancelled:
            endOnBar(id, .cancel, timeUs)
        }
        return nil
    }

    /// A press without a touch, by a screen reader or a keyboard. False when the button can't be pressed now. The app does
    /// what `clearLines` and `fold` mean, as with `bar`.
    @discardableResult
    public func activate(_ button: BarButton, timestamp: Double) -> Bool {
        press(button, touchTimeUs(timestamp, nowUs: nowUs))
    }

    // MARK: Parts

    private var nowUs: UInt64 { session.clock.touchUs }

    /// A stroke begun before a new session doesn't go on in it.
    private func noticeSession() {
        guard let new = session.inputLink, new !== link else { return }
        link = new
        builder.abandon()
        quiet()
    }

    /// The connection changed. A Pencil that rests still sends nothing, so it may be forgotten now.
    private func quiet() {
        rules.quiet(nowUs)
        taps.quiet(nowUs)
    }

    /// Whether the Pencil's tip is down with another id, on the surface or on the bar.
    private func isTouching(besides id: Int) -> Bool {
        if let open = builder.openId, open != id { return true }
        return penOnBar.contains { $0.key != id && $0.value }
    }

    /// A touch that begins on the surface isn't the bar's, whatever its id: an older one had it, and its end was lost.
    private func beganOnSurface(_ id: Int) {
        fromBar.remove(id)
        presses.cancelled(id: id)
    }

    private func press(_ button: BarButton, _ timeUs: UInt64) -> Bool {
        guard isAvailable(button) else { return false }
        switch button {
        case .eraser: builder.eraser.toggle()
        case .undo: session.sendTool(.undo, timeUs: timeUs)
        case .redo: session.sendTool(.redo, timeUs: timeUs)
        case .clearLines, .fold: break
        }
        return true
    }

    /// The frames are taken first: a connection that breaks inside a send comes back into `statusChanged`.
    private func sendFrames() {
        for out in builder.takeFrames() { _ = session.send(out.frame, endsStroke: out.endsStroke) }
    }

    private func cancelStroke() {
        builder.cancel(nowUs)
        sendFrames()
    }

    /// Every contact of the Pencil, on the surface or on the bar: fingers then neither press nor tap.
    private func penContact(_ phase: PenPhase, _ timeUs: UInt64) {
        // It is down anew, so nothing more of an older contact counts, not even a late lift.
        if phase == .down { penOnBar = [:] }
        rules.pen(phase, timeUs: timeUs)
        taps.pen(phase, timeUs: timeUs)
        if phase == .down || phase == .move { presses.dropFingers() }
    }

    private func beganOnBar(_ id: Int, _ timeUs: UInt64) {
        penContact(.down, timeUs)
        penOnBar[id] = true
        // As a new down on the surface does: a stroke still open lost its end.
        cancelStroke()
    }

    private func movedOnBar(_ id: Int, _ timeUs: UInt64) {
        penContact(.move, timeUs)
        penOnBar[id] = true
    }

    private func endOnBar(_ id: Int, _ phase: PenPhase, _ timeUs: UInt64) {
        fromBar.remove(id)
        presses.cancelled(id: id)
        if penOnBar.removeValue(forKey: id) != nil { penContact(phase, timeUs) }
    }

    /// The surface was told of a Pencil that began on the bar.
    private func slidOffBar(_ phase: PenPhase, id: Int, _ timeUs: UInt64) {
        switch phase {
        case .move: movedOnBar(id, timeUs)
        case .up, .cancel: endOnBar(id, phase, timeUs)
        case .down, .hover, .leave: break
        }
    }

    private func endBarContacts() {
        guard penOnBar.values.contains(true) else { return }
        penOnBar = penOnBar.mapValues { _ in false }
        penContact(.cancel, nowUs)
    }
}

extension SessionStatus {
    /// Whether it turns the eraser off: a pause, or an end after which only the user connects again. A connection that comes
    /// back by itself keeps it, and so does one that the PC ended, because the app goes on trying.
    fileprivate var endsEraser: Bool {
        switch self {
        case .paused, .refused, .noAnswer, .keyNotStored, .keyNotReadable, .keyNotDeleted, .removed, .notPaired: true
        case .connecting, .waitingForApproval, .connected, .lost, .unreachable, .busy, .backSoon, .ended,
            .updateRequired, .codeAlreadyUsed:
            false
        }
    }
}
