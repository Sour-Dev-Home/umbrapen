/// A part of the monitor as the wire has it (spec-v0 §5, "The view"). `left` and `top` are in fractions of the monitor. A
/// part of size 1 is the smallest one in the surface's shape that holds the whole monitor; what of a part would lie beside
/// the monitor leaves a strip of the surface empty.
struct ViewPart: Equatable {
    var left: Double
    var top: Double
    var size: Double
}

/// In points: where the finger is and 0, or the point between two and how far apart they are.
struct Fingers: Equatable {
    var x: Double
    var y: Double
    var apart: Double
}

/// Of a finger, in points a second.
struct Speed: Equatable {
    var x: Double
    var y: Double
}

/// What the view may move over, and what it is shown on, which has a size. The PC has the last word on all of this, in
/// agent/src/Core/Pen/PenView.cs. The page's twin is web/src/page/viewPlace.ts, and docs/protocol/vectors/views.json and
/// input/place.json keep the three together.
struct ViewFrame {
    private static let minSize = 0.1
    /// The PC rounds to whole pixels. A hair more, for what the numbers here lose.
    private static let roundingPx = 1.001
    /// Closer fingers count as this far apart: the space between two finger tips is no zoom any more.
    private static let minApart = 40.0
    /// Of the zoom buttons (ADR 0014, "Zoom and Move by buttons").
    private static let zoomStep = 1.5

    var area: MonitorPart
    var surface: SurfaceSize

    /// How many times wider than the area's shape the surface's shape is.
    private var shape: Double {
        Double(surface.widthPt) / Double(surface.heightPt) / (area.width / area.height)
    }

    /// What a part of this size covers, in fractions of the area.
    private func sides(_ size: Double) -> (width: Double, height: Double) {
        (min(1, size * max(1, shape)), min(1, size * max(1, 1 / shape)))
    }

    /// Where a session begins: the largest part in the middle that fills the surface.
    var start: ViewPart {
        let size = min(shape, 1 / shape).limited(to: Self.minSize...1)
        let (width, height) = sides(size)
        return ViewPart(left: (1 - width) / 2, top: (1 - height) / 2, size: size)
    }

    func isAtStart(_ view: MonitorPart) -> Bool {
        isRounded(start, view)
    }

    /// Whether the PC's view is this part, but for its whole pixels.
    func isRounded(_ part: ViewPart, _ view: MonitorPart) -> Bool {
        let exact = edges(part)
        return [
            view.left - exact.left, view.top - exact.top, view.width - exact.width, view.height - exact.height,
        ].allSatisfy { abs($0) <= Self.roundingPx }
    }

    func part(_ view: MonitorPart) -> ViewPart {
        let (across, down) = (Double(surface.widthPt), Double(surface.heightPt))
        return ViewPart(
            left: (view.left - area.left) / area.width, top: (view.top - area.top) / area.height,
            size: max(view.width / across, view.height / down) / max(area.width / across, area.height / down))
    }

    /// What the PC will make of the part, but for its rounding to whole pixels.
    func edges(_ part: ViewPart) -> MonitorPart {
        let part = inside(part)
        let (width, height) = sides(part.size)
        let left = area.left + part.left * area.width
        let top = area.top + part.top * area.height
        return MonitorPart(left: left, top: top, right: left + width * area.width, bottom: top + height * area.height)
    }

    /// The part after a gesture that began at `part`: what was under the finger, or between the two, stays there.
    func moved(_ part: ViewPart, from: Fingers, to: Fingers) -> ViewPart {
        let zoom = max(to.apart, Self.minApart) / max(from.apart, Self.minApart)
        let size = (part.size / zoom).limited(to: Self.minSize...1)
        let (before, after) = (into(part.size, from), into(size, to))
        return inside(ViewPart(left: part.left + before.x - after.x, top: part.top + before.y - after.y, size: size))
    }

    /// The part one step of the zoom buttons closer or further away, as after a pinch around `line`, a pixel of the monitor.
    /// Around the middle when there is none, or when `part` doesn't show it.
    func zoomed(_ part: ViewPart, closer isCloser: Bool, around line: (x: Double, y: Double)?) -> ViewPart {
        let shown = edges(part)
        // A line that ends right at the edge counts, whatever the numbers here and the PC's rounding make of it.
        let place = line.flatMap {
            shown.holds($0, within: Self.roundingPx) ? shown.place(ofPixelX: $0.x, y: $0.y, on: surface) : nil
        }
        let (x, y) = place ?? (0.5, 0.5)
        func fingers(_ apart: Double) -> Fingers {
            Fingers(x: x * Double(surface.widthPt), y: y * Double(surface.heightPt), apart: apart)
        }
        let (near, far) = (fingers(Self.minApart), fingers(Self.minApart * Self.zoomStep))
        return isCloser ? moved(part, from: near, to: far) : moved(part, from: far, to: near)
    }

    /// Whether the part is as small or as large as one can be, but for the PC's whole pixels.
    func isAtLimit(_ part: MonitorPart, closer isCloser: Bool) -> Bool {
        let limit = edges(ViewPart(left: 0, top: 0, size: isCloser ? Self.minSize : 1))
        return abs(part.width - limit.width) <= Self.roundingPx && abs(part.height - limit.height) <= Self.roundingPx
    }

    /// The nearest part that lies inside the area and isn't too small.
    private func inside(_ part: ViewPart) -> ViewPart {
        let size = part.size.limited(to: Self.minSize...1)
        let (width, height) = sides(size)
        return ViewPart(
            left: part.left.limited(to: 0...(1 - width)), top: part.top.limited(to: 0...(1 - height)), size: size)
    }

    /// How far into a view of this size the fingers lie, in fractions of the area.
    private func into(_ size: Double, _ fingers: Fingers) -> (x: Double, y: Double) {
        guard let box = edges(ViewPart(left: 0, top: 0, size: size)).box(on: surface) else { return (0, 0) }
        let (width, height) = sides(size)
        return ((fingers.x - box.left) / box.width * width, (fingers.y - box.top) / box.height * height)
    }
}

extension Double {
    fileprivate func limited(to range: ClosedRange<Double>) -> Double {
        Swift.max(range.lowerBound, Swift.min(self, range.upperBound))
    }
}
