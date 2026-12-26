/// The size of the drawing area on the iPad, in points.
public struct SurfaceSize: Sendable, Equatable {
    public var widthPt: Float
    public var heightPt: Float

    public init(widthPt: Float, heightPt: Float) {
        self.widthPt = widthPt
        self.heightPt = heightPt
    }

    /// The PC refuses any other.
    var isUsable: Bool { widthPt > 0 && heightPt > 0 && widthPt.isFinite && heightPt.isFinite }
}

/// The pen session, opened with the device key: `Hello`, then pen frames, taps and buttons (spec-v0 §5, "Session
/// lifetime").
struct PenSession {
    private static let helloEvery = Duration.milliseconds(250)
    /// Late movement is worth nothing, so it is dropped while more than one full datagram waits in the transport
    /// (web/src/session/penPhase.ts has the figures).
    private static let maxBufferedBytes = 1200

    let link: SessionLink
    /// True once the PC has acknowledged a `Hello`: from then on it takes pen input.
    private(set) var isReady = false
    /// The last that the PC told in this session.
    var view: ShownView?
    /// What the first `HelloAck` told, until the app has it.
    private(set) var untoldCurve: PCCurve?
    private let capabilities: Capabilities
    private var isHelloDue = true
    private var nextHello: Duration
    private var told: SurfaceSize?

    init(link: SessionLink, capabilities: Capabilities, now: Duration) {
        self.link = link
        self.capabilities = capabilities
        nextHello = now
    }

    /// Says `Hello` until it is acknowledged, at first and after every change of size.
    mutating func tick(_ now: Duration, surface: SurfaceSize) {
        guard surface.isUsable else { return }
        if surface != told {
            isHelloDue = true
            nextHello = now
        }
        guard isHelloDue, now >= nextHello else { return }
        nextHello = now + Self.helloEvery
        told = surface
        link.send(
            .hello(
                Hello(
                    minVersion: WireFormat.version, maxVersion: WireFormat.version, clientKind: .native,
                    capabilities: capabilities, surfaceWidthPt: surface.widthPt, surfaceHeightPt: surface.heightPt)))
    }

    mutating func acknowledged(_ ack: HelloAck) {
        if !isReady { untoldCurve = ack.curve }
        isReady = true
        isHelloDue = false
    }

    /// The curve that the app must still hear of. Nil from then on.
    mutating func takeCurve() -> PCCurve? {
        defer { untoldCurve = nil }
        return untoldCurve
    }

    /// False when it was dropped. The end of a stroke never waits for room: it must arrive, however late.
    func send(_ input: MessageBody, endsStroke: Bool = false) -> Bool {
        guard isReady, endsStroke || link.bufferedBytes <= Self.maxBufferedBytes else { return false }
        return link.send(input) != nil
    }

    /// For what must not make the pen wait. Gives the message's `seq`, or nil when it was dropped.
    func sendIfNothingWaits(_ message: MessageBody) -> UInt32? {
        guard isReady, link.bufferedBytes == 0 else { return nil }
        return link.send(message)
    }
}
