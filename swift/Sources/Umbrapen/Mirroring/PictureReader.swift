/// Which event the app has dealt with. Only the reader that made it takes it, and only until it was answered.
public struct PictureToken: Sendable, Equatable {
    /// One reader's own. The token holds it, so no later reader's can get the same address.
    fileprivate final class Owner: Sendable {}

    fileprivate let owner: Owner
    /// The number that the answer carries.
    fileprivate let number: UInt64

    public static func == (one: PictureToken, other: PictureToken) -> Bool {
        one.owner === other.owner && one.number == other.number
    }
}

/// What the app does next.
public enum PictureEvent: Sendable, Equatable {
    /// Decode it, ask `isCurrent(_:)` right before drawing, draw it, then call `handled(_:)`. **A backdrop that comes while no
    /// picture of the view shows,** so also after "paused", isn't drawn: call `handled(_:)` at once, as the page does. If a
    /// picture that is still current can't be decoded, call `stop()`, close the connection and wipe what shows.
    case picture(Picture, PictureToken)
    /// Only for an app with `Capabilities.takesTiles`: what changed of the last picture of the view. Compare its `view` and
    /// `canvas` with that picture's. Decode all pieces and compare each one's size, ask `isCurrent(_:)`, paint them into that
    /// picture and show them all at once, then call `handled(_:)`. If one can't be decoded, show none and do as for a
    /// picture. **Without pieces** paint nothing, and call `handled(_:)` at the display's next update, when pieces that
    /// came now would have been answered: the time must not tell that it was empty. **The app answers pieces sooner than that
    /// today, so the time does tell** (ADR 0023, "Step 4 as written": open).
    case tiles(PictureTiles, PictureToken)
    /// Remove the last picture and its backdrop from the screen and from memory, don't only cover them, and then call
    /// `handled(_:)`.
    case paused(PictureToken)
    /// Close the connection and wipe what shows. The reader takes nothing more; a new offer needs a new one.
    case ended
}

/// What comes of one call.
public struct PictureStep: Sendable, Equatable {
    /// Packets to send now, in this order, one per WebSocket message.
    public var answers: [[UInt8]] = []
    public var event: PictureEvent?
}

/// The iPad's end of one picture connection (spec-v0 §5, "Mirroring"): opens each packet, hands over what the app must show,
/// and answers only what was shown or wiped. It has no socket, thread or clock; the app does what each step says, sets
/// `maxPacketBytes` on its socket and calls `tick(nowUs:)`.
///
/// **One reader per offer and connection.** A connection that dropped needs a new offer. The PC takes no second reader's
/// packets, and one gives nothing away: what an answer says depends on its counter alone, so the same counter and key never
/// seal two different answers. Keep it so.
///
/// **No picture is skipped, also when a newer one waits already.** The PC takes the answer to a picture of the view as "it is on
/// the screen": after a pause or a loss it then gives the pen back. The next one that waits comes with the next `handled(_:)`.
///
/// A class, because a copy would use a counter again with the same key. Not `Sendable`, so the compiler keeps it in one place
/// at a time. That should be the main actor, where the app draws; only the decoding belongs elsewhere.
public final class PictureReader {
    /// The largest packet that the PC sends. The app sets it as its socket's limit for one message, so that no larger one is
    /// ever held in memory.
    public static let maxPacketBytes = PictureChannel.Side.agent.maxPacketBytes

    /// Whether the PC may have packets of these sizes on their way at once, as they came and keep-alives included (spec-v0 §5,
    /// "Tiles", "On their way"): two of any size, or up to four that are small together. **An app that lets packets wait before it
    /// hands them over asks this too,** or a PC that doesn't keep to it could fill its memory. It passes the sizes of those it holds
    /// itself, with the new one. Those that it has handed over the reader counts.
    public static func mayBeOnTheirWay(_ packetBytes: [Int]) -> Bool {
        if packetBytes.count <= maxOfAnySize { return true }
        // Each alone first, so that the sum can't overflow.
        return packetBytes.count <= maxSmall && packetBytes.allSatisfy { $0 <= maxSmallBytesTogether }
            && packetBytes.reduce(0, +) <= maxSmallBytesTogether
    }

    private static let maxOfAnySize = 2
    private static let maxSmall = 4
    private static let maxSmallBytesTogether = 128_000

    /// A packet that passed every check, and what is left to do for its answer.
    private enum Taken {
        case picture(Picture)
        case tiles(PictureTiles)
        case paused
        case nothing
    }

    /// The PC sends a keep-alive after 1 s without a packet, and "paused" as often. It gives up after 3 s too.
    private static let maxSilentUs: Int64 = 3_000_000

    private let channel: PictureChannel
    private let owner = PictureToken.Owner()
    /// What was taken and isn't answered yet, the oldest first.
    private var waiting: [(taken: Taken, packetBytes: Int)] = []
    /// Of the last whole picture that was taken, also while that one still waits: packets are checked in their order.
    private var canvas: PictureCanvas?
    /// Whether the app has been given the oldest one that waits.
    private var isHandedOver = false
    /// The number that the next answer carries.
    private var nextAnswer: UInt64 = 0
    /// The first tick after the last packet or, if that came later, after the app had dealt with it.
    private var silentSinceUs: UInt64?
    private var isStopped = false

