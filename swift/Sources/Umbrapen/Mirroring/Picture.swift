/// One picture of the PC's monitor, or of a part of it (spec-v0 §5, "Mirroring"). Printing or dumping it never shows what is on
/// the screen.
public struct Picture: Sendable, Equatable {
    /// The number of the view it was made for; 0 for a backdrop.
    public var view: UInt8
    /// In pixels, 1 to 1920 each. The JPEG's own frame header says the same.
    public var width: UInt16
    public var height: UInt16
    /// The edges of the part of the monitor it shows, in fractions of the monitor, from its top left corner.
    public var left: Float
    public var top: Float
    public var right: Float
    public var bottom: Float
    /// Not decoded yet: apart from its size, its kind and its end marker, nothing about it was checked.
    public var jpeg: [UInt8]
    /// The number of the canvas that this picture begins, or 0 when no tiles follow it (spec-v0 §5, "Tiles").
    public var canvas: UInt16
    /// The side of a tile in units of 16 pixels, or 0 without a canvas.
    public var tile: UInt8

    /// Whether it shows the whole monitor, less sharp, for behind the last picture of the view. `PictureEvent.picture` says what
    /// to do with one that comes while no picture of the view shows.
    public var isBackdrop: Bool { view == 0 }

    public init(
        view: UInt8, width: UInt16, height: UInt16, left: Float, top: Float, right: Float, bottom: Float, jpeg: [UInt8],
        canvas: UInt16 = 0, tile: UInt8 = 0
    ) {
        self.view = view
        self.width = width
        self.height = height
        self.left = left
        self.top = top
        self.right = right
        self.bottom = bottom
        self.jpeg = jpeg
        self.canvas = canvas
        self.tile = tile
    }
}

// All three, as in `SecretKey`.
extension Picture: CustomStringConvertible, CustomDebugStringConvertible, CustomReflectable {
    public var description: String { "Picture(hidden)" }
    public var debugDescription: String { description }
    public var customMirror: Mirror { Mirror(self, children: []) }
}
