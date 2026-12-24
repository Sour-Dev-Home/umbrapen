/// The fingers that move the view: what `PinchRecognizer` makes of them, handed to `ViewMover`. It follows what joins the
/// two in web/src/page/main.ts. `timeUs` is when a touch happened and `nowUs` when it got here.
struct FingerView {
    private var pinch = PinchRecognizer()
    private var mover = ViewMover()
    private var surface = SurfaceSize(widthPt: 0, heightPt: 0)
    /// The PC's last view, also of a session that is over: the app's own lines were drawn in it.
    private var lastView: PixelEdges?

    /// It changes when what was drawn on the surface so far lies elsewhere on the monitor.
    private(set) var linesPlace = 0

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
    mutating func told(_ view: ShownView?) {
        mover.told(view)
        pinch.allow(view?.fingers ?? 0)
        handOver()
        guard let view else { return }
        if let lastView, lastView != view.view { linesPlace &+= 1 }
        lastView = view.view
    }

    /// A finger on the surface, in points. `contactPt` is how wide its touch is, 0 when nobody says.
    mutating func finger(
        _ phase: TouchPhase, id: Int, x: Double, y: Double, contactPt: Double, timeUs: UInt64, nowUs: UInt64
    ) {
        if phase == .began { landed(nowUs) }
        switch phase {
        case .began: pinch.down(id, x: x, y: y, timeUs: timeUs, contactPt: contactPt)
        case .moved: pinch.move(id, x: x, y: y, timeUs: timeUs, contactPt: contactPt)
        case .ended: pinch.up(id, timeUs: timeUs)
        case .cancelled: pinch.cancel(id)
        }
        handOver(nowUs)
    }

    /// A finger landed, on the surface or on the bar: a glide ends where it is.
    mutating func landed(_ nowUs: UInt64) {
        mover.stop(nowUs)
    }

    /// Every sample of the Pencil, on the surface or on the bar.
    mutating func pen(_ phase: PenPhase, timeUs: UInt64) {
        pinch.pen(phase, timeUs: timeUs)
        handOver()
        // The pen draws in the PC's own view, so that is the one to see.
        if phase == .down || phase == .move { mover.abort() }
    }

    /// The connection changed.
    mutating func quiet(_ nowUs: UInt64) {
        pinch.quiet(nowUs)
        handOver()
    }

    /// Touches may have stopped arriving.
    mutating func interrupted(_ nowUs: UInt64) {
        pinch.interrupted(nowUs)
        handOver()
        mover.stop(nowUs)
    }

    mutating func recenter(_ nowUs: UInt64) {
        mover.recenter(nowUs)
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
            }
        }
    }
}
