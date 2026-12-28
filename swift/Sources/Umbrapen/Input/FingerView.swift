/// The fingers that move the view: what `PinchRecognizer` makes of them, handed to `ViewMover`. It follows what joins the
/// two in web/src/page/main.ts. `timeUs` is when a touch happened and `nowUs` when it got here. The zoom buttons and the
/// tool "Move", with which the Pencil moves the view too, are the app's alone.
struct FingerView {
    /// A contact of the Pencil that moves the view.
    private struct Drag {
        var from: Fingers
        /// It has got no further than a tap may.
        var isTap: Bool
    }

    private var pinch = PinchRecognizer()
    private var mover = ViewMover()
    private var surface = SurfaceSize(widthPt: 0, heightPt: 0)
    /// The PC's last word on the view, also of a session that is over: the app's own lines were drawn in it.
    private var lastTold: ShownView?
    private var lastPC: [UInt8]?
    /// Where the Pencil drew last, in pixels of the monitor. It outlasts a session, as the app's lines do.
    private var lastLine: (x: Double, y: Double)?
    /// What the PC allows in this session, as `ShownView.fingers` says.
    private var switches: UInt8 = 0
    /// What the iPad's user allows, in the same bits. It outlasts a session.
    private var here = PinchRecognizer.one | PinchRecognizer.two
    private var drag: Drag?

    /// It changes when what was drawn on the surface so far lies elsewhere on the monitor.
    private(set) var linesPlace = 0
    /// Whether the Pencil's next touch moves the view.
    private(set) var isMoveOn = false

    /// By the PC's word alone, as `canZoom`: the bar's buttons don't depend on the iPad's own switches.
    var canMove: Bool { switches & (PinchRecognizer.one | PinchRecognizer.two) != 0 }
    /// What the fingers may do now. The recogniser hears all touches either way, or it couldn't tell a resting hand.
    private var allowed: UInt8 { withTool(switches & here) }

    var shownPart: MonitorPart? { mover.shownPart }
    var isUnanswered: Bool { mover.isPreview }
    var isAtStart: Bool { mover.isAtStart }
    var isMotionReduced: Bool {
        get { mover.isMotionReduced }
        set { mover.isMotionReduced = newValue }
    }

    /// The surface has this size. True when it had another: what the fingers did was meant for that one.
    @discardableResult
    mutating func resized(_ given: SurfaceSize) -> Bool {
        // One that isn't a number would differ from itself for ever.
        let new = given.isUsable ? given : SurfaceSize(widthPt: 0, heightPt: 0)
        guard new != surface else { return false }
        surface = new
        linesPlace &+= 1
        pinch.drop()
        handOver()
        mover.resized(new)
        return true
    }

    /// The PC's word on the view and on who may move it, or nil when the session is over.
    /// `pc` is the id of the pairing's key, which tells one PC from another.
    mutating func told(_ view: ShownView?, by pc: [UInt8]?) {
        switches = view?.fingers ?? 0
        if !canMove {
            isMoveOn = false
            // First, so that what the fingers did is taken back and doesn't stay.
            pinch.allow(0)
            pinch.turnMove(on: false)
            breakDragOff()
        }
        var known = view
        // A glide is taken back when the PC no longer allows it. The iPad's own switch has ended it before, where it was.
        known?.fingers = withTool(switches)
        mover.told(known)
        pinch.allow(allowed)
        handOver()
        guard let view else { return }
        if let lastTold {
            if lastTold.view != view.view { linesPlace &+= 1 }
            let isSameMonitor =
                (lastTold.monitorWidth, lastTold.monitorHeight, lastTold.area)
                == (view.monitorWidth, view.monitorHeight, view.area)
            if !isSameMonitor || pc != lastPC { lastLine = nil }
        }
        lastTold = view
        lastPC = pc
    }

    /// The iPad's own switches. When that changes what the fingers may do, a gesture or a glide ends where it is, unlike
    /// with the PC's switches, which take it back.
    mutating func allowHere(_ own: FingerSwitches, _ nowUs: UInt64) {
        let before = allowed
        here = (own.moveWithOne ? PinchRecognizer.one : 0) | (own.zoomAndMoveWithTwo ? PinchRecognizer.two : 0)
        guard allowed != before else { return }
        pinch.end()
        pinch.allow(allowed)
        handOver(nowUs)
        mover.stop(nowUs)
    }

    /// A finger on the surface, in points. `contactPt` is how wide its touch is, 0 when nobody says.
    mutating func finger(
        _ phase: TouchPhase, id: Int, x: Double, y: Double, contactPt: Double, timeUs: UInt64, nowUs: UInt64
    ) {
        if phase == .began { landed(nowUs) }
        switch phase {
        case .began: pinch.down(id, x: x, y: y, timeUs: timeUs, contactPt: contactPt)
        case .moved: pinch.move(id, x: x, y: y, timeUs: timeUs, contactPt: contactPt)
        case .ended:
            // With the tool, also the last bit of the way counts, and says whether it was a tap. No lift makes a palm.
            if isMoveOn { pinch.move(id, x: x, y: y, timeUs: timeUs, contactPt: 0) }
            pinch.up(id, timeUs: timeUs)
        case .cancelled: pinch.cancel(id)
        }
        handOver(nowUs)
    }

