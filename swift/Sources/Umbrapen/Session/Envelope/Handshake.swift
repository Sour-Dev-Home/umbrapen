/// A key id and the pre-shared key that goes with it: from the QR code, or a paired device's own.
struct PairingKeys: Sendable {
    var keyId: [UInt8]
    var key: SecretKey
}

/// Why a handshake can't start.
enum HandshakeError: Error, Equatable {
    /// The key isn't 32 bytes, or the key id isn't 16.
    case wrongKeySize
    /// The crypto library failed.
    case failed
}

/// One handshake of the client. The same `packet` is sent again until a reply is accepted or time runs out.
///
/// A class, so that no copy can accept the same reply a second time.
final class Handshake {
    /// The `HandshakeInit`.
    let packet: [UInt8]
    private let keyId: [UInt8]
    private var noise: NoiseInitiator?

    /// Only tests pass an ephemeral key.
    init(keys: PairingKeys, ephemeral: EphemeralKey = EphemeralKey()) throws(HandshakeError) {
        guard keys.keyId.count == WireFormat.keyIdBytes, keys.key.bytes.count == WireFormat.keyBytes else {
            throw .wrongKeySize
        }
        guard
            let noise = NoiseInitiator(
                prologue: Datagram.prologue(keyId: keys.keyId), psk: ProtectedKey(keys.key.bytes), ephemeral: ephemeral,
                payload: [])
        else { throw .failed }
        keyId = keys.keyId
        packet = Datagram.handshakeInit(keyId: keys.keyId, noiseMessage: noise.message)
        self.noise = noise
    }

    /// The channel, when this is the agent's true reply to `packet`. Anything else changes nothing. After the first
    /// channel there is never a second: the agent repeats its reply, and a second channel with the same keys would start
    /// its counters again. The handshake's secrets are dropped then too.
    func accept(_ datagram: [UInt8]) -> SecureChannel? {
        guard let message = Datagram.reply(in: datagram, for: keyId), let outcome = noise?.finish(message) else {
            return nil
        }
        noise = nil
        // The packet's fixed size leaves exactly 4 bytes.
        var payload = BodyReader(outcome.payload)
        return SecureChannel(
            sessionId: payload.integer(), sendKey: outcome.sendKey, receiveKey: outcome.receiveKey)
    }

    /// The reason of a `Refused` for this handshake. It isn't authenticated, so it is only a hint.
    func refusal(_ datagram: [UInt8]) -> RefusalReason? {
        Datagram.refusal(in: datagram, for: keyId)
    }
}
