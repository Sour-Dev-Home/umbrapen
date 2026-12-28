/// What the hand does on the iPad, to what the session sends: the Pencil's strokes, finger taps, fingers that move the view,
/// and the bar's buttons (ADR 0013 and 0014). It follows web/src/page/main.ts. One to a session, which tells it of the view
/// and of the surface's size by itself.
///
/// The app calls, on the session's actor:
/// - `tick` every 4 ms while it is in front, beside the session's own. Forgotten: the PC lifts a still pen after 100 ms, no
///   tap is sent, the PC never hears of a moved view, and an end is sent once and not three times.
/// - `statusChanged` from the session's `onStatus`, every time and at once, wired before the first `connect` or `pair`.
///   Forgotten: undo and redo stay grey, and the eraser stays on through a pause. A new session is noticed all the same, at
///   the next touch or tick: no stroke goes on in it, and its quiet second counts from there.
/// - `interrupted` when it stops being active, before the session's `suspend`, and when it is active again. Forgotten while the
///   timer runs: a pen whose lift got lost is held down on the PC for up to 10 s.
/// - `pencil`, `finger` and `bar` for every touch, by where it began, until it ends. An `id` is one touch's from its
///   beginning to its end, finger or Pencil, and another may have it later. A hover has one of its own that no touch has. A
///   `timestamp` is `UITouch.timestamp`, in seconds, on the clock of `SessionClock.touchUs`.
/// - `finger` with how wide the touch is, `contactPt`. Always 0, NaN or negative: every touch counts as narrow, so a palm
///   that slides moves the view, and nothing says so.
///
/// While the Pencil touches, fingers do nothing. If its end gets lost, or it lies still without an event, they can press the
/// bar again after 10 s, but tap and move the view only after its next event, `interrupted` or a new session.
///
/// After each of these calls, and in the session's `onView`, it shows what "What the app shows" below says.
public final class DrawingInput {
    private let session: ClientSession
    /// The session that the strokes so far went to. Weak, because it holds keys.
    private weak var link: SessionLink?
    private var builder = FrameBuilder()
    private var taps = TapRecognizer()
    private var rules = BarRules()
    private var presses = BarPresses()
    private var view = FingerView()
    /// The surface has another size, and the session hasn't looked at it since.
    private var isSizeNew = false
    /// Every touch that began on the bar, until it ends: it never draws, taps or moves the view, wherever it slides.
    private var fromBar: Set<Int> = []
    /// The Pencil's contacts among them, and whether each still counts as touching. It doesn't after an interruption, a
    /// change of the connection or a long silence, because its end may never come; it does again once it moves.
    private var penOnBar: [Int: Bool] = [:]
    /// When the Pencil's contact, on the surface or on the bar, was last heard of. Nil while nothing touches,
    /// and once it was silent for too long.
    private var penHeardUs: UInt64?
    /// The Pencil was silent for so long that the bar works again. Taps and the view are still blocked.
    private var isPenSilent = false
    /// The Pencil's contact on the surface that moves the view, until it ends. Also when "Move" was turned off meanwhile: the
    /// PC never gets the rest of it.
    private var movingId: Int?
    private var isConnected = false
    /// From a "paused" until the next "connected".
    private var wasPaused = false

    public init(session: ClientSession) {
        self.session = session
        session.inputHearsView = { [weak self] in self?.viewTold($0) }
        if let told = session.toldView { viewTold(told) }
    }

    // MARK: What the app shows

