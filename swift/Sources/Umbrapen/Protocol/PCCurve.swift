/// The pressure curve that the PC's user chose, as the PC tells it to an app that applies its own pen feel (spec-v0 §3 and
/// ADR 0017). One that the PC sent is always within the limits below.
///
/// Up to `start` the pen doesn't draw, and from `end` on it gives full pressure. Between them, the output is the `power` of
/// the way from `start` to `end`, which the points then change.
public struct PCCurve: Sendable, Equatable {
    /// A place on the curve that the user chose.
    public struct Point: Sendable, Equatable {
        /// Where it is on the way from `start` (0) to `end` (1).
        public var along: Float
        /// The pressure given there, 0...1.
        public var up: Float

        public init(along: Float, up: Float) {
            self.along = along
            self.up = up
        }
    }

    public static let maxPoints = 6

    /// 0...0.25
    public var start: Float
    /// 0.35...1
    public var end: Float
    /// 0.25...4. 1 is a straight line, less gives more pressure early.
    public var power: Float
    /// At most 6, from left to right. Neighbours, and the corners (0, 0) and (1, 1), are at least 0.04 apart in `along` and
    /// 0.001 in `up`.
    public var points: [Point]

    public init(start: Float, end: Float, power: Float, points: [Point] = []) {
        self.start = start
        self.end = end
        self.power = power
        self.points = points
    }

    /// Whether every number is within its limits. False for NaN.
    var isValid: Bool {
        // Sums of the distances are off by a few millionths. The PC allows the same.
        let slack: Float = 0.00001
        guard (0...0.25).contains(start), (0.35...1).contains(end), (0.25...4).contains(power),
            points.count <= Self.maxPoints
        else { return false }
        guard !points.isEmpty else { return true }
        var last = Point(along: 0, up: 0)
        for next in points + [Point(along: 1, up: 1)] {
            // Written so that NaN is refused.
            guard next.along - last.along >= 0.04 - slack, next.up - last.up >= 0.001 - slack else { return false }
            last = next
        }
        return true
    }
}
