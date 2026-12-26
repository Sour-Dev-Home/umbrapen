/// Which part of the monitor the iPad shows (ADR 0014, "The view: any part of the screen"). The PC decides; while fingers
/// move, the iPad shows what they ask for at once, and tells the PC at a rate that never holds up the pen. It has no clock
/// and sends nothing: the caller sends what `wishDue` gives. The page's twin is web/src/page/viewMover.ts, and
/// docs/protocol/vectors/input/mover.json keeps the two together. Only here: the zoom buttons, which the page doesn't have.
/// All times are in µs on the clock of the pen's samples.
struct ViewMover {
    /// A gesture is told only after this long: a Pencil that touches meanwhile shows that the hand was resting.
    private static let holdUs: Int64 = 100_000
    /// 30 a second. The PC takes 40.
    private static let sendEveryUs: Int64 = 33_000
    /// The next wish waits for the answer to the last, but no longer than this.
    private static let answerWaitUs: Int64 = 250_000
    /// After the fingers are gone and nothing glides: the PC didn't take the wish, so its own view shows again.
    private static let giveUpUs: Int64 = 1_000_000

    // The glide after a fast swipe. First guesses, to be tuned on the iPad; the speeds are in points a second.
    // The maintainer tried a decay of 120 and 138 ms in Safari and asked for more both times.
    /// A slower finger puts the view down where it wants it.
    private static let glideAbove = 500.0
    private static let glideMax = 2500.0
    /// After this long the speed is 1/e of what it was. So a glide goes on for at most 450 pt.
    private static let glideDecayUs = 180_000.0
    /// Slower than this it is over.
    private static let glideOverBelow = 20.0
    /// The bit of `ShownView.fingers` for one finger.
    private static let oneFinger: UInt8 = 1

    private struct Glide {
        var from: ViewPart
        /// What shows now. The wish is where it will come to rest.
        var at: ViewPart
        /// Where it goes, of length 1.
        var direction: (x: Double, y: Double)
        var speed: Double
        var sinceUs: UInt64
    }

    private struct Gesture {
        var from: Fingers
        var part: ViewPart
    }

    /// Whether the user wants less motion: then nothing glides.
    var isMotionReduced = false

    private var surface = SurfaceSize(widthPt: 0, heightPt: 0)
    private var pc: ShownView?
    /// What the fingers or the button ask for, until the PC has answered.
    private var wish: ViewPart?
    /// The last wish that was answered. The PC may have made something else of it.
    private var granted: ViewPart?
    private var isUnsent = false
    private var gesture: Gesture?
    private var glide: Glide?
    /// When the gesture began that is still held back. Nil for a button, which is told at once.
    private var heldSinceUs: UInt64?
    /// When the fingers left, the glide after them ended, or the button was pressed.
    private var doneUs: UInt64 = 0
    private var lastSentUs: UInt64?
    private var awaited: UInt32?

    /// Whether the PC's view was where a session begins when it last told one: a turned iPad has another start, and the PC's
    /// view for it comes a moment later. True without a session or a surface.
    private(set) var isAtStart = true

    /// The part of the monitor to show. Nil without a session.
    var shownPart: MonitorPart? {
        guard let pc else { return nil }
        guard let part = glide?.at ?? wish else { return MonitorPart(pc.view) }
        return frame(pc).edges(part)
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
        let isSwitchedOff = glide != nil && (view?.fingers ?? 0) & Self.oneFinger == 0
        if !isSameArea || isSwitchedOff {
            forget()
        } else if view?.answers == awaited {
            awaited = nil
            settle()
        }
    }

    /// Also when a second finger joins the first: it goes on from what shows, with the fingers as they are now.
    mutating func start(_ from: Fingers, _ nowUs: UInt64) {
        guard let pc, surface.isUsable else { return }
        stop(nowUs)
        if gesture == nil { heldSinceUs = nowUs }
        gesture = Gesture(from: from, part: wish ?? frame(pc).part(MonitorPart(pc.view)))
    }

    mutating func move(_ to: Fingers) {
        guard let pc, let gesture else { return }
        ask(frame(pc).moved(gesture.part, from: gesture.from, to: to))
    }

    /// `speed` is that of one finger when it lifted. Above a limit the view glides on.
    mutating func end(_ nowUs: UInt64, speed: Speed? = nil) {
        let ended = gesture
        gesture = nil
        glide = nil
        doneUs = nowUs
        if let ended, let speed { beginGlide(wish ?? ended.part, speed, nowUs) }
        settle()
    }

