- URL: https://learn.microsoft.com/en-us/windows/apps/publish/store-policies (version 7.20, published 2026-09-15) ;
  https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/app-capability-declarations (updated 2026-12-03) ;
  https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/manage-submission-options (updated 2026-08-17)
- Read: 2026-12-25
- Licence: quoted for review (Microsoft Learn)
- Commit: not recorded; read as web pages

## Restricted capabilities at submission

- "When you upload packages for your submission, we will detect whether any restricted capabilities are declared. If we do so,
  you will be required to provide details about how your product uses each capability on the Submission options page."
- "For each capability, tell us why your app needs to declare the capability and how it is used. Be sure to provide as much
  detail as possible".
- "If we don't approve your use of the capability, your submission will fail certification".
- "You generally will not have to repeat the capability approval process when you submit updates to your app (unless you
  declare additional capabilities)."

## Store policies that matter here

- 10.1.1: "All aspects of your product, including metadata, should accurately describe the functions, features, user experience
  and any important limitations of your product, including required or supported input devices."
- 10.2: "Your product must not jeopardize or compromise user security, or the security or functionality of the device, system or
  related systems."
- 10.2.4: "Your product may depend on non-integrated software (such as another product, module, or
  service) to deliver its primary functionality if you disclose the dependency at the beginning of the description in metadata."
- 10.2.7: "Your product must clearly communicate and enable a user's ability to cleanly uninstall and remove your product".
- 10.2.8: "You are required to use supported methods and must obtain user consent to change any user's Windows settings,
  preferences, settings UI, or modify the user's Windows experience in any way. Unsupported methods include but are not limited
  to use of accessibility APIs or undocumented or unsupported APIs in unsupported ways."
- 10.3: "The product must be testable. If it is not possible to test your product for any reason ... your product may fail this
  requirement."
- 10.5.1: "Product types that inherently have access to Personal Information must always have privacy policies. These include,
  but are not limited to, Desktop Bridge and Win32 products."
- 10.6: "The capabilities you declare must legitimately relate to the functions of your product ... You must not circumvent
  operating system checks for capability usage."

Notes for certification: "If we can't fully test your submission, it may fail certification." Include "Steps to access hidden or
locked features".

## Not found

No rule in the policies names injected input or a port on the local network. Read on 2026-12-25: the lines with `input`,
`network`, `port `, `accessib` or `capabilit`. The control: the same search finds 10.1.1 (input devices), 10.2.8 (accessibility
APIs), 10.6 (capabilities) and the XBOX network rules of 10.13.