    /// Whether the next stroke erases.
    public var isEraserOn: Bool { builder.eraser }
    /// Whether the next touch of the Pencil moves the view and draws nothing. Never together with the eraser: a press of one
    /// turns the other off. It also turns off by itself, with the session's `onView`, when `isAvailable(.move)` becomes false.
    public var isMoveOn: Bool { view.isMoveOn }
    /// Whether the latest stroke erases, for the app's own lines.
    public var strokeErases: Bool { builder.strokeErases }
    /// It changes with each stroke, so that the app joins no line of one to the next.
    public var strokeNumber: UInt16 { builder.stroke }
    /// The buttons that light up. It changes with a touch, a status, a view, an interruption, and with a tick when a button
    /// turned grey under its press. "Move" and the eraser light up while they are on too: `isMoveOn`, `isEraserOn`.
    public var heldButtons: Set<BarButton> { presses.held }
    /// The part of the PC's monitor to show, at `box(on:)` of the surface and nothing beside it. While fingers move it, that is
    /// what they ask for. A picture lies where `place(ofPixelX:y:on:)` puts its corners. Nil without a session.
    ///
    /// A zoom button, "Recenter" and a tap with "Move" change it in one jump. An app that eases there keeps the part it drew
    /// last and goes from that one to this one.
    public var shownPart: MonitorPart? { view.shownPart }
    /// Whether the user has asked the iPad for less motion. The app sets it at the start and whenever that changes. The view
    /// then doesn't glide on after a fast swipe. Forgotten: it glides for everyone.
    public var reducesMotion: Bool {
        get { view.isMotionReduced }
        set { view.isMotionReduced = newValue }
    }
    /// What fingers may do on this iPad. The app sets it at the start and whenever the user changes it, also in the middle of
    /// a touch: a gesture then ends where it is, a glide too, and what is down counts again once all fingers have lifted. It
    /// outlasts a session. The app goes on passing every touch: one that it holds back is missing where a resting hand is told
    /// from a finger. Forgotten: only the PC's switches count.
    public var fingerSwitches = FingerSwitches() {
        didSet {
            if fingerSwitches.undoAndRedo != oldValue.undoAndRedo { taps.drop() }
            view.allowHere(fingerSwitches, nowUs)
        }
    }
    /// Whether the PC hasn't confirmed `shownPart` yet: the app may draw an outline around it until then. The pen still draws
    /// in the PC's own view, so a touch of the Pencil brings that back.
    public var isPartUnanswered: Bool { view.isUnanswered }
    /// It changes when the PC's view is another part, or the surface has another size. The app then clears its own lines,
    /// because they lie elsewhere on the monitor now.
    public var linesPlace: Int { view.linesPlace }

    /// False for a button to show in grey: a press of it does nothing. "Recenter" is hidden instead, also on a folded bar. It
    /// is there while the PC's view isn't where the session began. The zoom buttons are grey at their limit and when the PC
    /// lets two fingers move nothing, "Move" when it lets no finger, and all three without a view.
    public func isAvailable(_ button: BarButton) -> Bool {
        switch button {
        case .recenter: !view.isAtStart
        case .zoomIn, .zoomOut: view.canZoom(closer: button == .zoomIn)
        case .move: view.canMove
        case .eraser, .undo, .redo, .clearLines, .fold: isConnected || !button.needsConnection
        }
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
        view.interrupted(nowUs)
        penHeardUs = nil
        isPenSilent = false
        rules.interrupted(nowUs)
        presses.dropAll()
        cancelStroke()
    }

    /// Sends what is due: repeats of a still pen, copies of an end, a wish for another view, and a tap. After a fast swipe it
    /// also lets `shownPart` glide on.
    public func tick() {
        notice()
        freeBarFromSilentPencil()
        builder.tick(nowUs)
        sendFrames()
        sendWish()
        if let tap = taps.poll(nowUs), fingerSwitches.undoAndRedo { session.sendTap(tap.kind, timeUs: tap.timeUs) }
    }

    // MARK: Touches

    /// The Pencil on the surface: a touch with what was coalesced into it, all of one event in one call, each once and oldest
    /// first, or a hover. Of several that began, the later ones count as moves. Never predicted ones; they are dropped. False
    /// when the PC gets nothing of it, also because it moves the view, so the app draws no line either.
    @discardableResult
    public func pencil(_ touches: [PencilTouch], id: Int) -> Bool {
        notice()
        let touches = touches.filter { !$0.traits.contains(.predicted) }.beganOnce()
        guard let first = touches.first else { return false }
        // Its end can come after the tip touched, and says nothing about the tip.
        if first.phase == .hover || first.phase == .leave, isTouching(besides: id) { return false }
        if first.phase == .down { beganOnSurface(id) }
        let isFromBar = fromBar.contains(id)
        let isKnownDrag = movingId == id && first.phase != .down
        let isMove = !isFromBar && isForMove(first.phase, id: id)
        for touch in touches {
            let timeUs = touchTimeUs(touch.timestamp, nowUs: nowUs)
            if isFromBar {
                slidOffBar(touch.phase, id: id, timeUs)
            } else {
                // Before the builder can refuse the samples: any Pencil on the glass rules out a tap.
                penContact(touch.phase, timeUs, draws: !isMove)
            }
        }
        if isMove {
            moveView(touches, isKnown: isKnownDrag)
            return false
        }
        let samples = touches.compactMap { $0.sample(on: session.surface(), nowUs: nowUs) }
        guard !isFromBar, !samples.isEmpty else { return false }
        let isTaken = builder.add(samples, nowUs: nowUs, id: id)
        // With the app's own feel a pressure of 0 draws nothing (ADR 0017). With the PC's curve it can (spec-v0 §4, rule 9).
        let canZeroDraw = !session.capabilities.contains(.ownPenFeel)
        let last = samples.last { ($0.phase == .down || $0.phase == .move) && ($0.pressure01 > 0 || canZeroDraw) }
        if isTaken, let last {
            view.drew(atX: Double(last.x), y: Double(last.y))
        }
        sendFrames()
        return isTaken
    }

