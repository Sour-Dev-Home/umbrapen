/// What the pen session knows of mirroring, and a stop that the PC must hear of. It sends nothing. The page has the stop in
/// web/src/session/mirrorStops.ts, for its one PC.
struct MirrorCourse {
    /// How long after a stop an offer still belongs to what was stopped. The PC shows its question for this long before a
    /// yes counts (ADR 0016), so none that the user meant comes sooner.
    private static let crossing = Duration.seconds(2)
    /// As long as the Stop button stays.
    private static let maxAway = Duration.microseconds(MirrorStops.maxAwayUs)

    /// A mirroring that the PC may go on with, also in the next session.
    private struct Course {
        /// The device key it was offered to, so which PC and pairing.
        var keyId: [UInt8]
        /// When the session of its last offer was gone. Nil while that goes on.
        var lostAt: Duration?
    }

    private struct Stop {
        var timeUs: UInt64
        /// Only a session with this key sends it, and only its offer ends it. Another pairing's stop takes its place, by when
        /// this key is normally deleted.
        var keyId: [UInt8]
        var sentAt: Duration?
    }

    private var course: Course?
    /// The user's last stop, until that PC makes an offer that came after it.
    private var stop: Stop?
    /// Told once the session's work is done, because the app may call the session from inside.
    private var notices: [MirrorNotice] = []

    /// Whether the PC may go on. Without a new offer, not for longer than its minute.
    func goesOn(_ now: Duration) -> Bool {
        guard let course else { return false }
        return course.lostAt.map { now - $0 < Self.maxAway } ?? true
    }

    /// When the stop that this key's PC must hear of was pressed.
    func owedStopUs(to keyId: [UInt8]) -> UInt64? { stop?.keyId == keyId ? stop?.timeUs : nil }

    mutating func offered(_ offer: MirrorOffer, by address: PCAddress, to keyId: [UInt8], _ now: Duration) {
        if let stop, stop.keyId == keyId {
            guard let sentAt = stop.sentAt, now - sentAt >= Self.crossing else { return }
            self.stop = nil
        }
        course = Course(keyId: keyId)
        notices.append(.offered(offer, address))
    }

    /// The pen session is gone, whatever the reason. A later loss without an offer in between doesn't stretch the time.
    mutating func lost(_ now: Duration) {
        guard course != nil, course?.lostAt == nil else { return }
        course?.lostAt = now
        notices.append(.lost)
    }

    /// The PC with this key said goodbye. With two stored pairings, another one may be mirroring, and goes on.
    mutating func ended(by keyId: [UInt8], _ now: Duration) {
        if course?.keyId == keyId { forget(now) }
    }

    /// The user leaves. Only the PC with this key hears the goodbye, so for any other it is a stop, which must still be told.
    mutating func left(hearing keyId: [UInt8]?, timeUs: UInt64, _ now: Duration) {
        if goesOn(now), let course, course.keyId != keyId { stop = Stop(timeUs: timeUs, keyId: course.keyId) }
        forget(now)
    }

    private mutating func forget(_ now: Duration) {
        if goesOn(now) { notices.append(.ended) }
        course = nil
    }

    /// The user pressed Stop, which the app knows. False when there is nothing to stop, as after the first of two presses.
    mutating func stopped(timeUs: UInt64, _ now: Duration) -> Bool {
        guard goesOn(now), let course else { return false }
        stop = Stop(timeUs: timeUs, keyId: course.keyId)
        self.course = nil
        return true
    }

    mutating func stopSent(_ now: Duration) {
        stop?.sentAt = now
    }

    mutating func nextNotice() -> MirrorNotice? {
        notices.isEmpty ? nil : notices.removeFirst()
    }
}
