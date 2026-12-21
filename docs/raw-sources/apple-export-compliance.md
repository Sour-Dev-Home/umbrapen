- URL: https://developer.apple.com/tutorials/data/documentation/security/complying-with-encryption-export-regulations.md ; https://developer.apple.com/help/app-store-connect/manage-app-information/overview-of-export-compliance ; https://www.bis.gov/learn-support/encryption-controls/annual-self-classification
- Read: 2026-12-21
- Licence: quoted for review
- Commit: n/a

Apple doc:
> "If you distribute your app outside the U.S. or Canada, your app is subject to U.S. export laws, regardless of where your legal entity is based. If your app uses, accesses, contains, implements, or incorporates encryption, this is considered an export of encryption software"
> "Set the value to `NO` if your app—including any third-party libraries it links against—doesn't use encryption, or if it only uses forms of encryption that are exempt from export compliance documentation requirements. Otherwise, set it to `YES`."
> "Typically, the use of encryption that's built into the operating system—for example, when your app makes HTTPS connections using URLSession—is exempt from export documentation upload requirements, whereas the use of proprietary encryption is not."
> "If your app uses exempt forms of encryption, you might alternatively be required to submit a year-end self-classification report to the U.S. government. (If you use non-exempt encryption and provide documentation to Apple, the self-classification report isn't necessary.)"
Overview page: "it's your responsibility to review the Export Administration Regulation to determine whether your app's use of encryption requires a formal classification (CCATS) from BIS."
BIS: report required for items exported under "License Exception ENC - 740.17(b)(1)"; "must be received by BIS and the ENC Encryption Request Coordinator no later than February 1 of the following year"; "No self-classification report is required if no exports or reexports" occurred that year.
Not found in Apple text: whether third-party-library crypto (e.g. self-bundled Noise/ChaCha20) counts as "built into the OS" exempt.
