/// The device keys that may open a session: normally one, and two after a pairing whose end isn't known (spec-v0 §5, "Two
/// stored pairings").
struct DeviceKeys {
    /// One may be chance: a pause on the PC, or a gap in the Wi-Fi.
    private static let silentTriesNeeded: UInt8 = 2

    struct Device {
        var address: PCAddress
        var keys: PairingKeys
        /// The PC gave the key, but may not have saved it.
        var isUnproven: Bool
        var wasAnswered = false
        /// Those that a `HelloAck` with the earlier key has confirmed.
        var silentTries: UInt8 = 0
        /// Its last try was silent too, but the PC may have answered nobody then.
        var hasUnconfirmedTry = false

        /// Capped, because what was stored can be any number.
        var allSilentTries: UInt8 { min(silentTries, DeviceKeys.silentTriesNeeded) + (hasUnconfirmedTry ? 1 : 0) }
    }

    /// The first is the one in use.
    private var devices: [Device]
    /// Another key is stored, but nothing may be sent to its address.
    private(set) var hasLeftOut = false

    /// The new one first. Empty when nothing usable is stored.
    init(_ stored: StoredPairings = StoredPairings(), at isAllowed: (PCAddress) -> Bool = { _ in true }) {
        let all = Self.read(stored)
        devices = all.filter { isAllowed($0.address) }
        hasLeftOut = devices.count < all.count
    }

    private static func read(_ stored: StoredPairings) -> [Device] {
        [(stored.unproven, true), (stored.proven, false)].compactMap { pairing, isUnproven in
            pairing.flatMap { pairing in
                pairing.keys.map {
                    Device(
                        address: pairing.address, keys: $0, isUnproven: isUnproven, wasAnswered: pairing.wasAnswered,
                        silentTries: pairing.silentTries)
                }
            }
        }
    }

    init(new address: PCAddress, _ keys: PairingKeys) {
        devices = [Device(address: address, keys: keys, isUnproven: true)]
    }

    var current: Device? { devices.first }

    /// The new one, while there is an earlier one too.
    var onTrial: Device? { devices.count > 1 ? devices.first(where: \.isUnproven) : nil }

    /// A try got no answer: the other one is next. Nothing is given up for it, because anyone can keep an answer back. When
    /// the earlier one gets none either, as from a paused PC, the silence before it says nothing about the new one.
    mutating func unanswered(_ attempt: HandshakeAttempt) {
        guard devices.count > 1 else { return }
        let isNew = devices[0].isUnproven
        for index in devices.indices { devices[index].hasUnconfirmedTry = isNew && index == 0 && attempt.wasSilent }
        devices.append(devices.removeFirst())
    }

    /// The other one is next, and nothing is noted: this try wasn't made where the key was stored for, or it had an answer.
    mutating func next() {
        if devices.count > 1 { devices.append(devices.removeFirst()) }
    }

    /// The first one that isn't in `tried` is next. False when all are.
    mutating func next(notIn tried: Set<[UInt8]>) -> Bool {
        guard let index = devices.firstIndex(where: { !tried.contains($0.keys.keyId) }) else { return false }
        devices = Array(devices[index...] + devices[..<index])
        return true
    }

    /// The PC listens at another address now. The other key moves too if it had the same one: a new key is dropped for its
    /// silence only where the earlier one is answered (`settledKeyId`). What was silent at the old address wasn't this PC.
    mutating func moved(to address: PCAddress) {
        guard let old = current?.address, old != address else { return }
        for index in devices.indices {
            if devices[index].address == old { devices[index].address = address }
            devices[index].hasUnconfirmedTry = false
        }
    }

    /// The PC's `HelloAck` came for the earlier one: a silent try with the new one just before it counts from now on.
    mutating func confirmSilence() {
        for index in devices.indices {
            devices[index].silentTries = devices[index].allSilentTries
            devices[index].hasUnconfirmedTry = false
        }
    }

    /// The PC gave a valid reply to the current one, so it knows that key.
    mutating func answered() {
        if !devices.isEmpty { devices[0].wasAnswered = true }
    }

    /// The current one's id when the PC's `HelloAck` settles that it alone stays. A new one goes only when it was silent
    /// often enough, never had an answer, and the earlier one's answer came from the same address.
    var settledKeyId: [UInt8]? {
        guard let current else { return nil }
        if current.isUnproven { return current.keys.keyId }
        guard let new = onTrial, !new.wasAnswered, new.allSilentTries >= Self.silentTriesNeeded,
            new.address == current.address
        else { return nil }
        return current.keys.keyId
    }

    /// The others are no longer stored.
    mutating func settle() {
        devices = Array(devices.prefix(1))
        if !devices.isEmpty { devices[0].isUnproven = false }
    }

    /// The PC removed the current one. The other one is next, if there is one.
    mutating func removeCurrent() {
        devices = Array(devices.dropFirst())
    }
}
