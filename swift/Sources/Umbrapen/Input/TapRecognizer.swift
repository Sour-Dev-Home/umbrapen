/// Two- and three-finger taps (ADR 0013, "When the iPad counts a tap"). Fed with the fingers, in points, and the Pencil's
/// contact, all times in µs on the clock of the pen's samples. The page's twin is web/src/input/taps.ts, and
/// docs/protocol/vectors/input/taps.json keeps the two together.
struct TapRecognizer {
    struct Tap: Equatable {
        /// `twoFingerTap` or `threeFingerTap`.
        var kind: ButtonKind
        /// When the last finger lifted.
        var timeUs: UInt64
    }

    private struct Finger {
        var x: Double
        var y: Double
        var lastUs: UInt64
    }

    // Most limits are first guesses, tried in Safari. The app's points count like its CSS px [NEEDS VERIFICATION].
    /// From the first finger down to the last one up.
    private static let maxDurationUs: Int64 = 250_000
    /// How far a finger may get from where it landed. A real tap was lost at 12, having moved 15; the rest is margin.
    /// Beyond it `PinchRecognizer` begins, so no touch is both.
    static let maxMove = 24.0
    /// A tap may not start sooner than this after the Pencil's contact ended.
    static let afterPenUs: Int64 = 300_000
    /// No tap starts this soon after an interruption or a change of the connection: the Pencil or a palm may be on the
    /// glass, and forgotten. One that stays completely still goes unnoticed after that.
    static let quietUs: Int64 = 1_000_000
    /// A tap is held back this long, and dropped if the Pencil touches meanwhile. Much shorter than `afterPenUs`, because
    /// the PC drops a tap more than 250 ms old (spec-v0 §5).
    private static let holdUs: Int64 = 100_000
    /// A tap that the timer gets to later than this is dropped: it would reach the PC at or over its age limit.
    private static let maxReportUs: Int64 = 200_000
    /// A lift further ahead of the clock than this is dropped. Waiting for the clock would send the tap late, with a time
    /// that looks fresh to the PC.
    private static let maxAheadUs: Int64 = 50_000
    /// A finger without an event for this long counts as gone: its end was lost.
    static let fingerLostUs: Int64 = 5_000_000

    private var fingers: [Int: Finger] = [:]
    /// Of the gesture under way: it lasts from the first finger down until none is left.
    private var startUs: UInt64 = 0
    private var touched = 0
    private var mostAtOnce = 0
    private var isSpoiled = false
    private var isPenTouching = false
    private var penEndUs: UInt64?
    private var held: Tap?
    private var quietSinceUs: UInt64?

    mutating func down(_ id: Int, x: Double, y: Double, timeUs: UInt64) {
        fingers = fingers.filter { microseconds(from: $0.value.lastUs, to: timeUs) <= Self.fingerLostUs }
        // Too soon after the last lift to be the next tap: a palm that bounces, or a third finger that came late. By the
        // touches' own times, so that a late timer doesn't cost the first of two quick taps.
        if let held, microseconds(from: held.timeUs, to: timeUs) < Self.holdUs { self.held = nil }
        if fingers.isEmpty {
            startUs = timeUs
            touched = 0
            mostAtOnce = 0
            let isNearPen = penEndUs.map { microseconds(from: $0, to: timeUs) < Self.afterPenUs } ?? false
            let isQuiet = quietSinceUs.map { microseconds(from: $0, to: timeUs) < Self.quietUs } ?? false
            isSpoiled = isPenTouching || isNearPen || isQuiet
        }
        fingers[id] = Finger(x: x, y: y, lastUs: timeUs)
        touched += 1
        mostAtOnce = max(mostAtOnce, fingers.count)
    }

    mutating func move(_ id: Int, x: Double, y: Double, timeUs: UInt64) {
        guard let finger = fingers[id] else {
            // A finger that was forgotten is still there: it counts again, and what is under way is no tap.
            down(id, x: x, y: y, timeUs: timeUs)
            isSpoiled = true
            return
        }
        fingers[id]?.lastUs = timeUs
        let (dx, dy) = (x - finger.x, y - finger.y)
        // Written so that a place that is no number spoils it too.
        if !(dx * dx + dy * dy <= Self.maxMove * Self.maxMove) { isSpoiled = true }
    }

    mutating func up(_ id: Int, x: Double, y: Double, timeUs: UInt64) {
        guard fingers[id] != nil else { return forgottenEnded() }
        move(id, x: x, y: y, timeUs: timeUs)
        fingers[id] = nil
        guard fingers.isEmpty, !isSpoiled, microseconds(from: startUs, to: timeUs) <= Self.maxDurationUs else { return }
        // Fingers that took turns are no tap: all of them must have been down together.
        guard touched == mostAtOnce, touched == 2 || touched == 3 else { return }
        held = Tap(kind: touched == 2 ? .twoFingerTap : .threeFingerTap, timeUs: timeUs)
    }

    /// The system took the touch away.
    mutating func cancel(_ id: Int) {
        if fingers.removeValue(forKey: id) != nil { isSpoiled = true } else { forgottenEnded() }
    }

    /// A finger that was forgotten has been on the glass all along, so what looked like a tap beside it was none.
    private mutating func forgottenEnded() {
        isSpoiled = true
        held = nil
    }

    /// Every sample of the Pencil.
    mutating func pen(_ phase: PenPhase, timeUs: UInt64) {
        let isTouching = phase == .down || phase == .move
        // An end says that the Pencil was on the glass, also when the contact was forgotten. A hover says nothing.
        let hasEnded = phase == .up || phase == .cancel
        if isTouching || hasEnded {
            isSpoiled = true
            held = nil
        }
        if hasEnded || (isPenTouching && !isTouching) { penEndUs = timeUs }
        isPenTouching = isTouching
    }

    /// No tap made or begun before this is sent.
    mutating func drop() {
        held = nil
        isSpoiled = true
    }

    /// The connection changed: the same, and none begins right after it.
    mutating func quiet(_ nowUs: UInt64) {
        drop()
        quietSinceUs = nowUs
    }

    /// Touches may have stopped arriving: whatever was under way is forgotten.
    mutating func interrupted(_ nowUs: UInt64) {
        fingers = [:]
        held = nil
        if isPenTouching { penEndUs = nowUs }
        isPenTouching = false
        quietSinceUs = nowUs
    }

    /// The tap that is due, once. Called every few milliseconds.
    mutating func poll(_ nowUs: UInt64) -> Tap? {
        guard let tap = held else { return nil }
        let ageUs = microseconds(from: tap.timeUs, to: nowUs)
        if ageUs >= -Self.maxAheadUs, ageUs < Self.holdUs { return nil }
        held = nil
        return ageUs >= Self.holdUs && ageUs <= Self.maxReportUs ? tap : nil
    }
}
