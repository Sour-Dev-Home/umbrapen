/// Whom the bar listens to (ADR 0014, "The bar"). All times in µs on the clock of the pen's samples. The page's twin is
/// web/src/page/barRules.ts, and docs/protocol/vectors/input/bar.json keeps the two together.
struct BarRules {
    /// A finger is ignored this long after the Pencil's contact ended: a palm rests there. A first guess.
    private static let fingerRestUs: Int64 = 500_000

    private var isPenTouching = false
    private var penEndUs: UInt64?
    private var quietSinceUs: UInt64?

    /// Every sample of the Pencil, on the surface or on the bar.
    mutating func pen(_ phase: PenPhase, timeUs: UInt64) {
        let isTouching = phase == .down || phase == .move
        let hasEnded = phase == .up || phase == .cancel
        if hasEnded || (isPenTouching && !isTouching) { penEndUs = timeUs }
        isPenTouching = isTouching
    }

    /// Touches may have stopped arriving: a contact under way counts as ended.
    mutating func interrupted(_ nowUs: UInt64) {
        if isPenTouching { penEndUs = nowUs }
        isPenTouching = false
    }

    /// The connection changed: a Pencil that rests on the bar may be forgotten, so no finger counts for a while.
    mutating func quiet(_ nowUs: UInt64) {
        quietSinceUs = nowUs
    }

    /// Whether a press counts. The Pencil's always does.
    func allows(_ kind: TouchKind, timeUs: UInt64) -> Bool {
        guard kind == .finger else { return true }
        if let quietSinceUs, microseconds(from: quietSinceUs, to: timeUs) < TapRecognizer.quietUs { return false }
        guard !isPenTouching else { return false }
        return penEndUs.map { microseconds(from: $0, to: timeUs) >= Self.fingerRestUs } ?? true
    }
}

extension SessionStatus {
    /// Whether it turns the eraser off: a pause, or an end after which only the user connects again. A connection that comes
    /// back by itself keeps it, and so does one that the PC ended, because the app goes on trying.
    var endsEraser: Bool {
        switch self {
        case .paused, .refused, .noAnswer, .keyNotStored, .keyNotReadable, .keyNotDeleted, .removed, .notPaired,
            .asksToPairAgain, .codeExpired, .codeNotFromHome, .scanNeeded:
            true
        case .connecting, .waitingForApproval, .connected, .lost, .unreachable, .busy, .backSoon, .ended,
            .addressNotConfirmed, .updateRequired, .codeAlreadyUsed:
            false
        }
    }
}
