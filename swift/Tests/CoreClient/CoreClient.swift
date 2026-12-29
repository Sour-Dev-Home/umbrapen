import Foundation
import Umbrapen

/// The iPad app without its screen, for `SwiftCoreTests` of the agent: it runs the core's public side, as the app will, and has
/// a line of text for every call and every answer. The test holds the network's and the clock's end. One thing isn't public: the
/// agent listens on the loopback address here, which an app refuses.
///
/// For tests only: it takes a pairing code from anyone, so no product of the package names it.
@main
enum CoreClient {
    static func main() {
        let pad = Pad()
        // One command at a time, and `done` after everything that it caused, so that the test never has to wait and see.
        while let line = readLine() {
            let words = line.split(separator: " ").map(String.init)
            guard pad.obey(words) else {
                // Without the line: it can hold a pairing code.
                say("unknown \(words.first ?? "")")
                exit(1)
            }
            say("done")
        }
    }
}

private func say(_ line: String) {
    FileHandle.standardOutput.write(Data((line + "\n").utf8))
}

/// Both clocks are the test's. The Pencil's has another zero than the PC's, as on a real iPad.
private final class Clock: SessionClock {
    var us: UInt64 = 0
    var continuous: Duration { .microseconds(us) }
    var touchUs: UInt64 { us + 7_000_000_000 }
}

/// In memory in place of the Keychain. It outlives the session, as the Keychain outlives the app.
private final class Storage: PairingStorage {
    var pairings = StoredPairings()

    func load() -> StoredPairings { pairings }
    func save(_ pairings: StoredPairings) { self.pairings = pairings }
    func delete() { pairings = StoredPairings() }
}

/// One connection. Its number says which one the test means.
private final class Pipe: FrameTransport {
    let number: Int
    let onEvent: (TransportEvent) -> Void

    init(number: Int, onEvent: @escaping (TransportEvent) -> Void) {
        self.number = number
        self.onEvent = onEvent
    }

    var bufferedBytes: Int { 0 }
    func send(_ datagram: [UInt8]) { say("send \(number) \(hex(datagram))") }
    func close() { say("close \(number)") }
}

private final class Network: TransportOpener {
    private(set) var pipes: [Pipe] = []

    func open(_ address: PCAddress, onEvent: @escaping (TransportEvent) -> Void) -> any FrameTransport {
        let pipe = Pipe(number: pipes.count, onEvent: onEvent)
        pipes.append(pipe)
        say("open \(pipe.number) \(address.host):\(address.port)")
        return pipe
    }
}

/// The app's part in the picture connection, without a socket, a decoder or a screen.
private final class Pictures {
    private var offer: MirrorOffer?
    private var reader: PictureReader?
    /// What the app has been given and hasn't dealt with.
    private var token: PictureToken?

    /// Every notice ends what was there before.
    func told(_ notice: MirrorNotice) {
        reader?.stop()
        reader = nil
        offer = if case .offered(let new, _) = notice { new } else { nil }
    }

    func open() {
        reader = offer.flatMap { PictureReader($0) }
        offer = nil
        if let reader { perform(reader.open()) }
    }

    func receive(_ packet: [UInt8]) {
        if let reader { perform(reader.receive(packet)) }
    }

    func tick(_ us: UInt64) {
        if let reader { perform(reader.tick(nowUs: us)) }
    }

    /// The picture is on the screen, or gone from it.
    func handled() {
        if let reader, let token { perform(reader.handled(token)) }
    }

    private func perform(_ step: PictureStep) {
        for answer in step.answers { say("answer \(hex(answer))") }
        switch step.event {
        case .picture(let picture, let token):
            self.token = token
            say("picture \(picture.view) \(picture.width) \(picture.height) \(picture.jpeg.count)")
        case .tiles(let tiles, let token):
            self.token = token
            say("tiles \(tiles.pieces.count)")
        case .paused(let token):
            self.token = token
            say("paused")
        case .ended: say("over")
        case nil: break
        }
    }
}

private final class Pad {
    private let clock = Clock()
    private let network = Network()
    private var storage = Storage()
    private var session: ClientSession
    private let pictures = Pictures()

    init() {
        session = Self.launch(clock, network, storage, pictures)
    }

    private static func launch(
        _ clock: Clock, _ network: Network, _ storage: Storage, _ pictures: Pictures, hasOwnFeel: Bool = false
    ) -> ClientSession {
        ClientSession(
            opener: network, clock: clock, storage: storage, deviceName: "Test pad",
            capabilities: hasOwnFeel ? [.angles, .coalesced, .ownPenFeel] : [.angles, .coalesced],
            surface: { SurfaceSize(widthPt: 960, heightPt: 540) },
            onStatus: { say("status \($0)") },
            onView: { say($0.map { "view \($0.number) \($0.view.left) \($0.view.top)" } ?? "view none") },
            onMirroring: {
                pictures.told($0)
                say("mirror \(text($0))")
            },
            onCurve: { say("curve \(text($0))") }, allowed: .all)
    }

