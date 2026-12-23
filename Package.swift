// swift-tools-version: 6.3
// At the root because SwiftPM needs it there; the code is in swift/ (ADR 0006).
import PackageDescription

let strict: [SwiftSetting] = [.treatAllWarnings(as: .error)]

let package = Package(
    name: "Umbrapen",
    products: [.library(name: "Umbrapen", targets: ["Umbrapen"])],
    targets: [
        .target(name: "Umbrapen", path: "swift/Sources/Umbrapen", swiftSettings: strict),
        .testTarget(
            name: "UmbrapenTests", dependencies: ["Umbrapen"], path: "swift/Tests/UmbrapenTests",
            swiftSettings: strict),
    ],
    swiftLanguageModes: [.v6]
)
