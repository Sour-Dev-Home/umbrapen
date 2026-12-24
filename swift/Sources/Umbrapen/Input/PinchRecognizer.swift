/// One finger or two that move the view (ADR 0014, "The view: any part of the screen"). It is fed the same touches and
/// Pencil contacts as `TapRecognizer`, whose limits decide where a tap ends and this begins: a finger that moved this far
/// has spoiled the tap. The page's twin is web/src/input/pinch.ts, and docs/protocol/vectors/input/pinch.json keeps the two
/// together. All times are in µs on the clock of the pen's samples.
struct PinchRecognizer {
    enum Event: Equatable {
        /// Again without an end when a second finger joins the first.
        case start(Fingers)
        case move(Fingers)
        /// What the fingers did counts.
        case end
        /// It doesn't: the Pencil touched, or a touch was no finger's.
        case abort
    }

    private struct Finger {
        var downX: Double
        var downY: Double
        var x: Double
        var y: Double
        var lastUs: UInt64
        /// It has been too wide for a finger.
        var isPalm: Bool
    }

    // First guesses, to be tuned on the iPad: both keep a palm out, which lands bit by bit, rests, and slides later.
    /// Two fingers that belong together land this close to each other.
    private static let togetherUs: Int64 = 300_000
    /// From the last finger's landing to the first real move.
    private static let beginsWithinUs: Int64 = 1_000_000
    /// One contact alone that is this wide moves nothing: it may be the hand's side. With two the width says nothing,
    /// because a thumb is as wide: fingers that pinched came out up to 146 wide in Safari on an iPad Air 3 (2026-12-23).
    /// How wide a palm is, and either in this app, is [NEEDS VERIFICATION].
    private static let palmPt = 80.0
    /// No surface is this large, so a place further out is none.
    private static let maxPlace = 1_000_000.0
    /// Bits of `ShownView.fingers`.
    private static let (one, two): (UInt8, UInt8) = (1, 2)

    private var allowed: UInt8 = 0
    private var fingers: [Int: Finger] = [:]
    /// Of the touches under way, from the first finger down until none is left.
    private var startUs: UInt64 = 0
    private var landedUs: UInt64 = 0
    private var isSpoiled = false
    private var isMoving = false
    private var isPenTouching = false
    private var penEndUs: UInt64?
    private var quietSinceUs: UInt64?
    private var events: [Event] = []

    /// What became of the touches so far, in order, each once.
    mutating func takeEvents() -> [Event] {
        defer { events = [] }
        return events
    }

    /// Which fingers may move the view, as `ShownView.fingers` says. A gesture under way ends when that changes.
    mutating func allow(_ fingers: UInt8) {
        let known = fingers & (Self.one | Self.two)
        guard known != allowed else { return }
        allowed = known
        finish(.abort)
    }

    /// `contactPt` is the contact's longer side, 0 when nobody says.
    mutating func down(_ id: Int, x: Double, y: Double, timeUs: UInt64, contactPt: Double) {
        fingers = fingers.filter {
            microseconds(from: $0.value.lastUs, to: timeUs) <= TapRecognizer.fingerLostUs
        }
        if fingers.isEmpty {
            finish(.abort)
            startUs = timeUs
            let isNearPen = penEndUs.map { microseconds(from: $0, to: timeUs) < TapRecognizer.afterPenUs } ?? false
            let isQuiet = quietSinceUs.map { microseconds(from: $0, to: timeUs) < TapRecognizer.quietUs } ?? false
            isSpoiled = isPenTouching || isNearPen || isQuiet
        }
        let isPalm = contactPt >= Self.palmPt
        fingers[id] = Finger(downX: x, downY: y, x: x, y: y, lastUs: timeUs, isPalm: isPalm)
        landedUs = timeUs
        guard Self.isPlace(x, y) else { return finish(.abort) }
        if isMoving, fingers.count == 2, mayBegin {
            // The second finger may come at any time: the first has shown that it is no resting hand.
            events.append(.start(now))
        } else if isMoving || fingers.count > 2 || microseconds(from: startUs, to: timeUs) > Self.togetherUs {
            finish(.end)
        }
    }

    mutating func move(_ id: Int, x: Double, y: Double, timeUs: UInt64, contactPt: Double) {
        guard var finger = fingers[id] else {
            // One that was forgotten is still there, and nobody knows since when.
            down(id, x: x, y: y, timeUs: timeUs, contactPt: 0)
            return finish(.abort)
        }
        (finger.x, finger.y, finger.lastUs) = (x, y, timeUs)
        finger.isPalm = finger.isPalm || contactPt >= Self.palmPt
        fingers[id] = finger
        guard !isSpoiled else { return }
        guard Self.isPlace(x, y) else { return finish(.abort) }
        if finger.isPalm, fingers.count == 1 {
            // It moves the view no more, but may still be the first of two.
            if isMoving { events.append(.abort) }
            isMoving = false
            return
        }
        guard !isMoving else { return events.append(.move(now)) }
        let (dx, dy) = (x - finger.downX, y - finger.downY)
        guard mayBegin, dx * dx + dy * dy > TapRecognizer.maxMove * TapRecognizer.maxMove else { return }
        guard microseconds(from: landedUs, to: timeUs) <= Self.beginsWithinUs else { return finish(.abort) }
        isMoving = true
        // From here and not from where they landed, so that the view doesn't jump.
        events.append(.start(now))
    }

    mutating func up(_ id: Int) {
        finish(fingers.removeValue(forKey: id) == nil ? .abort : .end)
    }

    /// The system took the touch away.
    mutating func cancel(_ id: Int) {
        fingers[id] = nil
        finish(.abort)
    }

    /// Every sample of the Pencil. A hover breaks nothing off.
    mutating func pen(_ phase: PenPhase, timeUs: UInt64) {
        let isTouching = phase == .down || phase == .move
        let hasEnded = phase == .up || phase == .cancel
        if isTouching || hasEnded { finish(.abort) }
        if hasEnded || (isPenTouching && !isTouching) { penEndUs = timeUs }
        isPenTouching = isTouching
    }

    /// The surface has another size: a gesture begun before that doesn't go on.
    mutating func drop() {
        finish(.abort)
    }

    /// The connection changed: the same, and none begins right after it.
    mutating func quiet(_ nowUs: UInt64) {
        drop()
        quietSinceUs = nowUs
    }

    /// Touches may have stopped arriving: a hand may lie there, forgotten.
    mutating func interrupted(_ nowUs: UInt64) {
        finish(.abort)
        fingers = [:]
        if isPenTouching { penEndUs = nowUs }
        isPenTouching = false
        quietSinceUs = nowUs
    }

    /// Nothing more comes of these touches, until all of them are gone.
    private mutating func finish(_ how: Event) {
        isSpoiled = true
        guard isMoving else { return }
        isMoving = false
        events.append(how)
    }

    /// Whether as many fingers as are down now may move the view.
    private var mayBegin: Bool { allowed & (fingers.count == 1 ? Self.one : Self.two) != 0 }

    private static func isPlace(_ x: Double, _ y: Double) -> Bool { abs(x) < maxPlace && abs(y) < maxPlace }

    /// Of the one finger or the two that are down.
    private var now: Fingers {
        let all = Array(fingers.values)
        guard let a = all.first, let b = all.last, all.count > 1 else {
            return Fingers(x: all.first?.x ?? 0, y: all.first?.y ?? 0, apart: 0)
        }
        let (dx, dy) = (a.x - b.x, a.y - b.y)
        return Fingers(x: (a.x + b.x) / 2, y: (a.y + b.y) / 2, apart: (dx * dx + dy * dy).squareRoot())
    }
}