    /// A finger on the surface, in points. `contactPt` is how wide the touch is, its longer side: a wide one alone may be a
    /// palm, and moves no view. That is twice `UITouch.majorRadius` [NEEDS VERIFICATION]. 0, NaN or a negative width counts as narrow.
    public func finger(
        _ phase: TouchPhase, id: Int, x: Double, y: Double, contactPt: Double, timestamp: Double
    ) {
        notice()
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
        // The same touches as the taps hear, so that none is both.
        view.finger(phase, id: id, x: x, y: y, contactPt: contactPt, timeUs: timeUs, nowUs: nowUs)
    }

    /// A touch that began on the bar. `button` is the one under it now: nil beside the buttons, on the grip and off the bar.
    /// Gives the button that this touch has just pressed. `clearLines` and `fold` are the app's to do; the others are done.
    @discardableResult
    public func bar(
        _ phase: TouchPhase, id: Int, kind: TouchKind, on button: BarButton?, timestamp: Double
    ) -> BarButton? {
        notice()
        let timeUs = touchTimeUs(timestamp, nowUs: nowUs)
        switch phase {
        case .began:
            // An older touch had this id, and its end was lost.
            presses.cancelled(id: id)
            fromBar.insert(id)
            view.landed(nowUs)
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
        notice()
        return press(button, touchTimeUs(timestamp, nowUs: nowUs))
    }

    // MARK: Parts

    private var nowUs: UInt64 { session.clock.touchUs }

    /// Before anything is made of a touch or of the time: whether the iPad was turned, and whether the session is another.
    private func notice() {
        noticeSize()
        if isSizeNew {
            isSizeNew = false
            // At once: the PC maps what comes next with the size it knows.
            session.tick()
        }
        noticeSession()
        presses.keep(where: isAvailable)
    }

    private func noticeSize() {
        let surface = session.surface()
        if view.resized(surface) { isSizeNew = true }
    }

    /// The session has another view, or none any more.
    private func viewTold(_ told: ShownView?) {
        // The start is that of the surface as it is now.
        noticeSize()
        view.told(told, by: session.devices.current?.keys.keyId)
        presses.keep(where: isAvailable)
    }

    /// A stroke begun before a new session doesn't go on in it.
    private func noticeSession() {
        guard let new = session.inputLink, new !== link else { return }
        link = new
        builder.abandon()
        // Its end may never come. The quiet second covers one that still rests there.
        if isPenSilent { penContact(.cancel, nowUs) }
        quiet()
    }

    /// The connection changed. A Pencil that rests still sends nothing, so it may be forgotten now.
    private func quiet() {
        rules.quiet(nowUs)
        taps.quiet(nowUs)
        view.quiet(nowUs)
    }

    /// Whether the Pencil's tip is down with another id, on the surface or on the bar.
    private func isTouching(besides id: Int) -> Bool {
        if let open = builder.openId, open != id { return true }
        // Not after a silence or an interruption, because its end may never come.
        if let movingId, movingId != id, penHeardUs != nil { return true }
        return penOnBar.contains { $0.key != id && $0.value }
    }

    /// A touch that begins on the surface isn't the bar's, whatever its id: an older one had it, and its end was lost.
    private func beganOnSurface(_ id: Int) {
        fromBar.remove(id)
        presses.cancelled(id: id)
    }

    /// Whether these samples of the Pencil on the surface are for the tool "Move", and the PC gets none of them. As with the
    /// eraser, a contact keeps the tool that it began with.
    private func isForMove(_ phase: PenPhase, id: Int) -> Bool {
        switch phase {
        case .down:
            endDrag()
            // A stroke still open lost its end, and nothing after this would lift the pen.
            if view.isMoveOn { cancelStroke() }
            if view.isMoveOn { movingId = id }
        case .move:
            // No open stroke goes on with it, and the PC must not get a new one.
            if view.isMoveOn, movingId != id, builder.openId == nil {
                endDrag()
                movingId = id
            }
        case .hover, .leave:
            // A drag of another touch was silent for long: its end was lost.
            if movingId != id { endDrag() }
            return view.isMoveOn || movingId == id
        case .up, .cancel: break
        }
        return movingId == id
    }

    private func moveView(_ touches: [PencilTouch], isKnown: Bool) {
        guard movingId != nil else { return }
        for (index, touch) in touches.enumerated() {
            view.dragged(touch.phase, x: touch.x, y: touch.y, isFirst: !isKnown && index == 0, nowUs: nowUs)
        }
        if let last = touches.last?.phase, last != .down, last != .move { movingId = nil }
    }

    private func endDrag() {
        movingId = nil
        view.dragEnded(isLift: false, nowUs)
    }

    private func press(_ button: BarButton, _ timeUs: UInt64) -> Bool {
        guard isAvailable(button) else { return false }
        switch button {
        case .eraser:
            builder.eraser.toggle()
            if builder.eraser { view.turnMove(on: false, nowUs) }
        case .move:
            view.turnMove(on: !view.isMoveOn, nowUs)
            if view.isMoveOn { builder.eraser = false }
        case .zoomIn, .zoomOut: view.zoom(closer: button == .zoomIn, nowUs)
        case .undo: session.sendTool(.undo, timeUs: timeUs)
        case .redo: session.sendTool(.redo, timeUs: timeUs)
        case .recenter: view.recenter(nowUs)
        case .clearLines, .fold: break
        }
        return true
    }

    /// The frames are taken first: a connection that breaks inside a send comes back into `statusChanged`.
    private func sendFrames() {
        for out in builder.takeFrames() { _ = session.send(out.frame, endsStroke: out.endsStroke) }
    }

    private func sendWish() {
        let now = nowUs
        guard let part = view.wishDue(now) else { return }
        let wanted = WantedView(timeUs: now, left: Float(part.left), top: Float(part.top), size: Float(part.size))
        if let seq = session.sendView(wanted) { view.sent(seq, now) }
    }

    private func cancelStroke() {
        builder.cancel(nowUs)
        sendFrames()
    }

    /// Every contact of the Pencil, on the surface or on the bar: fingers then neither press, tap nor move the view. `draws`
    /// when its samples go to the PC.
    private func penContact(_ phase: PenPhase, _ timeUs: UInt64, draws: Bool = false) {
        let isTouching = phase == .down || phase == .move
        // It is down anew, so nothing more of an older contact counts, not even a late lift.
        if phase == .down { penOnBar = [:] }
        penHeardUs = isTouching ? nowUs : nil
        isPenSilent = false
        rules.pen(phase, timeUs: timeUs)
        taps.pen(phase, timeUs: timeUs)
        view.pen(phase, timeUs: timeUs, draws: draws)
        if isTouching { presses.dropFingers() }
    }

    /// The Pencil's end may have got lost, on the surface or on the bar, and the bar must not stay blocked. But it may also
    /// lie still with a palm beside it, so taps and the view stay blocked until it is heard of again. The wait is as long as
    /// the frame builder's before it ends the stroke.
    private func freeBarFromSilentPencil() {
        guard let penHeardUs, microseconds(from: penHeardUs, to: nowUs) >= FrameBuilder.staleContactUs else { return }
        self.penHeardUs = nil
        isPenSilent = true
        penOnBar = penOnBar.mapValues { _ in false }
        rules.pen(.cancel, timeUs: nowUs)
    }

    private func beganOnBar(_ id: Int, _ timeUs: UInt64) {
        penContact(.down, timeUs)
        penOnBar[id] = true
        // As a new down on the surface does: a stroke or a drag still open lost its end.
        endDrag()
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
