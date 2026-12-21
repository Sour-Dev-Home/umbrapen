- URL: https://docs.github.com/en/actions/how-tos/deploy/deploy-to-third-party-platforms/sign-xcode-applications
- Read: 2026-12-21
- Licence: GitHub Docs content is CC-BY-4.0 (github/docs repository); quoted for review
- Commit: n/a
- Page title: "Installing an Apple certificate on macOS runners for Xcode development"

## Excerpts

Secrets the page says to create (names verbatim):
- `BUILD_CERTIFICATE_BASE64`: "Your Apple signing certificate." (p12, Base64)
- `P12_PASSWORD`: "The password for your Apple signing certificate."
- `BUILD_PROVISION_PROFILE_BASE64`: "Your Apple provisioning profile."
- `KEYCHAIN_PASSWORD`: "A keychain password."

Self-hosted runners:
> the keychain and provisioning profile might still exist on the runner
(the page recommends a final step with `if: ${{ always() }}` that deletes them)

The page does not mention an Apple Account login on the runner: it signs with an exported certificate and profile.
