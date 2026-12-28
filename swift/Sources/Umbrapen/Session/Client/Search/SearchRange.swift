/// Where a search knocks: the other addresses of the iPad's own network, at most 253.
struct SearchRange {
    /// The nearest to the PC's old one first. Those that failed lately come last, in the order of `failed`.
    let places: [PCAddress]

    /// `failed` has the oldest failure first, so that each of them gets its turn again, however many there are. Nil for a network that isn't searched: larger than a /24, without room for two devices, or with a mask or an address that
    /// can't be right.
    init?(address: [UInt8], mask: [UInt8], router: [UInt8]?, near old: PCAddress, last failed: [PCAddress]) {
        guard let own = Self.number(address), let mask = Self.number(mask) else { return nil }
        let hosts = ~mask
        // 3 is a /30, 255 a /24. All its ones are at the end, or it is no mask.
        guard (3...255).contains(hosts), hosts & (hosts + 1) == 0 else { return nil }
        // The first address names the network, and the last one is everybody.
        guard (1..<hosts).contains(own & hosts) else { return nil }
        let router = router.flatMap(Self.number)
        let all = (1..<hosts).map { own & mask | $0 }.filter { $0 != own && $0 != router }
        let oldHost = Int(old.ipv4[3])
        // In a network of this size only the last number differs. After a new router it is still the best guess.
        func order(_ place: PCAddress) -> (Int, Int) {
            (failed.firstIndex(of: place).map { $0 + 1 } ?? 0, abs(Int(place.ipv4[3]) - oldHost))
        }
        places = all.compactMap { PCAddress(ipv4: Self.bytes($0), port: old.port) }.sorted { order($0) < order($1) }
    }

    private static func number(_ ipv4: [UInt8]) -> UInt32? {
        guard ipv4.count == PCAddress.ipv4Bytes else { return nil }
        return ipv4.reduce(0) { $0 << 8 | UInt32($1) }
    }

    private static func bytes(_ number: UInt32) -> [UInt8] {
        [24, 16, 8, 0].map { UInt8(truncatingIfNeeded: number >> $0) }
    }
}
