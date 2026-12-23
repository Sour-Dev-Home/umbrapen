// The cryptography of suite 1, and the only file that may use a crypto library (ADR 0007). Two libraries, one API:
// Apple's own on its systems, Apple's swift-crypto on Linux.
#if canImport(CryptoKit)
    private import CryptoKit
#else
    private import Crypto
#endif

/// 32 secret bytes: a pre-shared key, a chaining key or the key of one direction. The bytes can't be read back. The
/// library clears its copy when the last value that shares it is gone.
struct ProtectedKey: Sendable, HiddenContent {
    static let byteCount = 32
    static let tagBytes = 16
    /// Noise §5.1 reserves this counter: it is never sent or accepted.
    static let reservedCounter = UInt64.max

    private let key: SymmetricKey

    /// A key of another size than 32 bytes seals and opens nothing.
    init(_ bytes: [UInt8]) {
        key = SymmetricKey(data: bytes)
    }

    var hasRightSize: Bool { key.bitCount == Self.byteCount * 8 }

    private init(copying bytes: UnsafeRawBufferPointer) {
        key = SymmetricKey(data: bytes)
    }

    /// Nil when every byte is zero, which only an attacker's public key leads to. The libraries refuse that key too, but
    /// swift-crypto only since 5.1.2 (GHSA-rch3-xxjq-365j).
    init?(sharedSecret: UnsafeRawBufferPointer) {
        guard sharedSecret.contains(where: { $0 != 0 }) else { return nil }
        self.init(copying: sharedSecret)
    }

    /// Noise's HKDF (§4.3) is RFC 5869 with the chaining key, this one, as the salt and no info.
    func derive(_ count: Int, from input: [UInt8]) -> [ProtectedKey] {
        input.withUnsafeBytes { derive(count, from: $0) }
    }

    func derive(_ count: Int, from input: ProtectedKey) -> [ProtectedKey] {
        input.key.withUnsafeBytes { derive(count, from: $0) }
    }

    private func derive(_ count: Int, from input: UnsafeRawBufferPointer) -> [ProtectedKey] {
        // RFC 5869's first step is this HMAC. The library's own function for it takes the salt only as readable bytes.
        // `extracted` and what the library holds while it works aren't cleared from memory. In `split()`, `extracted` alone
        // gives the keys of both directions (swift/AGENTS.md, "Cryptography").
        let extracted = HMAC<SHA256>.authenticationCode(for: input, using: key)
        let output = HKDF<SHA256>.expand(
            pseudoRandomKey: extracted, info: [UInt8](), outputByteCount: count * Self.byteCount)
        return output.withUnsafeBytes { bytes in
            (0..<count).map { index in
                let start = index * Self.byteCount
                return ProtectedKey(copying: UnsafeRawBufferPointer(rebasing: bytes[start..<start + Self.byteCount]))
            }
        }
    }

    /// The SHA-256 hash of `start` followed by this key.
    func hash(after start: [UInt8]) -> [UInt8] {
        var hash = SHA256()
        hash.update(data: start)
        key.withUnsafeBytes { hash.update(bufferPointer: $0) }
        return Array(hash.finalize())
    }

    /// The ciphertext and its tag, or nil for the reserved counter. The caller never uses a counter twice.
    func seal(_ plaintext: [UInt8], counter: UInt64, authenticating associatedData: [UInt8]) -> [UInt8]? {
        guard let nonce = Self.nonce(counter),
            let box = try? ChaChaPoly.seal(plaintext, using: key, nonce: nonce, authenticating: associatedData)
        else { return nil }
        return Array(box.ciphertext) + box.tag
    }

    /// The plaintext, or nil when anything was altered or there is no room for a tag.
    func open(_ ciphertext: [UInt8], counter: UInt64, authenticating associatedData: [UInt8]) -> [UInt8]? {
        guard ciphertext.count >= Self.tagBytes, let nonce = Self.nonce(counter),
            let box = try? ChaChaPoly.SealedBox(
                nonce: nonce, ciphertext: ciphertext.dropLast(Self.tagBytes), tag: ciphertext.suffix(Self.tagBytes)),
            let plaintext = try? ChaChaPoly.open(box, using: key, authenticating: associatedData)
        else { return nil }
        return Array(plaintext)
    }

    /// Noise §12.3: 32 bits of zeros, then the counter in little-endian.
    private static func nonce(_ counter: UInt64) -> ChaChaPoly.Nonce? {
        guard counter != reservedCounter else { return nil }
        return try? ChaChaPoly.Nonce(data: [0, 0, 0, 0] + counter.littleEndianBytes)
    }
}

/// One side's key pair for one handshake.
struct EphemeralKey: Sendable, HiddenContent {
    static let publicKeyBytes = 32

    let publicKey: [UInt8]
    // Not named "key": gitleaks would take the type's name for a secret.
    private let pair: Curve25519.KeyAgreement.PrivateKey

    /// A new random one, from the system's generator.
    init() {
        self.init(Curve25519.KeyAgreement.PrivateKey())
    }

    /// For the fixed keys of test vectors. Nil unless there are 32 bytes.
    init?(vector bytes: [UInt8]) {
        guard let key = try? Curve25519.KeyAgreement.PrivateKey(rawRepresentation: bytes) else { return nil }
        self.init(key)
    }

    private init(_ pair: Curve25519.KeyAgreement.PrivateKey) {
        self.pair = pair
        publicKey = Array(pair.publicKey.rawRepresentation)
    }

    /// The secret that both sides share, or nil for a public key that gives none.
    func sharedSecret(with theirs: [UInt8]) -> ProtectedKey? {
        guard let theirs = try? Curve25519.KeyAgreement.PublicKey(rawRepresentation: theirs),
            let secret = try? pair.sharedSecretFromKeyAgreement(with: theirs)
        else { return nil }
        return secret.withUnsafeBytes { ProtectedKey(sharedSecret: $0) }
    }
}

func sha256(_ data: [UInt8]) -> [UInt8] {
    Array(SHA256.hash(data: data))
}
