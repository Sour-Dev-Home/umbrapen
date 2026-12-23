- URL: https://developer.apple.com/programs/enroll/ ;
  https://developer.apple.com/help/account/membership/enrolling-in-the-app/ ;
  https://developer.apple.com/help/account/membership/program-enrollment/ ;
  https://developer.apple.com/help/app-store-connect/manage-app-information/overview-of-export-compliance/ ;
  https://developer.apple.com/tutorials/data/documentation/bundleresources/information-property-list/itsappusesnonexemptencryption.json
- Read: 2026-12-23
- Licence: quoted for review (Apple Inc.)
- Commit: n/a

## Enrolling (verbatim)

> If you’re an individual or sole proprietor/single person business, you’ll need an Apple Account with two-factor
> authentication turned on and be the legal age* of majority in your region. Make sure to use your legal name in the first
> and last name fields of your Apple Account.

> The Apple Developer Program is 99 USD per membership year. Prices may vary by region

> If you are a sole proprietor/single-person business, you must join as an individual and your legal name will appear as
> the seller.

In the Apple Developer app: an iPhone or iPad with Touch ID, Face ID or a passcode, or a Mac. "You must use the same device
for the entire enrollment process." "Take a picture of your photo ID." A membership bought in the app "will renew as an
auto-renewable subscription".

## Encryption (verbatim)

> If your app uses, accesses, contains, implements, or incorporates encryption, and you intend to upload, test, and
> distribute it, you need to determine your export compliance requirements in App Store Connect.

> The US Government defines "non-standard cryptography" as any implementation of “cryptography” involving the
> incorporation or use of proprietary or unpublished cryptographic functionality, including encryption algorithms or
> protocols that have not been adopted or approved by a duly recognized international standards body [...] and haven’t
> otherwise been published.

> If you don’t have the ITSAppUsesNonExemptEncryption key in your app’s Info.plist file, App Store Connect walks you
> through an export compliance questionnaire every time you upload a new version of your app.

More on this subject: `apple-export-compliance.md`.
