/// Which part of the monitor the iPad shows (ADR 0014, "The view: any part of the screen"). The PC decides; while fingers
/// move, the iPad shows what they ask for at once, and tells the PC at a rate that never holds up the pen. It has no clock
/// and sends nothing: the caller sends what `wishDue` gives. The page's twin is web/src/page/viewMover.ts, and
/// docs/protocol/vectors/input/mover.json keeps the two together. All times are in µs on the clock of the pen's samples.
struct ViewMover {
    /// A gesture is told only after this long: a Pencil that touches meanwhile shows that the hand was resting.
    private static let holdUs: Int64 = 100_000
    /// 30 a second. The PC takes 40.
    private static let sendEveryUs: Int64 = 33_000
    /// The next wish waits for the answer to the last, but no longer than this.
    private static let answerWaitUs: Int64 = 250_000
    /// After the fingers are gone: the PC didn't take the wish, so its own view shows again.
    private static let giveUpUs: Int64 = 1_000_000

    private struct Gesture {
        var from: Fingers
        var part: ViewPart
    }

    private var surface = SurfaceSize(widthPt: 0, heightPt: 0)
    private var pc: ShownView?
    /// What the fingers or the button ask for, until the PC has answered.
    private var wish: ViewPart?
    private var isUnsent = false
    private var gesture: Gesture?
    /// When the gesture began that is still held back. Nil for the button, which is told at once.
    private var heldSinceUs: UInt64?
    /// When the fingers left, or the button was pressed.
    private var doneUs: UInt64 = 0
    private var lastSentUs: UInt64?
    private var awaited: UInt32?

    /// Whether the PC's view was where a session begins when it last told one: a turned iPad has another start, and the PC's
    /// view for it comes a moment later. True without a session or a surface.
    private(set) var isAtStart = true

    /// The part of the monitor to show. Nil without a session.
    var shownPart: MonitorPart? {
        guard let pc else { return nil }
        guard let wish else { return MonitorPart(pc.view) }
        return frame(pc).edges(wish)
    }

    /// Of the PC's own view, which the pen draws in. 0 without a session. Only the tests read it, for the cases shared with the
    /// page: the session itself puts the number into the pen's frames, in `send(_:endsStroke:)`.
    var number: UInt8 { pc?.number ?? 0 }

    /// Whether something shows that the PC hasn't confirmed.
    var isPreview: Bool { wish != nil }

    /// The surface has this size now. A wish was meant for the old one.
    mutating func resized(_ new: SurfaceSize) {
        surface = new
        forget()
    }

    /// The PC's word on the view, or nil when the session is over.
    mutating func told(_ view: ShownView?) {
        let isSameArea = view != nil && view?.area == pc?.area
        pc = view
        isAtStart = view.map { !surface.isUsable || frame($0).isAtStart(MonitorPart($0.view)) } ?? true
        if !isSameArea {
            forget()
        } else if view?.answers == awaited {
            awaited = nil
            if gesture == nil, !isUnsent { wish = nil }
        }
    }

    /// Also when a second finger joins the first: it goes on from what shows, with the fingers as they are now.
    mutating func start(_ from: Fingers, _ nowUs: UInt64) {
        guard let pc, surface.isUsable else { return }
        if gesture == nil { heldSinceUs = nowUs }
        gesture = Gesture(from: from, part: wish ?? frame(pc).part(MonitorPart(pc.view)))
    }

    mutating func move(_ to: Fingers) {
        guard let pc, let gesture else { return }
        ask(frame(pc).moved(gesture.part, from: gesture.from, to: to))
    }

    mutating func end(_ nowUs: UInt64) {
        gesture = nil
        doneUs = nowUs
    }

    /// The Pencil touches, or the fingers were none: the PC's view shows. A wish that is on its way may still come true.
    mutating func abort() {
        forget()
    }

    /// Back to where the session began.
    mutating func recenter(_ nowUs: UInt64) {
        guard let pc, surface.isUsable else { return }
        end(nowUs)
        heldSinceUs = nil
        ask(frame(pc).start)
    }

    /// The wish to send now. Called every few milliseconds, and again until `sent` says that it went out.
    mutating func wishDue(_ nowUs: UInt64) -> ViewPart? {
        guard let wish else { return nil }
        if gesture == nil, microseconds(from: doneUs, to: nowUs) >= Self.giveUpUs {
            forget()
            return nil
        }
        guard isUnsent else { return nil }
        if let heldSinceUs, microseconds(from: heldSinceUs, to: nowUs) < Self.holdUs { return nil }
        let waitUs = awaited == nil ? Self.sendEveryUs : Self.answerWaitUs
        if let lastSentUs, microseconds(from: lastSentUs, to: nowUs) < waitUs { return nil }
        return wish
    }

    /// The wish went out as the message `seq`.
    mutating func sent(_ seq: UInt32, _ nowUs: UInt64) {
        lastSentUs = nowUs
        // The connection can break inside the send, and nothing is awaited then.
        guard wish != nil else { return }
        awaited = seq
        isUnsent = false
    }

    private func frame(_ view: ShownView) -> ViewFrame {
        ViewFrame(area: MonitorPart(view.area), surface: surface)
    }

    private mutating func ask(_ part: ViewPart) {
        wish = part
        isUnsent = true
    }

    private mutating func forget() {
        gesture = nil
        wish = nil
        isUnsent = false
        awaited = nil
    }
}
