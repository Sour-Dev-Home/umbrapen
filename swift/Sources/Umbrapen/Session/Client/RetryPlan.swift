/// How long to wait before each new try with the device key, and what to say meanwhile (spec-v0 §5, "The native app"). It
/// never gives up: the key is stored, and the PC's port may open at any time.
struct RetryPlan {
    enum Reason {
        case lost, busy, paused, backSoon, ended
        /// The PC didn't confirm its address.
        case unconfirmed
    }

    /// The last goes on for ever.
    private static let waits: [Duration] = [
        .milliseconds(500), .seconds(1), .seconds(2), .seconds(4), .seconds(8), .seconds(16),
    ]
    private static let longestWait = Duration.seconds(30)
    /// The user looks at the iPad when they resume.
    private static let longestWaitWhenPaused = Duration.seconds(2)
    /// A try lasts up to 7 s, so a PC that is back is found within about 17 s.
    private static let waitWhenBackSoon = Duration.seconds(10)
    /// As long as the PC waits for a paired iPad after its start (ADR 0018). Then "back soon" is no longer true.
    private static let backSoonHolds = Duration.seconds(600)
    /// After this many tries without success, the status names what may be wrong.
    private static let triesBeforeUnreachable = 4

    private var reason = Reason.lost
    private var tries = 0
    private var backSoonUntil: Duration?
    /// When the last session began to work, and how many tries there had been.
    private var lastGood: (at: Duration, tries: Int)?

    /// A session works, so the waits start over.
    mutating func worked(_ now: Duration) {
        let before = tries
        self = RetryPlan()
        lastGood = (now, before)
    }

    /// The wait before the next try. Without a new reason the last one still holds.
    mutating func wait(because new: Reason? = nil, now: Duration) -> Duration {
        reason = new ?? reason
        // A `HelloAck` without its address came soon after a good one, as on a connection that is too slow. If that goes on,
        // the waits must grow all the same: otherwise it would be a new session every half second, for ever.
        if new == .unconfirmed, let lastGood, now - lastGood.at < Self.longestWait {
            tries = max(tries, lastGood.tries)
        }
        if reason == .backSoon {
            // A second one without a session that worked in between doesn't start the time again.
            let until = backSoonUntil ?? now + Self.backSoonHolds
            backSoonUntil = until
            if now >= until { reason = .lost }
        }
        let growing = tries < Self.waits.count ? Self.waits[tries] : Self.longestWait
        // Its size never matters above the number of waits, so it can't overflow either.
        tries = min(tries + 1, Self.waits.count)
        switch reason {
        case .lost, .busy, .unconfirmed: return growing
        case .paused: return min(growing, Self.longestWaitWhenPaused)
        case .backSoon: return Self.waitWhenBackSoon
        case .ended: return Self.longestWait
        }
    }

    var status: SessionStatus {
        switch reason {
        case .lost: tries > Self.triesBeforeUnreachable ? .unreachable : .lost
        case .busy: .busy
        case .paused: .paused
        case .backSoon: .backSoon
        case .ended: .ended
        case .unconfirmed: .addressNotConfirmed
        }
    }

    /// The user looked at the iPad again: that try costs none of the waits.
    mutating func giveBack() {
        tries = max(tries - 1, 0)
    }
}
