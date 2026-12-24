/// What one of the agent's packets holds.
enum PictureContent: Equatable {
    case picture(Picture)
    /// The last picture must go.
    case paused
    /// A keep-alive, or a type of a newer minor version: it is answered, and nothing else.
    case nothing
}

/// What the packets of the picture connection hold (spec-v0 §5, "Mirroring"). The agent's aren't §3 messages, whose length
/// field is too small for a picture.
enum PictureCodec {
    /// The header this version knows. A newer one may be longer.
    static let headerBytes = 23
    /// What is left of the agent's largest packet after its header and tag.
    static let maxBytes = PictureChannel.Side.agent.maxPacketBytes - PictureChannel.overheadBytes
    /// The longer side of a picture (ADR 0016).
    static let maxSidePixels: UInt16 = 1920

    private enum ContentType {
        static let picture: UInt8 = 1
        static let keepAlive: UInt8 = 2
        static let paused: UInt8 = 3
    }

    /// Any bytes are safe. The JPEG itself isn't looked at.
    static func decode(_ bytes: [UInt8]) -> Result<PictureContent, DecodeError> {
        do throws(DecodeError) {
            return .success(try content(of: bytes))
        } catch {
            return .failure(error)
        }
    }

    /// The client's only message: how many of the agent's packets it has dealt with.
    static func answer(shown: UInt64) throws(EncodeError) -> [UInt8] {
        var message: [UInt8] = []
        // As the page numbers them.
        let numbered = Message(seq: UInt32(truncatingIfNeeded: shown), body: .pictureShown(PictureShown(shown: shown)))
        try Codec.encode(numbered, into: &message)
        return message
    }

    private static func content(of bytes: [UInt8]) throws(DecodeError) -> PictureContent {
        guard let type = bytes.first else { throw .tooShort }
        guard bytes.count <= maxBytes else { throw .outOfRange }
        switch type {
        case ContentType.picture: return .picture(try picture(in: bytes))
        case ContentType.keepAlive, ContentType.paused:
            guard bytes.count == 1 else { throw .lengthMismatch }
            return type == ContentType.paused ? .paused : .nothing
        default: return .nothing
        }
    }

    private static func picture(in bytes: [UInt8]) throws(DecodeError) -> Picture {
        guard bytes.count > headerBytes else { throw .truncated }
        var reader = BodyReader(Array(bytes[1..<headerBytes]))
        // Where the JPEG starts. A newer minor version may send a longer header, whose extra bytes are ignored.
        let start = Int(reader.integer(UInt8.self))
        guard start >= headerBytes, start <= bytes.count else { throw .lengthMismatch }
        guard start < bytes.count else { throw .truncated }
        let picture = Picture(
            view: reader.integer(), width: reader.integer(), height: reader.integer(), left: reader.float(),
            top: reader.float(), right: reader.float(), bottom: reader.float(), jpeg: Array(bytes[start...]))
        try check(picture)
        return picture
    }

    private static func check(_ p: Picture) throws(DecodeError) {
        let sides = 1...maxSidePixels
        guard sides.contains(p.width), sides.contains(p.height) else { throw .outOfRange }
        guard ![p.left, p.top, p.right, p.bottom].contains(where: \.isNaN) else { throw .notANumber }
        guard p.left >= 0, p.left < p.right, p.right <= 1, p.top >= 0, p.top < p.bottom, p.bottom <= 1 else {
            throw .outOfRange
        }
    }
}
