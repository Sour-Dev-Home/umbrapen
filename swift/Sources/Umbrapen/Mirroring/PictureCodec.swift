/// What one of the agent's packets holds.
enum PictureContent: Equatable {
    case picture(Picture)
    case tiles(TilesPacket)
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
    /// The longer one, with a canvas, the size of its tiles and the length of the JPEG. Only an app that takes tiles gets it.
    static let canvasHeaderBytes = 30
    /// The side of a tile is a multiple of this.
    static let tileUnitPixels = 16
    private static let tileUnits: ClosedRange<UInt8> = 2...8
    /// What is left of the agent's largest packet after its header and tag.
    static let maxBytes = PictureChannel.Side.agent.maxPacketBytes - PictureChannel.overheadBytes
    /// The longer side of a picture (ADR 0016).
    static let maxSidePixels: UInt16 = 1920

    private enum ContentType {
        static let picture: UInt8 = 1
        static let keepAlive: UInt8 = 2
        static let paused: UInt8 = 3
        static let tiles: UInt8 = 4
    }

    private enum Tiles {
        static let headerBytes = 7
        static let entryBytes = 9
        static let maxPieces = 32
        /// Columns or rows of the largest grid.
        static let maxPerSide = Int(maxSidePixels) / (Int(tileUnits.lowerBound) * tileUnitPixels)
        static let jpegKind: UInt8 = 1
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
        case ContentType.tiles: return .tiles(try tiles(in: bytes))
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
        var picture = Picture(
            view: reader.integer(), width: reader.integer(), height: reader.integer(), left: reader.float(),
            top: reader.float(), right: reader.float(), bottom: reader.float(), jpeg: [])
        try check(picture)
        var end = bytes.count
        if start >= canvasHeaderBytes {
            var longer = BodyReader(Array(bytes[headerBytes..<canvasHeaderBytes]))
            let canvas = longer.integer(UInt16.self)
            let tile = longer.integer(UInt8.self)
            let length = UInt64(longer.integer(UInt32.self))
            if canvas != 0 {
                guard picture.view != 0, tileUnits.contains(tile) else { throw .outOfRange }
                (picture.canvas, picture.tile) = (canvas, tile)
            }
            guard length <= UInt64(end - start) else { throw .truncated }
            // The rest is padding. 0: there is none.
            if length > 0 { end = start + Int(length) }
        }
        picture.jpeg = Array(bytes[start..<end])
        return picture
    }

    /// Every check that needs no canvas, before anything is copied.
    private static func tiles(in bytes: [UInt8]) throws(DecodeError) -> TilesPacket {
        guard bytes.count >= Tiles.headerBytes else { throw .truncated }
        var reader = BodyReader(Array(bytes[1..<Tiles.headerBytes]))
        let header = Int(reader.integer(UInt8.self))
        let view = reader.integer(UInt8.self)
        let canvas = reader.integer(UInt16.self)
        let count = Int(reader.integer(UInt8.self))
        let entry = Int(reader.integer(UInt8.self))
        guard header >= Tiles.headerBytes, header <= bytes.count, entry >= Tiles.entryBytes else {
            throw .lengthMismatch
        }
        guard count <= Tiles.maxPieces else { throw .outOfRange }
        let start = header + count * entry
        guard start <= bytes.count else { throw .truncated }
        guard count == 0 || (view != 0 && canvas != 0) else { throw .outOfRange }

        var packet = TilesPacket(view: view, canvas: canvas, pieces: [])
        var lengths: [UInt64] = []
        for index in 0..<count {
            let at = header + index * entry
            var fields = BodyReader(Array(bytes[at..<at + Tiles.entryBytes]))
            let kind = fields.integer(UInt8.self)
            // As `Int`: two of 255 don't fit in the byte that each came in.
            let piece = TilesPacket.Piece(
                column: Int(fields.integer(UInt8.self)), row: Int(fields.integer(UInt8.self)),
                columns: Int(fields.integer(UInt8.self)), rows: Int(fields.integer(UInt8.self)), jpeg: [])
            let length = UInt64(fields.integer(UInt32.self))
            guard kind == Tiles.jpegKind, piece.columns > 0, piece.rows > 0, length > 0,
                piece.column + piece.columns <= Tiles.maxPerSide, piece.row + piece.rows <= Tiles.maxPerSide
            else { throw .outOfRange }
            packet.pieces.append(piece)
            lengths.append(length)
        }
        guard lengths.reduce(0, +) <= UInt64(bytes.count - start) else { throw .truncated }

        var next = start
        for (index, length) in lengths.enumerated() {
            packet.pieces[index].jpeg = Array(bytes[next..<next + Int(length)])
            next += Int(length)
        }
        return packet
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
