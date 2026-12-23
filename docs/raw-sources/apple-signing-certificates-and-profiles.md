- URL: https://developer.apple.com/help/account/certificates/certificates-overview/ ;
  https://developer.apple.com/help/account/certificates/cloud-managed-certificates/ ;
  https://developer.apple.com/help/account/certificates/create-a-certificate-signing-request/ ;
  https://developer.apple.com/help/account/certificates/revoke-a-certificate/ ;
  https://developer.apple.com/help/account/provisioning-profiles/create-an-app-store-provisioning-profile/ ;
  https://developer.apple.com/help/account/provisioning-profiles/create-an-ad-hoc-provisioning-profile/
- Read: 2026-12-23
- Licence: quoted for review (Apple Inc.)
- Commit: n/a

## Excerpts (verbatim)

Certificates overview:
> Use development certificates to run your app on Apple devices and enable app capabilities during testing, and
> distribution certificates to distribute your app or upload it to App Store Connect.

> Only the Account Holder or Admin role can create distribution certificates (if you’re enrolled as an individual, you
> are the Account Holder).

"iOS Distribution Certificate (App Store)", under "Expired or revoked certificates":
> If your Apple Developer Program membership is valid, your existing apps on the App Store won’t be affected. However,
> you’ll no longer be able to upload new apps or updates signed with the expired or revoked certificate to App Store
> Connect. Builds already uploaded to App Store Connect but not yet submitted for App Review may be marked as Invalid
> Binary if they were signed with a revoked certificate.

Revoke a certificate:
> Provisioning profiles that contain a revoked certificate become invalid.

Create an App Store Connect provisioning profile:
> Uploading an app to App Store Connect requires an app record registered with an explicit App ID.

> An App Store provisioning profile contains a single distribution certificate.

Its steps ask for the App ID, the distribution certificate and a name. **They don't ask for a device.** Control: the
ad hoc page, read the same day, does:
> Before you begin, you need an App ID, a single distribution certificate, and multiple registered devices.

> Select the devices you want to use for testing, then click Continue.

Cloud-managed certificates:
> In Xcode 13 or later, Xcode will cloud sign any apps or software for distribution when you’re using the Xcode
> Organizer archive and distribution workflow. Additional permissions are available in App Store Connect to enable
> Admins and Developers to sign apps and software with these certificates.

Create a certificate signing request: the page describes Keychain Access on a Mac. For two other certificate types it
gives `openssl genrsa` and `openssl req -new` commands.

## Not found on these pages
- That Apple accepts a signing request for a distribution certificate made with OpenSSL on Windows.
- What a revoked certificate does to a TestFlight build that is already installed.
- Which role an App Store Connect API key needs for cloud signing.
