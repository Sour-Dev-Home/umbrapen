- URL: https://hub.docker.com/_/swift ; https://github.com/swiftlang/swift-docker/blob/main/6.3/ubuntu/24.04/Dockerfile
- Read: 2026-12-23
- Licence: swift-docker is Apache-2.0; Swift is Apache-2.0 with a Runtime Library Exception (`/usr/share/swift/LICENSE.txt` in the image)
- Commit: swift-docker 8d5f628fceb89091841e9408c5eeeac66f658eee (from the image's own annotation); the Dockerfile was read on main at 0a868d6d7fe17a6d7b4fcd64c1f2425fee3edc98

## The image, from `docker buildx imagetools inspect swift:6.3.3-noble`

- Index: `sha256:d537278870c89bf370127584b7953f11885b9255b64970e681f7473a7cebfbc6`. The tag `6.3-noble` had the same
  digest on that day.
- linux/amd64: `sha256:bceddd2bdca3bbe8380556b0243c8eaa472d8a77861de97bd3d24263f881513b`, created 2026-12-16.
- linux/arm64: `sha256:c6a247eee4793ce770f28e90aaabbccf90aa980ff7fe8f4694682250c5c2526f`.
- `org.opencontainers.image.source`: `https://github.com/swiftlang/swift-docker.git`, folder `6.3/ubuntu/24.04`.
- Base: `ubuntu:24.04`. `swift --version` in it: `Swift version 6.3.3 (swift-6.3.3-RELEASE)`. It holds `swift format`
  6.3.3 too.

## The Dockerfile, in short

It is built from Ubuntu 24.04 packages and the toolchain archive of `https://download.swift.org`
(`SWIFT_VERSION=swift-6.3.3-RELEASE`), whose signature file it also fetches; the signing key's id is
`52BB7E3DE28A71BE22EC05FFEF80A866B47A981F`.
