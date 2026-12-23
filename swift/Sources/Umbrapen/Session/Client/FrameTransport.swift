/// One connection to the PC that carries datagrams (spec-v0 §7). On a WebSocket each is one binary message.
///
/// No call waits. An event may come from inside a call: the session handles it afterwards. The session, its transports and
/// their events all belong to one actor, such as the main one.
public protocol FrameTransport: AnyObject {
    /// Before it is open and after it closed, what is sent is lost, as in a network.
    func send(_ datagram: [UInt8])
    /// How much was taken but not sent yet.
    var bufferedBytes: Int { get }
    /// What was sent just before should still go out. Later events don't matter.
    func close()
}

public enum TransportEvent: Sendable {
    case opened
    case received([UInt8])
    /// It closed, or never opened.
    case closed
}

public protocol TransportOpener {
    /// Starts to connect and returns at once.
    func open(_ address: PCAddress, onEvent: @escaping (TransportEvent) -> Void) -> any FrameTransport
}
