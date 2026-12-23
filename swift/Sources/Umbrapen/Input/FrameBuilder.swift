/// The pen's samples to frames (spec-v0 §3 and §4). It has no clock and sends nothing: the caller passes the time, calls
/// `tick`, and sends what `takeFrames` gives. The page's twin is web/src/frame/frameBuilder.ts, and
/// docs/protocol/vectors/input/frames.json keeps the two together. All times are in µs on the clock of the pen's samples.
struct FrameBuilder {
    struct Outgoing: Equatable {
        /// Its `view` is left out: the session names the PC's last one when it sends the frame.
        var frame: PenFrame
        /// It holds an up, a cancel or a leave, which must not be dropped.
        var endsStroke: Bool
    }

    private struct Copy {
        var sample: PenSample
        var stroke: UInt16
    }

    /// spec-v0 §3.
    private static let maxSamples = 32
    /// spec-v0 §4 rule 3: up, cancel and leave are sent three times, about 8 ms apart.
    private static let terminalCopies = 3
    private static let terminalGapUs: Int64 = 8_000
    /// spec-v0 §4 rule 4: the PC lifts a pen that is silent for 100 ms. At 25 ms, three repeats in a row can be lost or late
    /// before that happens.
    private static let keepaliveUs: Int64 = 25_000
    private static let contactTimeoutUs: Int64 = 100_000
    /// A stroke without a real sample for this long is taken as one whose end got lost, and is cancelled rather than
    /// repeated for ever. A pen held still for over 5 s must stay down, and whether a still Pencil sends anything is
    /// unknown [NEEDS VERIFICATION], so this is twice that.
    private static let staleContactUs: Int64 = 10_000_000
    /// A sample time further than this from now, either way, is taken as wrong. Touches arrive within a few frames, and
    /// `dt_us` can hold 2^31 µs.
    private static let maxTimeSkewUs: Int64 = 1_000_000

    /// Whether the eraser is chosen. A stroke takes this when it starts and keeps it (ADR 0014).
    var eraser = false
    /// Whether the latest stroke is the eraser's.
    private(set) var strokeErases = false
    /// The number of the latest stroke.
    private(set) var stroke: UInt16 = 0

    private var outgoing: [Outgoing] = []
    private var lastSentUs: UInt64 = 0
    /// The latest sample time sent.
    private var lastSampleUs: UInt64 = 0
    /// The last sample while the pen is in contact.
    private var contact: PenSample?
    private var isInRange = false
    /// The touch whose stroke is open, and when a real sample of it last came.
    private var contactId = 0
    private var contactSampleUs: UInt64 = 0
    private var abandonedId: Int?
    /// Where the pen last was.
    private var position: (x: Float, y: Float) = (0, 0)
    /// Samples of the current stroke that aren't in a frame yet.
    private var batch: [PenSample] = []
    private var copies: [Copy] = []
    private var lastCopyUs: UInt64 = 0

    /// The touch whose stroke is open.
    var openId: Int? { contact == nil ? nil : contactId }

    /// The frames to send now, in their order, each once.
    mutating func takeFrames() -> [Outgoing] {
        defer { outgoing = [] }
        return outgoing
    }

    /// The samples of one touch, oldest first. False when they are ignored: another touch's stroke is open, or this one's
    /// was abandoned. The down of another touch is taken: only one Pencil draws, so the open stroke's end got lost.
    @discardableResult
    mutating func add(_ samples: [PenSample], nowUs: UInt64, id: Int) -> Bool {
        var samples = samples[...]
        if id == abandonedId {
            samples = samples.drop { $0.phase == .move }
            if samples.isEmpty { return false }
            abandonedId = nil
        }
        if contact != nil, id != contactId, samples.first?.phase != .down { return false }
        contactId = id
        for sample in samples { take(sample, nowUs) }
        flush(nowUs)
        return true
    }

    /// Makes what is due: the next copy of an end, or a repeat of a pen that is down and still. Cancels the stroke instead
    /// when the PC has already lifted the pen, or when its samples stopped long ago.
    mutating func tick(_ nowUs: UInt64) {
        if let copy = copies.first {
            guard microseconds(from: lastCopyUs, to: nowUs) >= Self.terminalGapUs else { return }
            copies.removeFirst()
            lastCopyUs = nowUs
            frame([copy.sample], copy.stroke, nowUs)
        } else if var still = contact, microseconds(from: lastSentUs, to: nowUs) >= Self.keepaliveUs {
            guard !wasLifted(nowUs), microseconds(from: contactSampleUs, to: nowUs) < Self.staleContactUs else {
                return cancel(nowUs)
            }
            still.phase = .move
            still.timeUs = nowUs
            contact = still
            frame([still], stroke, nowUs)
        }
    }

    /// Ends an open stroke, for when its own end may never come.
    mutating func cancel(_ nowUs: UInt64) {
        endContact(nowUs, nowUs)
        flush(nowUs)
    }