    private static func text(_ curve: PCCurve) -> String {
        let points = curve.points.map { " \($0.along) \($0.up)" }.joined()
        return "\(curve.start) \(curve.end) \(curve.power)\(points)"
    }

    /// With the offer's keys, because the test can be the picture connection. They open nothing but the test's own.
    private static func text(_ notice: MirrorNotice) -> String {
        switch notice {
        case .offered(let offer, let address):
            let keys = "\(hex(offer.agentKey.bytes)) \(hex(offer.clientKey.bytes))"
            return "offered \(address.host):\(address.port) \(offer.mirroring) \(keys)"
        case .lost: return "lost"
        case .ended: return "ended"
        }
    }

    /// False for a command that it doesn't know.
    func obey(_ words: [String]) -> Bool {
        switch words.first {
        // The app was killed: nothing says goodbye.
        case "relaunch": session = Self.launch(clock, network, storage, pictures)
        // The same with an update that has a pen feel of its own.
        case "relaunchWithOwnFeel": session = Self.launch(clock, network, storage, pictures, hasOwnFeel: true)
        case "openPictures": pictures.open()
        case "handled": pictures.handled()
        case "connect": session.connect()
        case "stop": session.stop()
        case "suspend": session.suspend()
        case "touch": say("signalled \(session.sendMirrorSignal(.touch, timeUs: clock.touchUs))")
        case "stopMirroring": say("signalled \(session.sendMirrorSignal(.stop, timeUs: clock.touchUs))")
        case "stored": say("stored \(id(storage.pairings.proven)) \(id(storage.pairings.unproven))")
        default: return obey(words.first ?? "", Array(words.dropFirst()))
        }
        return true
    }

    private func obey(_ command: String, _ rest: [String]) -> Bool {
        let numbers = rest.compactMap(Double.init)
        switch (command, rest.count) {
        // With the time, because each test's clock starts again.
        case ("install", 1):
            guard let us = UInt64(rest[0]) else { return false }
            clock.us = us
            storage = Storage()
            session = Self.launch(clock, network, storage, pictures)
        case ("tick", 1):
            guard let us = UInt64(rest[0]) else { return false }
            clock.us = us
            session.tick()
            pictures.tick(us)
        case ("pictures", 1):
            guard let packet = bytes(rest[0]) else { return false }
            pictures.receive(packet)
        // A release's code has a space in it.
        case ("pair", 1), ("pair", 2):
            guard let code = PairingCode(rest.joined(separator: " ")) else { return false }
            session.pair(with: code)
        case ("opened", 1): return tell(rest, .opened)
        case ("closed", 1): return tell(rest, .closed)
        case ("received", 2):
            guard let datagram = bytes(rest[1]) else { return false }
            return tell(rest, .received(datagram))
        // The stroke, the phase, the place and the pressure.
        case ("draw", 5):
            guard numbers.count == 5, let stroke = UInt16(rest[0]),
                let phase = UInt8(rest[1]).flatMap(PenPhase.init(rawValue:))
            else { return false }
            let sample = PenSample(
                timeUs: clock.touchUs, x: Float(numbers[2]), y: Float(numbers[3]), pressure01: Float(numbers[4]),
                phase: phase)
            let frame = PenFrame(stroke: stroke, sentUs: clock.touchUs, real: [sample])
            say("drawn \(session.send(frame, endsStroke: phase == .up))")
        case ("want", 3):
            guard numbers.count == 3 else { return false }
            let wanted = WantedView(
                timeUs: clock.touchUs, left: Float(numbers[0]), top: Float(numbers[1]), size: Float(numbers[2]))
            say("wanted \(session.sendView(wanted) != nil)")
        default: return false
        }
        return true
    }

    private func tell(_ rest: [String], _ event: TransportEvent) -> Bool {
        guard let number = Int(rest[0]), network.pipes.indices.contains(number) else { return false }
        network.pipes[number].onEvent(event)
        return true
    }

    /// Never the key.
    private func id(_ pairing: StoredPairing?) -> String { pairing.map { hex($0.keyId) } ?? "none" }
}

private func hex(_ bytes: [UInt8]) -> String {
    bytes.map { ($0 < 16 ? "0" : "") + String($0, radix: 16, uppercase: true) }.joined()
}

private func bytes(_ hex: String) -> [UInt8]? {
    let digits = Array(hex)
    guard digits.count.isMultiple(of: 2) else { return nil }
    let bytes = stride(from: 0, to: digits.count, by: 2).compactMap { UInt8(String(digits[$0...$0 + 1]), radix: 16) }
    return bytes.count * 2 == digits.count ? bytes : nil
}
