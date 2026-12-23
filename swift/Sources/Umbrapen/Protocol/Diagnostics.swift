/// What the client measured about its own delay since its last report: counts and durations only (spec-v0 §3,
/// "Diagnostics").
public struct Diagnostics: Sendable, Equatable {
    public static let maxQueuedBytesLimit: UInt32 = 16_777_216

    public var waitedFrames: UInt16
    public var maxQueuedBytes: UInt32
    public var untimedWaits: UInt16
    public var belowZero: UInt16
    public var lateTimers: UInt16
    public var maxLateUs: UInt32
    public var event: StageCounts
    public var build: StageCounts
    public var encrypt: StageCounts
    public var wait: StageCounts

    public init(
        waitedFrames: UInt16, maxQueuedBytes: UInt32, untimedWaits: UInt16, belowZero: UInt16, lateTimers: UInt16,
        maxLateUs: UInt32, event: StageCounts, build: StageCounts, encrypt: StageCounts, wait: StageCounts
    ) {
        self.waitedFrames = waitedFrames
        self.maxQueuedBytes = maxQueuedBytes
        self.untimedWaits = untimedWaits
        self.belowZero = belowZero
        self.lateTimers = lateTimers
        self.maxLateUs = maxLateUs
        self.event = event
        self.build = build
        self.encrypt = encrypt
        self.wait = wait
    }
}

/// How often each duration of one stage was measured. The buckets' edges are in spec-v0 §3, "Diagnostics".
public struct StageCounts: Sendable, Equatable {
    public static let bucketCount = 24
    /// The most a count may be, here and in `Diagnostics`.
    public static let maxCount: UInt16 = 15_000
    public static let maxTimeUs: UInt32 = 60_000_000

    /// The longest.
    public var maxUs: UInt32
    /// One count for each of the 24 buckets, shortest first.
    public var counts: [UInt16]

    public init(maxUs: UInt32, counts: [UInt16]) {
        self.maxUs = maxUs
        self.counts = counts
    }
}