    /// For a new session of the PC: nothing of the stroke so far goes to it. The latest touch's moves are ignored until it
    /// lifts, hovers or goes down again, also when the stroke was cancelled already.
    mutating func abandon() {
        abandonedId = contactId
        contact = nil
        isInRange = false
        batch = []
        copies = []
    }

    /// A sample counts as well as a frame: those of one `add` wait in the batch.
    private func wasLifted(_ nowUs: UInt64) -> Bool {
        microseconds(from: max(lastSentUs, contactSampleUs), to: nowUs) > Self.contactTimeoutUs
    }

    private mutating func take(_ given: PenSample, _ nowUs: UInt64) {
        var sample = given
        if abs(microseconds(from: nowUs, to: sample.timeUs)) > Self.maxTimeSkewUs { sample.timeUs = nowUs }
        switch sample.phase {
        case .down:
            begin(sample, nowUs)
        case .move:
            // The down may be missing. And a stroke that the PC has lifted can't go on.
            if contact == nil || wasLifted(nowUs) { return begin(sample, nowUs) }
            touch(sample, nowUs)
        case .hover:
            // The pen whose stroke is open now hovers, so its tip was lifted.
            endContact(sample.timeUs, nowUs, as: .up)
            // A leave repeated now would take the hovering pen out of range.
            copies.removeAll { $0.sample.phase == .leave }
            isInRange = true
            position = (sample.x, sample.y)
            batch.append(sample.with(eraser: eraser))
        case .up:
            guard contact != nil else { return }
            contact = nil
            end(atLastPosition(sample.with(eraser: strokeErases)), nowUs)
        case .cancel:
            endContact(sample.timeUs, nowUs)
        case .leave:
            endContact(sample.timeUs, nowUs)
            guard isInRange else { return }
            isInRange = false
            end(atLastPosition(sample), nowUs)
        }
    }

    private mutating func begin(_ given: PenSample, _ nowUs: UInt64) {
        endContact(given.timeUs, nowUs)
        flush(nowUs)
        // The new stroke takes the place of the old one's remaining copies.
        copies = []
        stroke &+= 1
        strokeErases = eraser
        var sample = given
        sample.phase = .down
        touch(sample, nowUs)
    }

    private mutating func touch(_ given: PenSample, _ nowUs: UInt64) {
        let sample = given.with(eraser: strokeErases)
        contact = sample
        contactSampleUs = nowUs
        isInRange = true
        position = (sample.x, sample.y)
        batch.append(sample)
    }

    /// An end's own position can't be trusted: the surface may have lost its size.
    private func atLastPosition(_ given: PenSample) -> PenSample {
        var sample = given
        (sample.x, sample.y) = position
        return sample
    }

    /// Ends where the pen last touched.
    private mutating func endContact(_ timeUs: UInt64, _ nowUs: UInt64, as phase: PenPhase = .cancel) {
        guard var last = contact else { return }
        contact = nil
        last.phase = phase
        last.pressure01 = 0
        last.timeUs = timeUs
        end(last, nowUs)
    }

    /// Makes the frame of an end and queues its copies. When an earlier one still has copies waiting, this one waits its
    /// turn, so that the PC never gets a leave between the copies of an up.
    private mutating func end(_ sample: PenSample, _ nowUs: UInt64) {
        var count = Self.terminalCopies
        if copies.isEmpty {
            batch.append(sample)
            lastCopyUs = nowUs
            count -= 1
        }
        copies += Array(repeating: Copy(sample: sample, stroke: stroke), count: count)
        flush(nowUs)
    }

    private mutating func flush(_ nowUs: UInt64) {
        var rest = batch[...]
        batch = []
        while !rest.isEmpty {
            frame(Array(rest.prefix(Self.maxSamples)), stroke, nowUs)
            rest = rest.dropFirst(Self.maxSamples)
        }
    }

    private mutating func frame(_ samples: [PenSample], _ stroke: UInt16, _ nowUs: UInt64) {
        var real = samples
        for i in real.indices {
            // Times never go back: a repeat is stamped now, and an older sample can follow it.
            lastSampleUs = max(lastSampleUs, real[i].timeUs)
            real[i].timeUs = lastSampleUs
        }
        lastSentUs = nowUs
        outgoing.append(
            Outgoing(
                frame: PenFrame(stroke: stroke, sentUs: nowUs, real: real),
                endsStroke: real.contains { $0.phase.isEnd }))
    }
}

extension PenPhase {
    fileprivate var isEnd: Bool {
        switch self {
        case .up, .cancel, .leave: true
        case .hover, .down, .move: false
        }
    }
}

extension PenSample {
    fileprivate func with(eraser: Bool) -> PenSample {
        var sample = self
        if eraser { sample.traits.insert(.eraser) }
        return sample
    }
}
