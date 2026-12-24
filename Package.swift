// swift-tools-version: 6.3
// At the root because SwiftPM needs it there; the code is in swift/ (ADR 0006).
import PackageDescription

// Only on Linux, where scripts/check.sh builds this. Xcode silences the warnings of a package that an app uses, and the
// compiler refuses both together: "conflicting options '-warnings-as-errors' and '-suppress-warnings'".
let strict: [SwiftSetting] = [.treatAllWarnings(as: .error, .when(platforms: [.linux]))]

let package = Package(
    name: "Umbrapen",
    // CryptoKit needs newer systems than SwiftPM's defaults. iPadOS 26 is the app's lowest (ADR 0009); macOS is for tests.
    platforms: [.iOS(.v26), .macOS(.v26)],
    products: [.library(name: "Umbrapen", targets: ["Umbrapen"])],
    dependencies: [.package(url: "https://github.com/apple/swift-crypto.git", exact: "5.4.0")],
    targets: [
        .target(
            name: "Umbrapen",
            // On Apple systems CryptoKit takes its place, and nothing of the package is built.
            dependencies: [.product(name: "Crypto", package: "swift-crypto", condition: .when(platforms: [.linux]))],
            path: "swift/Sources/Umbrapen", swiftSettings: strict),
        // Only for the agent's SwiftCoreTests. No product names it, so an app that uses the library doesn't get it.
        .executableTarget(
            name: "CoreClient", dependencies: ["Umbrapen"], path: "swift/Tests/CoreClient", swiftSettings: strict),
        .testTarget(
            name: "UmbrapenTests", dependencies: ["Umbrapen"], path: "swift/Tests/UmbrapenTests",
            swiftSettings: strict),
    ],
    swiftLanguageModes: [.v6]
)
