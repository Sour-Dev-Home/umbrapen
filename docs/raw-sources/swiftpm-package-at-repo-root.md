- URL: https://github.com/swiftlang/swift-package-manager/blob/main/Sources/PackageManagerDocs/Documentation.docc/ReleasingPublishingAPackage.md ;
  https://github.com/swiftlang/swift-package-manager/blob/main/Sources/PackageLoading/PackageBuilder.swift (via Context7 `/swiftlang/swift-package-manager`)
- Read: 2026-12-21
- Licence: Apache-2.0 (swift-package-manager repository); quoted for review
- Commit: main on the date read (not pinned)

> Swift Package Manager expects a package to be remotely shared as a single Git repository, with a tag that conforms
> to a full semantic version, and a `Package.swift` manifest in the root of the repository.

Custom target paths: `PackageBuilder.findPath` accepts a relative `path:` resolved against the package root and throws
`ModuleError.targetOutsidePackage` only when it leaves the root, so `path: "swift/Sources/X"` is valid.
