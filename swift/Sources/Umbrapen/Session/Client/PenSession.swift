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

    /// How long the PC has for a `HelloAck` that meets the address rule.
    private static let confirmsWithin = Duration.seconds(5)

    let link: SessionLink
    /// Where this session runs.
    let address: PCAddress
    /// True once the PC has acknowledged a `Hello` and said that it listens at `address`: from then on it takes pen input.
    private(set) var isReady = false
    /// Where the PC said that it listens, until its next `HelloAck`. It names no port, because every PC has the same.
    private(set) var stated: PCAddress?
    /// From the first `Hello` until the PC has confirmed its address.
    private var confirmsUntil: Duration?
    /// The last that the PC told in this session.
    var view: ShownView?
    /// What the first `HelloAck` told, until the app has it.
    private(set) var untoldCurve: PCCurve?
    private let capabilities: Capabilities
    private var isHelloDue = true
    private var nextHello: Duration
    private var told: SurfaceSize?

    init(link: SessionLink, address: PCAddress, capabilities: Capabilities, now: Duration) {
        self.link = link
        self.address = address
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
        if confirmsUntil == nil { confirmsUntil = now + Self.confirmsWithin }
        link.send(
            .hello(
                Hello(
                    minVersion: WireFormat.version, maxVersion: WireFormat.version, clientKind: .native,
                    capabilities: capabilities, surfaceWidthPt: surface.widthPt, surfaceHeightPt: surface.heightPt)))
    }

    /// True when the PC has had its time to confirm its address, and hasn't.
    func isOverdue(_ now: Duration) -> Bool {
        guard !isReady, let confirmsUntil else { return false }
        return now >= confirmsUntil
    }

    mutating func listens(at own: OwnAddress) {
        stated = PCAddress(ipv4: own.ipv4, port: address.port)
    }

    /// The address rule (docs/find-the-pc-again.md): false when the PC didn't say just before that it listens at `address`.
    /// Then a device in between may be passing everything on, and the session must end. Each `HelloAck` needs its own
    /// statement.
    mutating func acknowledged(_ ack: HelloAck) -> Bool {
        guard stated == address else { return false }
        stated = nil
        if !isReady { untoldCurve = ack.curve }
        isReady = true
        isHelloDue = false
        return true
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
