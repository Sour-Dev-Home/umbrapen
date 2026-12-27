/// The size a JPEG gives itself, read before anything decodes it: a decoder takes its memory by this size, not by the
/// picture's header. The marker layout is that of ITU-T T.81, annex B. It follows web/src/protocol/jpeg.ts, but takes only a
/// baseline JPEG. The agent makes no other (agent/tests/App.Tests/Capture/JpegKindTests.cs), and a progressive one can keep a
/// decoder busy with any number of scans.
struct JpegSize: Equatable {
    var width: UInt16
    var height: UInt16

    private enum Marker {
        static let fill: UInt8 = 0xFF
        static let start: UInt8 = 0xD8
        static let end: UInt8 = 0xD9
        static let scan: UInt8 = 0xDA
        static let hierarchical: UInt8 = 0xDE
        /// Frame headers, but for the Huffman tables, a reserved one and the arithmetic conditioning.
        static let frames: ClosedRange<UInt8> = 0xC0...0xCF
        static let notAFrame: [UInt8] = [0xC4, 0xC8, 0xCC]
        static let baseline: UInt8 = 0xC0

        /// 0x00 is no marker at all, 0x01 is TEM, 0xD0 to 0xD7 are restarts. The reserved ones from 0x02 to 0xBF define no
        /// length either. Read as a segment, one could hide the frame header that the decoder finds.
        static func hasNoLength(_ marker: UInt8) -> Bool { marker < 0xC0 || (0xD0...0xD7).contains(marker) }
    }

    /// Length, precision, height and width.
    private static let frameSizeBytes = 7

    init(width: UInt16, height: UInt16) {
        self.width = width
        self.height = height
    }

    /// From the only frame header before the first scan, or nil when that can't be told. Any bytes are safe.
    init?(in jpeg: [UInt8]) {
        guard jpeg.starts(with: [Marker.fill, Marker.start]) else { return nil }
        var size: JpegSize?
        var at = 2
        // Every round moves on by at least two bytes, or returns.
        while at < jpeg.count {
            guard jpeg[at] == Marker.fill, let place = jpeg[at...].firstIndex(where: { $0 != Marker.fill }) else {
                return nil
            }
            let marker = jpeg[place]
            if marker == Marker.scan || marker == Marker.end { break }
            guard !Marker.hasNoLength(marker), marker != Marker.start, marker != Marker.hierarchical else { return nil }
            at = place + 1
            guard let length = Self.u16(jpeg, at).map(Int.init), length >= 2, length <= jpeg.count - at else {
                return nil
            }
            if Marker.frames.contains(marker), !Marker.notAFrame.contains(marker) {
                guard marker == Marker.baseline, size == nil, length >= Self.frameSizeBytes,
                    let height = Self.u16(jpeg, at + 3), let width = Self.u16(jpeg, at + 5)
                else { return nil }
                size = JpegSize(width: width, height: height)
            }
            at += length
        }
        guard let size else { return nil }
        self = size
    }

    /// High byte first, as everything in a JPEG.
    private static func u16(_ bytes: [UInt8], _ at: Int) -> UInt16? {
        guard at + 1 < bytes.count else { return nil }
        return UInt16(bytes[at]) << 8 | UInt16(bytes[at + 1])
    }
}

extension JpegSize {
    /// Whether the JPEG gives itself this size and wasn't cut short: its last two bytes are the end marker. What follows the
    /// start of the first scan isn't searched, so whoever decodes it compares the size once more.
    static func isWhole(_ jpeg: [UInt8], width: Int, height: Int) -> Bool {
        guard jpeg.suffix(2).elementsEqual([Marker.fill, Marker.end]), let size = JpegSize(in: jpeg) else {
            return false
        }
        return Int(size.width) == width && Int(size.height) == height
    }
}

extension Picture {
    /// Whether the JPEG is whole and as large as the header says, whose size is within the limits.
    var hasAWholeJpeg: Bool { JpegSize.isWhole(jpeg, width: Int(width), height: Int(height)) }
}