    /// A finger landed anywhere, or touches may have stopped arriving: a glide ends where it is. The PC hears of that as late
    /// as of a gesture, because what landed may be the hand, with the Pencil right behind it.
    mutating func stop(_ nowUs: UInt64) {
        guard let glide else { return }
        self.glide = nil
        doneUs = nowUs
        heldSinceUs = nowUs
        ask(glide.at)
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

    /// One step of a zoom button, from what shows now, also in a glide.
    mutating func zoom(closer isCloser: Bool, around line: (x: Double, y: Double)?, _ nowUs: UInt64) {
        guard let pc, surface.isUsable else { return }
        stop(nowUs)
        end(nowUs)
        heldSinceUs = nil
        let view = MonitorPart(pc.view)
        // As exact as it was asked for: from the PC's whole pixels, the view would grow a little with each step in and out.
        let exact = granted.flatMap { frame(pc).isRounded($0, view) ? $0 : nil }
        ask(frame(pc).zoomed(wish ?? exact ?? frame(pc).part(view), closer: isCloser, around: line))
    }

    /// Whether what shows can still be zoomed that way. False without a session or a surface.
    func canZoom(closer isCloser: Bool) -> Bool {
        guard let pc, surface.isUsable, let shownPart else { return false }
        return !frame(pc).isAtLimit(shownPart, closer: isCloser)
    }

    /// The pixel of the monitor under a place of the surface, in fractions of it, in the PC's own view, which the pen draws in.
    func pixel(atX x: Double, y: Double) -> (x: Double, y: Double)? {
        pc.flatMap { MonitorPart($0.view).pixel(atX: x, y: y, on: surface) }
    }

    /// The wish to send now. Called every few milliseconds, and again until `sent` says that it went out.
    mutating func wishDue(_ nowUs: UInt64) -> ViewPart? {
        glideOn(nowUs)
        guard let wish else { return nil }
        if gesture == nil, glide == nil, microseconds(from: doneUs, to: nowUs) >= Self.giveUpUs {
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

    /// The PC is told at once where the glide will come to rest, and nothing more: were it told on the way, its view would
    /// have moved on while the Pencil lands, and it drops frames that name another view than its own.
    private mutating func beginGlide(_ from: ViewPart, _ speed: Speed, _ nowUs: UInt64) {
        let total = (speed.x * speed.x + speed.y * speed.y).squareRoot()
        guard total > Self.glideAbove, !isMotionReduced else { return }
        let new = Glide(
            from: from, at: from, direction: (speed.x / total, speed.y / total), speed: min(total, Self.glideMax),
            sinceUs: nowUs)
        let rest = place(of: new, at: Self.glideOverBelow)
        guard !Self.isSamePlace(rest, from) else { return }
        glide = new
        ask(rest)
    }

    /// As if the finger went on, slower and slower.
    private mutating func glideOn(_ nowUs: UInt64) {
        guard let glide, let wish else { return }
        // A clock that went back must not make it faster than it was.
        let passed = max(0, Double(microseconds(from: glide.sinceUs, to: nowUs))) / Self.glideDecayUs
        let at = place(of: glide, at: max(glide.speed * Self.decay(passed), Self.glideOverBelow))
        self.glide?.at = at
        // Also sooner than by its speed, at the monitor's edge.
        guard Self.isSamePlace(at, wish) else { return }
        self.glide = nil
        doneUs = nowUs
        settle()
    }

    /// Where the glide is once it has slowed down to `speed`, limited by the monitor's edges.
    private func place(of glide: Glide, at speed: Double) -> ViewPart {
        guard let pc else { return glide.from }
        let gone = (glide.speed - speed) * Self.glideDecayUs / 1_000_000
        let to = Fingers(x: glide.direction.x * gone, y: glide.direction.y * gone, apart: 0)
        return frame(pc).moved(glide.from, from: Fingers(x: 0, y: 0, apart: 0), to: to)
    }

    private static func isSamePlace(_ a: ViewPart, _ b: ViewPart) -> Bool { a.left == b.left && a.top == b.top }

    /// The PC has answered the last wish, and nothing moves any more: its own view shows.
    private mutating func settle() {
        guard gesture == nil, glide == nil, !isUnsent, awaited == nil else { return }
        granted = wish ?? granted
        wish = nil
    }

    /// e to the power of `-time`, for times from 0. The core has no Foundation to ask for it. The series is for a 64th of the
    /// time, squared six times: exact to 12 digits up to 10, where every glide is long over.
    private static func decay(_ time: Double) -> Double {
        guard time < 10 else { return 0 }
        let small = time / 64
        var (sum, term) = (1.0, 1.0)
        for n in 1...10 {
            term *= -small / Double(n)
            sum += term
        }
        for _ in 0..<6 { sum *= sum }
        return sum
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
        glide = nil
        wish = nil
        isUnsent = false
        awaited = nil
    }
}
