/// Remembers which of the last 64 counters were accepted (spec-v0 §5). Ask with `isNew` before decrypting, and call
/// `accept` only after decryption succeeded, so a forged packet changes nothing.
struct ReplayWindow {
    private static let size: UInt64 = 64  // The bits of `seen`.

    private var highest: UInt64?
    /// Bit n is set when `highest - n` was accepted.
    private var seen: UInt64 = 0

    func isNew(_ counter: UInt64) -> Bool {
        guard let highest, counter <= highest else { return true }
        let age = highest - counter
        return age < Self.size && seen & (1 << age) == 0
    }

    /// Records a counter for which `isNew` was true.
    mutating func accept(_ counter: UInt64) {
        guard let highest else {
            self.highest = counter
            seen = 1
            return
        }
        if counter <= highest {
            seen |= 1 << (highest - counter)
        } else {
            // Swift's `<<` gives 0 when every bit is shifted out.
            seen = seen << (counter - highest) | 1
            self.highest = counter
        }
    }
}
