/// One finger or two that move the view (ADR 0014, "The view: any part of the screen"). It is fed the same touches and
/// Pencil contacts as `TapRecognizer`, whose limits decide where a tap ends and this begins: a finger that moved this far
/// has spoiled the tap. The page's twin is web/src/input/pinch.ts, and docs/protocol/vectors/input/pinch.json keeps the two
/// together. All times are in µs on the clock of the pen's samples.
struct PinchRecognizer {
    enum Event: Equatable {
        /// Again without an end when a second finger joins the first.
        case start(Fingers)
        case move(Fingers)
        /// What the fingers did counts. With a speed when one finger alone lifted while it moved.
        case end(Speed?)
        /// It doesn't: the Pencil touched, or a touch was no finger's.
        case abort
        /// One finger tapped here. Only with the tool "Move", which the page doesn't have.
        case tap(Fingers)
    }

    private struct Place {
        var x: Double
        var y: Double
        var timeUs: UInt64
    }

    private struct Finger {
        /// Where it landed.
        var from: Place
        var x: Double
        var y: Double
        var lastUs: UInt64
        /// Its latest places, for its speed. Also those of the wait after the Pencil: it did move that fast.
        var trail: [Place]
        /// It has been too wide for a finger.
        var isPalm: Bool
        /// It has been further from its landing than a tap may get.
        var hasMoved = false
        /// At its latest move it was that far.
        var isFar = false
        /// It was wide or rested long before it moved: a finger that lands this long after it or later finds a hand here.
        var handAfterUs: Int64?

        /// So long and so still that it is a hand, however narrow.
        func hasRested(at timeUs: UInt64) -> Bool {
            !hasMoved && microseconds(from: from.timeUs, to: timeUs) > PinchRecognizer.beginsWithinUs
        }

        func isHand(at timeUs: UInt64) -> Bool {
            let isKnown = handAfterUs.map { microseconds(from: from.timeUs, to: timeUs) >= $0 } ?? false
            return isKnown || hasRested(at: timeUs)
        }
    }

    /// A resting hand: beside it, fingers move the view as if it weren't there. It is one until it lifts.
    private struct Hand {
        var x: Double
        var y: Double
        /// Where it was when the first of the fingers now down landed.
        var atLanding: (x: Double, y: Double)
        /// No finger counts that lands sooner than `waitUs` after this.
        var sinceUs: UInt64
        var waitUs: Int64
    }

    // First guesses, to be tuned on the iPad: both keep a palm out, which lands bit by bit, rests, and slides later.
    /// Two fingers that belong together land this close to each other.
    private static let togetherUs: Int64 = 300_000
    /// From the last finger's landing to the first real move. From the landing also when a finger had to wait after the
    /// Pencil: the limit tells a hand that rests from a finger, and the wait makes no hand rest less.
    private static let beginsWithinUs: Int64 = 1_000_000
    /// No gesture begins this shortly after the Pencil. Less than the 300 ms of a tap, because a swipe is over in 200 to
    /// 300: with 300 the maintainer often needed two, with 80 the view moved in 156 of 163 touches that went further than
    /// a tap may, and not under a palm that rested while writing (Safari, iPad Air 3, 2026-12-23; the
    /// width below was still 80).
    private static let afterPenUs: Int64 = 80_000
    /// A finger's speed when it lifts is that of its moves in this time before. One that rested longer has none.
    private static let speedOverUs: Int64 = 80_000
    /// One contact alone that is this wide moves nothing: it may be the hand's side. In Safari on an iPad Air 3
    /// (2026-12-23) swipes of one finger came out up to about 104 wide, and resting hands mostly at about 160 to 225,
    /// though one began at 104. With two the width says nothing, because thumbs that pinched were up to 146. How wide any
    /// of them is in this app is [NEEDS VERIFICATION].
    private static let palmPt = 130.0
    /// A wide contact that rested is a hand from this long after its landing, and a forgotten one from this long after it
    /// was noticed again: a finger that lands sooner moves nothing. Over `togetherUs`, which leaves room for a pinch. A
    /// first guess.
    private static let handAfterUs: Int64 = 500_000
    /// A hand that has shifted further than this since a finger landed keeps it from beginning: a hand and its little finger
    /// shift together. Less than `TapRecognizer.maxMove`, so that the hand shows it before the finger may begin. A first
    /// guess [NEEDS VERIFICATION: by hand].
    private static let handShiftPt = 10.0
    /// No surface is this large, so a place further out is none.
    private static let maxPlace = 1_000_000.0
    /// Bits of `ShownView.fingers`.
    static let (one, two): (UInt8, UInt8) = (1, 2)

    private var allowed: UInt8 = 0
    /// Whether the tool "Move" is on: one finger then drags from where it landed, and a tap of it counts.
    private var isMoveOn = false
    /// The contacts that aren't known to be a hand.
    private var fingers: [Int: Finger] = [:]
    /// Without a bound: a hand whose lift got lost leaves a few numbers here until the next interruption, and only makes a
    /// finger begin one event later.
    private var hands: [Int: Hand] = [:]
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

