/// The device keys that may open a session: normally one, and two after a pairing whose end isn't known (spec-v0 §5, "Two
/// stored pairings").
struct DeviceKeys {
    /// One may be chance: a pause on the PC, or a gap in the Wi-Fi.
    private static let silentTriesNeeded = 2

    struct Device {
        var address: PCAddress
        var keys: PairingKeys
        /// The PC gave the key, but may not have saved it.
        var isUnproven: Bool
        var wasAnswered = false
        var silentTries: UInt8 = 0
    }

    /// The first is the one in use.
    private var devices: [Device]

    /// The new one first. Empty when nothing usable is stored.
    init(_ stored: StoredPairings = StoredPairings()) {
        devices = [(stored.unproven, true), (stored.proven, false)].compactMap { pairing, isUnproven in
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

    /// A try got no answer: the other one is next. Nothing is given up for it, because anyone can keep an answer back.
    mutating func unanswered(_ attempt: HandshakeAttempt) {
        guard devices.count > 1 else { return }
        if attempt.wasSilent, devices[0].silentTries < Self.silentTriesNeeded { devices[0].silentTries += 1 }
        devices.append(devices.removeFirst())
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
        guard let new = onTrial, !new.wasAnswered, new.silentTries >= Self.silentTriesNeeded,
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
