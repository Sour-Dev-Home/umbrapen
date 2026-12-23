/// For values that hold a secret: printing or dumping one shows its type and nothing else, so it is safe in a log by
/// mistake. All three are needed, as in `SecretKey`.
protocol HiddenContent: CustomStringConvertible, CustomDebugStringConvertible, CustomReflectable {}

extension HiddenContent {
    var description: String { "\(Self.self)(hidden)" }
    var debugDescription: String { description }
    var customMirror: Mirror { Mirror(self, children: []) }
}
