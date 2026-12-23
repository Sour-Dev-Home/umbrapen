/// The only random numbers of a session: a new key pair for each handshake. The app can't pass its own: a repeated key pair
/// would break the encryption, and a key made in here never lies in an array.
protocol EphemeralKeySource {
    func next() -> EphemeralKey
}

struct SystemEphemeralKeys: EphemeralKeySource {
    func next() -> EphemeralKey { EphemeralKey() }
}