    /// What the fingers that are down did so far stays, and nothing more comes of them.
    mutating func end() {
        finish(.end(nil))
    }

    mutating func turnMove(on isOn: Bool) {
        isMoveOn = isOn
        end()
    }

    /// `contactPt` is the contact's longer side, 0 when nobody says.
    mutating func down(_ id: Int, x: Double, y: Double, timeUs: UInt64, contactPt: Double) {
        // A gesture under way has shown that its contacts are fingers, however still or wide one of them is.
        if !isMoving { findHands(timeUs) }
        fingers = fingers.filter {
            microseconds(from: $0.value.lastUs, to: timeUs) <= TapRecognizer.fingerLostUs
        }
        // An older contact had this id, and its end was lost.
        hands[id] = nil
        if fingers.isEmpty {
            finish(.abort)
            startUs = timeUs
            let isQuiet = quietSinceUs.map { microseconds(from: $0, to: timeUs) < TapRecognizer.quietUs } ?? false
            isSpoiled = isQuiet || hands.values.contains { microseconds(from: $0.sinceUs, to: timeUs) < $0.waitUs }
            hands = hands.mapValues {
                var hand = $0
                hand.atLanding = (hand.x, hand.y)
                return hand
            }
        }
        // By the events' own times: the Pencil's lift may be told before a contact that landed beside it.
        if isPenTouching || penEndUs.map({ microseconds(from: $0, to: timeUs) < 0 }) ?? false {
            fingers[id] = nil
            return addHand(id, x: x, y: y, sinceUs: timeUs, waitUs: 0)
        }
        let isPalm = contactPt >= Self.palmPt
        let from = Place(x: x, y: y, timeUs: timeUs)
        var finger = Finger(from: from, x: x, y: y, lastUs: timeUs, trail: [from], isPalm: isPalm)
        if isPalm { finger.handAfterUs = Self.handAfterUs }
        fingers[id] = finger
        landedUs = timeUs
        guard Self.isPlace(x, y) else { return finish(.abort) }
        if isMoving, fingers.count == 2, mayBegin {
            // The second finger may come at any time: the first has shown that it is no resting hand.
            events.append(.start(now))
        } else if isMoving || fingers.count > 2 || microseconds(from: startUs, to: timeUs) > Self.togetherUs {
            finish(.end(nil))
        }
    }

    mutating func move(_ id: Int, x: Double, y: Double, timeUs: UInt64, contactPt: Double) {
        if var hand = hands[id] {
            (hand.x, hand.y) = (x, y)
            hands[id] = hand
            // A writing hand that shifts may bring its little finger along.
            let (dx, dy) = (x - hand.atLanding.x, y - hand.atLanding.y)
            let isStill = Self.isPlace(x, y) && !Self.isFurther(dx, dy, than: Self.handShiftPt)
            if !isMoving, !isStill { finish(.abort) }
            return
        }
        guard var finger = fingers[id] else {
            // One that was forgotten is still there. Nobody knows since when, nor how far it has moved.
            addHand(id, x: x, y: y, sinceUs: timeUs, waitUs: Self.handAfterUs)
            if !isMoving { finish(.abort) }
            return
        }
        if finger.hasRested(at: timeUs) {
            finger.handAfterUs = microseconds(from: finger.from.timeUs, to: timeUs)
        }
        let wasFar = finger.isFar
        finger.isFar = Self.isFurther(x - finger.from.x, y - finger.from.y, than: TapRecognizer.maxMove)
        finger.hasMoved = finger.hasMoved || finger.isFar
        (finger.x, finger.y, finger.lastUs) = (x, y, timeUs)
        finger.isPalm = finger.isPalm || contactPt >= Self.palmPt
        if finger.isPalm, !finger.hasMoved, finger.handAfterUs == nil { finger.handAfterUs = Self.handAfterUs }
        fingers[id] = finger
        guard !isSpoiled else { return }
        guard Self.isPlace(x, y) else { return finish(.abort) }
        finger.trail.removeAll { microseconds(from: $0.timeUs, to: timeUs) > Self.speedOverUs }
        finger.trail.append(Place(x: x, y: y, timeUs: timeUs))
        fingers[id] = finger
        // Only a wait: how far it gets meanwhile counts.
        guard isMoving || !isSoonAfterPen(timeUs) else { return }
        if finger.isPalm, fingers.count == 1 {
            // It moves the view no more, but may still be the first of two.
            if isMoving { events.append(.abort) }
            isMoving = false
            return
        }
        guard !isMoving else { return events.append(.move(now)) }
        guard mayBegin, finger.isFar else { return }
        // Its next move is soon enough: the hand's own move of the same moment may be told after this one.
        guard hands.isEmpty || wasFar else { return }
        guard microseconds(from: landedUs, to: timeUs) <= Self.beginsWithinUs else { return finish(.abort) }
        isMoving = true
        if isMoveOn, fingers.count == 1 {
            // With the tool, what it landed on stays under the finger.
            events.append(.start(Fingers(x: finger.from.x, y: finger.from.y, apart: 0)))
            return events.append(.move(now))
        }
        // From here and not from where they landed, so that the view doesn't jump.
        events.append(.start(now))
    }

