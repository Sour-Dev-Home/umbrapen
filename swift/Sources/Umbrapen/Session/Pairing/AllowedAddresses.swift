/// Where the app may connect to at all. It is asked before each connection, wherever the address comes from: another one
/// could take the `key_id`, and with it the home's public address, to a server on the internet
/// (docs/find-the-pc-again.md, "The address rule").
package enum AllowedAddresses: Sendable {
    /// A PC in a home network, on the port of the PC's program. The only one that an app can have.
    case home
    /// For this package's own tests, whose PC listens on the loopback address.
    case all

    func contains(_ address: PCAddress) -> Bool {
        switch self {
        case .home: address.isAtHome
        case .all: true
        }
    }
}

extension PCAddress {
    /// As in agent/src/App/ConnectionParts.cs. It is the same on every PC.
    private static let agentPort: UInt16 = 47810

    /// 10.x, 172.16 to 172.31 and 192.168.x, with the port of the PC's program.
    var isAtHome: Bool {
        guard port == Self.agentPort else { return false }
        return switch (ipv4[0], ipv4[1]) {
        case (10, _), (172, 16...31), (192, 168): true
        default: false
        }
    }
}

extension PairingCode {
    /// Whether it leads to a PC in a home network. `ClientSession` refuses any other; an app that asks first can leave a
    /// running session alone.
    public var isFromHome: Bool { address.isAtHome }
}
