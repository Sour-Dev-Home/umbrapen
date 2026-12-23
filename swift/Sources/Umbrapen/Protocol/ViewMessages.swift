// The messages about the view: the part of the drawing area that the iPad covers (spec-v0 §5, "The view").

/// The view that the iPad wants, in fractions of the drawing area: finite, but anywhere and of any size. The agent moves
/// it inside.
public struct WantedView: Sendable, Equatable {
    public var timeUs: UInt64
    public var left: Float
    public var top: Float
    /// Of the area's width and height alike, so the view keeps the area's proportions.
    public var size: Float

    public init(timeUs: UInt64, left: Float, top: Float, size: Float) {
        self.timeUs = timeUs
        self.left = left
        self.top = top
        self.size = size
    }
}

/// The view that counts now.
public struct ShownView: Sendable, Equatable {
    /// Never 0. A pen frame names it, and one that names another is dropped.
    public var number: UInt8
    /// The `seq` of the newest `WantedView` that the agent looked at; 0 = none.
    public var answers: UInt32
    public var monitorWidth: UInt16
    public var monitorHeight: UInt16
    /// The drawing area, inside the monitor.
    public var area: PixelEdges
    /// Inside the area.
    public var view: PixelEdges

    public init(
        number: UInt8, answers: UInt32, monitorWidth: UInt16, monitorHeight: UInt16, area: PixelEdges, view: PixelEdges
    ) {
        self.number = number
        self.answers = answers
        self.monitorWidth = monitorWidth
        self.monitorHeight = monitorHeight
        self.area = area
        self.view = view
    }
}

/// A part of the monitor by its edges, in the monitor's pixels. Right and bottom are outside it.
public struct PixelEdges: Sendable, Equatable {
    public var left: UInt16
    public var top: UInt16
    public var right: UInt16
    public var bottom: UInt16

    public init(left: UInt16, top: UInt16, right: UInt16, bottom: UInt16) {
        self.left = left
        self.top = top
        self.right = right
        self.bottom = bottom
    }

    /// Whether it holds at least one pixel and none from outside the other.
    public func isWithin(_ other: PixelEdges) -> Bool {
        left >= other.left && left < right && right <= other.right && top >= other.top && top < bottom
            && bottom <= other.bottom
    }
}