    /// A finger landed, on the surface or on the bar: a glide ends where it is.
    mutating func landed(_ nowUs: UInt64) {
        mover.stop(nowUs)
    }

    /// Every sample of the Pencil, on the surface or on the bar. `draws` when it goes to the PC.
    mutating func pen(_ phase: PenPhase, timeUs: UInt64, draws: Bool) {
        pinch.pen(phase, timeUs: timeUs)
        handOver()
        // The pen draws in the PC's own view, so that is the one to see. On the bar it takes nothing back: it may be there to
        // press "Zoom in" again before the PC has answered.
        if draws, phase == .down || phase == .move { mover.abort() }
    }

    /// The PC got a sample of the Pencil that touches, at this place of the surface, in fractions of it.
    mutating func drew(atX x: Double, y: Double) {
        lastLine = mover.pixel(atX: x, y: y) ?? lastLine
    }

    /// The Pencil moves the view, after `pen` was told of it. `isFirst` for the first that is heard of this contact. The view
    /// follows from there, and stays when the Pencil lifts. After something broke the drag off, the rest does nothing.
    mutating func dragged(_ phase: PenPhase, x: Double, y: Double, isFirst: Bool, nowUs: UInt64) {
        guard phase == .down || phase == .move else { return dragEnded(isLift: phase == .up, nowUs) }
        guard PinchRecognizer.isPlace(x, y) else { return }
        let place = Fingers(x: x, y: y, apart: 0)
        if isFirst {
            // One that is first heard of in a move landed elsewhere.
            drag = Drag(from: place, isTap: phase == .down)
            mover.start(place, nowUs)
        } else if let from = drag?.from {
            if PinchRecognizer.isFurther(x - from.x, y - from.y, than: TapRecognizer.maxMove) { drag?.isTap = false }
            mover.move(place)
        }
    }

    /// The contact is over, or its end was lost.
    mutating func dragEnded(isLift: Bool, _ nowUs: UInt64) {
        guard let ended = drag else { return }
        drag = nil
        if isLift, ended.isTap { mover.move(middle) }
        mover.end(nowUs)
    }

    private mutating func breakDragOff() {
        guard drag != nil else { return }
        drag = nil
        mover.abort()
    }

    /// What is under way of the fingers ends. A drag of the Pencil goes on to its lift.
    mutating func turnMove(on isOn: Bool, _ nowUs: UInt64) {
        guard isOn != isMoveOn else { return }
        isMoveOn = isOn
        pinch.turnMove(on: isOn)
        pinch.allow(allowed)
        handOver(nowUs)
    }

    /// The connection changed.
    mutating func quiet(_ nowUs: UInt64) {
        pinch.quiet(nowUs)
        handOver()
        breakDragOff()
    }

    /// Touches may have stopped arriving.
    mutating func interrupted(_ nowUs: UInt64) {
        pinch.interrupted(nowUs)
        handOver()
        breakDragOff()
        mover.stop(nowUs)
    }

    mutating func recenter(_ nowUs: UInt64) {
        mover.recenter(nowUs)
    }

    mutating func zoom(closer isCloser: Bool, _ nowUs: UInt64) {
        mover.zoom(closer: isCloser, around: lastLine, nowUs)
    }

    func canZoom(closer isCloser: Bool) -> Bool {
        switches & PinchRecognizer.two != 0 && mover.canZoom(closer: isCloser)
    }

    /// The wish to send now, until `sent` says that it went out as the message `seq`.
    mutating func wishDue(_ nowUs: UInt64) -> ViewPart? {
        mover.wishDue(nowUs)
    }

    mutating func sent(_ seq: UInt32, _ nowUs: UInt64) {
        mover.sent(seq, nowUs)
    }

    /// Only a finger begins or ends a gesture, so only then does the time count.
    private mutating func handOver(_ nowUs: UInt64 = 0) {
        for event in pinch.takeEvents() {
            switch event {
            case .start(let from): mover.start(from, nowUs)
            case .move(let to): mover.move(to)
            case .end(let speed): mover.end(nowUs, speed: speed)
            case .abort: mover.abort()
            case .tap(let place):
                mover.start(place, nowUs)
                mover.move(middle)
                mover.end(nowUs)
            }
        }
    }

    /// The tool "Move" was chosen on purpose, so one finger may then move the view also when only two are allowed to.
    private func withTool(_ fingers: UInt8) -> UInt8 {
        isMoveOn ? fingers | PinchRecognizer.one : fingers
    }

    /// Where a tap brings the place that it tapped.
    private var middle: Fingers {
        Fingers(x: Double(surface.widthPt) / 2, y: Double(surface.heightPt) / 2, apart: 0)
    }
}