    /// Nil for an offer whose keys aren't 32 bytes or don't differ, which the decoder already refuses. Drop the offer
    /// afterwards: it holds the keys too.
    public init?(_ offer: MirrorOffer) {
        guard let channel = PictureChannel(offer) else { return nil }
        self.channel = channel
    }

    /// Once the connection is open: its first packet. A second call does nothing.
    public func open() -> PictureStep {
        guard !isStopped, nextAnswer == 0 else { return PictureStep() }
        var step = PictureStep()
        answer(in: &step)
        return step
    }

    /// One binary WebSocket message, in the order of arrival. For any other message call `stop()` and close the connection.
    /// Bytes that can't be taken end it for good.
    public func receive(_ packet: [UInt8]) -> PictureStep {
        guard !isStopped else { return PictureStep() }
        guard nextAnswer > 0, Self.mayBeOnTheirWay(waiting.map(\.packetBytes) + [packet.count]),
            let bytes = channel.open(packet), case .success(let content) = PictureCodec.decode(bytes),
            let taken = take(content)
        else { return fail() }
        silentSinceUs = nil
        waiting.append((taken, packet.count))
        return goOn()
    }

    /// Nil for what can't be shown: a JPEG that isn't as announced, or tiles that don't fit the last whole picture.
    private func take(_ content: PictureContent) -> Taken? {
        switch content {
        case .picture(let picture):
            guard picture.hasAWholeJpeg else { return nil }
            // A backdrop lies behind the canvas and changes nothing of it.
            if !picture.isBackdrop { canvas = PictureCanvas(beginningWith: picture) }
            return .picture(picture)
        case .tiles(let packet) where packet.pieces.isEmpty:
            return canvas.map { .tiles($0.withoutPieces) } ?? .nothing
        case .tiles(let packet):
            return canvas?.tiles(of: packet).map(Taken.tiles)
        case .paused:
            canvas = nil
            return .paused
        case .nothing:
            return .nothing
        }
    }

    /// **The app must call it several times a second** for as long as the connection lasts, with a clock that never goes back:
    /// nothing else notices a connection that died without a word. Ends it after 3 s without a packet. The time in which the
    /// app decodes and draws doesn't count, nor the time before `open()`. **Hand over the packets that have arrived first:** after
    /// the main actor was blocked for 3 s, a tick before them ends a connection that is well.
    public func tick(nowUs: UInt64) -> PictureStep {
        guard !isStopped, !isHandedOver, nextAnswer > 0 else {
            silentSinceUs = nil
            return PictureStep()
        }
        guard let silentSinceUs else {
            silentSinceUs = nowUs
            return PictureStep()
        }
        return microseconds(from: silentSinceUs, to: nowUs) < Self.maxSilentUs ? PictureStep() : fail()
    }

    /// Whether to draw this event's picture. **Ask right before drawing, in the same turn on the main actor:** a decode can
    /// finish after `stop()` or an end, and its picture must not come back then.
    public func isCurrent(_ token: PictureToken) -> Bool {
        !isStopped && isHandedOver && token == PictureToken(owner: owner, number: nextAnswer)
    }

    /// The picture is on the screen, or for "paused" the last one is gone from it. A token of another reader, or one that was
    /// answered or stopped, does nothing.
    public func handled(_ token: PictureToken) -> PictureStep {
        guard isCurrent(token) else { return PictureStep() }
        isHandedOver = false
        waiting.removeFirst()
        var step = PictureStep()
        guard answer(in: &step) else { return step }
        let next = goOn()
        // An end takes the answer with it: the connection closes.
        return next.event == .ended ? next : PictureStep(answers: step.answers + next.answers, event: next.event)
    }

    /// The connection is gone, the app hides or the user stopped it. The keys and the pictures that wait are dropped, and
    /// nothing is taken or answered any more. No event follows: the app itself closes the connection and wipes what shows.
    public func stop() {
        isStopped = true
        isHandedOver = false
        waiting = []
        canvas = nil
        channel.close()
    }

    /// Answers what needs nothing from the app, up to the first that does.
    private func goOn() -> PictureStep {
        var step = PictureStep()
        while !isHandedOver, let content = waiting.first {
            let token = PictureToken(owner: owner, number: nextAnswer)
            switch content.taken {
            case .picture(let picture): step.event = .picture(picture, token)
            case .tiles(let tiles): step.event = .tiles(tiles, token)
            case .paused: step.event = .paused(token)
            case .nothing:
                waiting.removeFirst()
                guard answer(in: &step) else { return step }
                continue
            }
            isHandedOver = true
        }
        return step
    }

    /// False when it can't be sealed, which ends the connection.
    @discardableResult
    private func answer(in step: inout PictureStep) -> Bool {
        // Of the counter alone, as the type says.
        guard let message = try? PictureCodec.answer(shown: nextAnswer), let packet = try? channel.seal(message) else {
            step = fail()
            return false
        }
        nextAnswer += 1
        step.answers.append(packet)
        return true
    }

    private func fail() -> PictureStep {
        stop()
        return PictureStep(event: .ended)
    }
}
