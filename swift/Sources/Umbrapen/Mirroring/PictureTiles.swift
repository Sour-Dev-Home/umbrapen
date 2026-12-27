/// What changed of the last picture of the view (spec-v0 §5, "Tiles"; ADR 0023). Printing or dumping it never shows what is on
/// the screen.
public struct PictureTiles: Sendable, Equatable {
    /// A small picture for a part of the last whole one, in pixels of that one, from its top left corner.
    public struct Piece: Sendable, Equatable {
        public var left: Int
        public var top: Int
        public var width: Int
        public var height: Int
        /// Not decoded yet: apart from its size, its kind and its end marker, nothing about it was checked.
        public var jpeg: [UInt8]

        /// For an app's tests, as that of `PictureTiles`: the reader makes the real ones.
        public init(left: Int, top: Int, width: Int, height: Int, jpeg: [UInt8]) {
            self.left = left
            self.top = top
            self.width = width
            self.height = height
            self.jpeg = jpeg
        }
    }

    /// `Picture.view` and `Picture.canvas` of the whole picture that they change. **Compare both with the picture you hold,** and
    /// paint nothing into another one: then do as for a picture that can't be decoded.
    public var view: UInt8
    public var canvas: UInt16
    /// They lie inside the picture and none overlaps another. Without any there is nothing to paint, only to answer.
    public var pieces: [Piece]

    public init(view: UInt8, canvas: UInt16, pieces: [Piece]) {
        self.view = view
        self.canvas = canvas
        self.pieces = pieces
    }
}

/// A packet of tiles as it came. Where its pieces lie, only a canvas can tell.
struct TilesPacket: Equatable, HiddenContent {
    /// In tiles.
    struct Piece: Equatable, HiddenContent {
        var column: Int
        var row: Int
        var columns: Int
        var rows: Int
        var jpeg: [UInt8]
    }

    var view: UInt8
    var canvas: UInt16
    var pieces: [Piece]
}

/// The grid of tiles over the lasting picture that the app keeps of a view. It holds no pixels.
struct PictureCanvas: Equatable {
    private let view: UInt8
    private let number: UInt16
    private let width: Int
    private let height: Int
    private let side: Int
    private let columns: Int
    private let rows: Int

    /// Nil when no tiles follow this picture. Its fields have passed `PictureCodec`.
    init?(beginningWith picture: Picture) {
        guard picture.canvas != 0, picture.tile != 0 else { return nil }
        view = picture.view
        number = picture.canvas
        width = Int(picture.width)
        height = Int(picture.height)
        side = Int(picture.tile) * PictureCodec.tileUnitPixels
        columns = (width + side - 1) / side
        rows = (height + side - 1) / side
    }

    /// For a packet without pieces, whose own numbers mean nothing.
    var withoutPieces: PictureTiles { PictureTiles(view: view, canvas: number, pieces: []) }

    /// Nil when one of them isn't for this canvas, lies outside it, covers a tile that another one has, or has a JPEG of
    /// another size or kind. So all together are never larger than the canvas.
    func tiles(of packet: TilesPacket) -> PictureTiles? {
        guard packet.view == view, packet.canvas == number else { return nil }
        var isCovered = [Bool](repeating: false, count: columns * rows)
        var pieces: [PictureTiles.Piece] = []
        for piece in packet.pieces {
            guard piece.column + piece.columns <= columns, piece.row + piece.rows <= rows else { return nil }
            for row in piece.row..<piece.row + piece.rows {
                for tile in row * columns + piece.column..<row * columns + piece.column + piece.columns {
                    guard !isCovered[tile] else { return nil }
                    isCovered[tile] = true
                }
            }
            let left = piece.column * side
            let top = piece.row * side
            // The last column and row are cut off at the canvas's edge.
            let placed = PictureTiles.Piece(
                left: left, top: top, width: min(width, left + piece.columns * side) - left,
                height: min(height, top + piece.rows * side) - top, jpeg: piece.jpeg)
            guard JpegSize.isWhole(piece.jpeg, width: placed.width, height: placed.height) else { return nil }
            pieces.append(placed)
        }
        return PictureTiles(view: view, canvas: number, pieces: pieces)
    }
}

// All three, as in `SecretKey`.
extension PictureTiles: CustomStringConvertible, CustomDebugStringConvertible, CustomReflectable {
    public var description: String { "PictureTiles(hidden)" }
    public var debugDescription: String { description }
    public var customMirror: Mirror { Mirror(self, children: []) }
}

extension PictureTiles.Piece: CustomStringConvertible, CustomDebugStringConvertible, CustomReflectable {
    public var description: String { "Piece(hidden)" }
    public var debugDescription: String { description }
    public var customMirror: Mirror { Mirror(self, children: []) }
}
