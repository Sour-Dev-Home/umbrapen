/// A part of the PC's monitor by its edges, in the monitor's pixels, which it need not hold wholly.
public struct MonitorPart: Sendable, Equatable {
    public var left: Double
    public var top: Double
    public var right: Double
    public var bottom: Double

    public init(left: Double, top: Double, right: Double, bottom: Double) {
        self.left = left
        self.top = top
        self.right = right
        self.bottom = bottom
    }

    public init(_ edges: PixelEdges) {
        self.init(
            left: Double(edges.left), top: Double(edges.top), right: Double(edges.right), bottom: Double(edges.bottom))
    }

    var width: Double { right - left }
    var height: Double { bottom - top }

    /// Where a place of the monitor lies on the surface while this part shows, in fractions of the surface from its top left
    /// corner; below 0 or above 1 for one outside. The part is as large as it fits, in the middle, as the PC maps the pen
    /// (spec-v0 §5, "The view"). Nil when the part or the surface has no size.
    public func place(ofPixelX x: Double, y: Double, on surface: SurfaceSize) -> (x: Double, y: Double)? {
        guard let box = box(on: surface) else { return nil }
        return (
            (box.left + (x - left) * box.width / width) / Double(surface.widthPt),
            (box.top + (y - top) * box.height / height) / Double(surface.heightPt)
        )
    }

    /// The pixel under a place of the surface, given in the same fractions. A place beside the part counts as its edge, as it
    /// does on the PC.
    func pixel(atX x: Double, y: Double, on surface: SurfaceSize) -> (x: Double, y: Double)? {
        guard let box = box(on: surface) else { return nil }
        let (across, down) = (x * Double(surface.widthPt) - box.left, y * Double(surface.heightPt) - box.top)
        return (
            left + max(0, min(across / box.width, 1)) * width,
            top + max(0, min(down / box.height, 1)) * height
        )
    }

    /// Also one that lies up to `within` pixels beside it.
    func holds(_ pixel: (x: Double, y: Double), within: Double) -> Bool {
        pixel.x >= left - within && pixel.x <= right + within && pixel.y >= top - within && pixel.y <= bottom + within
    }

    /// What this part covers of the surface. Beside it the surface stays empty. Nil when the part or the surface has no size.
    public func box(on surface: SurfaceSize) -> SurfaceBox? {
        guard surface.isUsable, width > 0, height > 0 else { return nil }
        let (across, down) = (Double(surface.widthPt), Double(surface.heightPt))
        /// Points of the surface to a pixel of the monitor.
        let scale = min(across / width, down / height)
        let size = (width: width * scale, height: height * scale)
        return SurfaceBox(
            left: (across - size.width) / 2, top: (down - size.height) / 2, width: size.width, height: size.height)
    }
}

/// A part of the drawing surface, in points from its top left corner.
public struct SurfaceBox: Sendable, Equatable {
    public var left: Double
    public var top: Double
    public var width: Double
    public var height: Double
}

extension ShownView {
    /// As `MonitorPart.place(ofPixelX:y:on:)`, for the PC's own view.
    public func place(ofPixelX x: Double, y: Double, on surface: SurfaceSize) -> (x: Double, y: Double)? {
        MonitorPart(view).place(ofPixelX: x, y: y, on: surface)
    }
}