    mutating func up(_ id: Int, timeUs: UInt64) {
        hands[id] = nil
        let isAlone = fingers.count == 1
        // Else a hand, or a contact that was forgotten: it was no part of what the fingers do.
        guard let finger = fingers.removeValue(forKey: id) else { return }
        if isMoveOn, isAlone, isTap(finger, liftUs: timeUs) {
            events.append(.tap(Fingers(x: finger.from.x, y: finger.from.y, apart: 0)))
        }
        finish(.end(isAlone ? Self.speed(finger.trail, at: timeUs) : nil))
    }

    /// The system took the touch away. iPadOS does that to real swipes too (seen in Safari on an iPad Air 3 on 2026-12-23:
    /// 63 wide, 122 in 180 ms), so what a finger alone has moved stays. One that grew wide has broken its move off before.
    mutating func cancel(_ id: Int) {
        hands[id] = nil
        let isAlone = fingers.count == 1
        guard fingers.removeValue(forKey: id) != nil else { return }
        finish(isAlone ? .end(nil) : .abort)
    }

    /// Every sample of the Pencil. A hover breaks nothing off.
    mutating func pen(_ phase: PenPhase, timeUs: UInt64) {
        let isTouching = phase == .down || phase == .move
        let hasEnded = phase == .up || phase == .cancel
        if isTouching || hasEnded {
            finish(.abort)
            // What is down beside the Pencil is the hand that holds it, whatever it did before.
            for (id, finger) in fingers { addHand(id, x: finger.x, y: finger.y, sinceUs: timeUs, waitUs: 0) }
            fingers = [:]
        }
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
        (fingers, hands) = ([:], [:])
        if isPenTouching { penEndUs = nowUs }
        isPenTouching = false
        quietSinceUs = nowUs
    }

    /// Only when a finger lands, so that two that land together stay a pinch, however wide they are.
    private mutating func findHands(_ timeUs: UInt64) {
        for (id, finger) in fingers where finger.isHand(at: timeUs) {
            fingers[id] = nil
            addHand(id, x: finger.x, y: finger.y, sinceUs: timeUs, waitUs: 0)
        }
    }

    private mutating func addHand(_ id: Int, x: Double, y: Double, sinceUs: UInt64, waitUs: Int64) {
        hands[id] = Hand(x: x, y: y, atLanding: (x, y), sinceUs: sinceUs, waitUs: waitUs)
    }

    /// Nothing more comes of these touches, until all fingers are gone. A hand may stay.
    private mutating func finish(_ how: Event) {
        isSpoiled = true
        guard isMoving else { return }
        isMoving = false
        events.append(how)
    }

    /// Whether this finger, alone all the time, tapped: not further than a tap of two may get, and nothing about it or beside
    /// it is a hand's. It may take longer than one of two, up to the second after which a finger counts as resting.
    private func isTap(_ finger: Finger, liftUs: UInt64) -> Bool {
        let isNearPen =
            penEndUs.map { microseconds(from: $0, to: finger.from.timeUs) < TapRecognizer.afterPenUs } ?? false
        return !isSpoiled && !isNearPen && !finger.hasMoved && !finger.isPalm && hands.isEmpty
            && !finger.hasRested(at: liftUs)
    }

    /// Whether the Pencil lifted so shortly before that a finger may still be the hand that held it.
    private func isSoonAfterPen(_ timeUs: UInt64) -> Bool {
        penEndUs.map { microseconds(from: $0, to: timeUs) < Self.afterPenUs } ?? false
    }

    /// Up to the lift and not to the last move, so that a finger that slows to a stop comes out slow.
    private static func speed(_ trail: [Place], at liftUs: UInt64) -> Speed? {
        let latest = trail.filter { microseconds(from: $0.timeUs, to: liftUs) <= speedOverUs }
        guard latest.count > 1, let first = latest.first, let last = latest.last else { return nil }
        let tookUs = Double(microseconds(from: first.timeUs, to: liftUs))
        guard tookUs > 0 else { return nil }
        return Speed(x: (last.x - first.x) * 1_000_000 / tookUs, y: (last.y - first.y) * 1_000_000 / tookUs)
    }

    /// Whether as many fingers as are down now may move the view.
    private var mayBegin: Bool { allowed & (fingers.count == 1 ? Self.one : Self.two) != 0 }

    static func isFurther(_ dx: Double, _ dy: Double, than limit: Double) -> Bool {
        dx * dx + dy * dy > limit * limit
    }

    static func isPlace(_ x: Double, _ y: Double) -> Bool { abs(x) < maxPlace && abs(y) < maxPlace }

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
