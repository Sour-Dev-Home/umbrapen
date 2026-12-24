/// When the iPad shows its Stop button: also for a while after the pictures went, because the PC may go on with the mirroring
/// and holds the pen until then (spec-v0 §5, "Mirroring"). Only that: sending the stop, repeating it in the next session and
/// holding back an offer that crossed it are the session's work.
///
/// Every time is in microseconds of `SessionClock.continuous`, never of `touchUs`: the PC's minute goes on while the iPad sleeps,
/// and the session refuses a stop by that clock. The 65 s follow web/src/session/mirrorStops.ts.
public struct MirrorStops: Sendable {
    /// After that long without a picture the PC has ended it: its minute (ADR 0016, "States"), and 5 s because it can notice
    /// a loss about 3 s late. Here it only hides the button; `MirrorCourse` counts it from the loss of the pen session.
    static let maxAwayUs: Int64 = 65_000_000

    /// Whether the PC may think that a mirroring goes on.
    private var goesOn = false
    private var isSeen = false
    /// Since when the app shows nothing of a mirroring that may go on.
    private var lostUs: UInt64?

    public init() {}

    /// The session passed an offer on. It doesn't stretch the time since the last picture went: only a picture or "paused"
    /// ends that.
    public mutating func offered() {
        goesOn = true
    }

    /// Whether the app shows a picture or "paused" now. Also when a lost session or connection took it away.
    public mutating func sees(_ isSeen: Bool, nowUs: UInt64) {
        if self.isSeen, !isSeen, goesOn { lostUs = nowUs }
        if isSeen { lostUs = nil }
        self.isSeen = isSeen
    }

    /// The user pressed Stop, or the session said that the mirroring ended. The button stays until `sees(_:nowUs:)` says that
    /// the picture is gone, and no longer.
    public mutating func ended() {
        goesOn = false
        lostUs = nil
    }

    /// Whether to show the button.
    public func canStop(nowUs: UInt64) -> Bool {
        isSeen || lostUs.map { microseconds(from: $0, to: nowUs) < Self.maxAwayUs } ?? false
    }
}
