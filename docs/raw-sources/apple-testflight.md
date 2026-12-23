- URL: https://developer.apple.com/help/app-store-connect/test-a-beta-version/testflight-overview/ ;
  https://developer.apple.com/help/app-store-connect/test-a-beta-version/add-internal-testers/ ;
  https://developer.apple.com/help/app-store-connect/test-a-beta-version/stop-testing-a-build/ ;
  https://developer.apple.com/help/app-store-connect/reference/app-uploads/app-build-statuses/ ;
  https://developer.apple.com/help/app-store-connect/manage-builds/upload-builds/ ;
  https://developer.apple.com/help/app-store-connect/create-an-app-record/add-a-new-app/ ;
  https://testflight.apple.com/
- Read: 2026-12-23
- Licence: quoted for review (Apple Inc.)
- Commit: n/a

## Excerpts (verbatim)

TestFlight overview:
> You can test a build for up to 90 days.

> For builds to be eligible for TestFlight, they must include application identifiers within the provisioning profiles.

> you can add external testers (up to 10,000 people) and internal testers (up to 100 App Store Connect users with access
> to your content) to test your app. If you invite external testers, your beta build may require review.

> Testers install the free TestFlight app on their devices. Then they use their invitation email or a public link to
> accept invitations, install your app, send feedback, and get updates.

> Your build becomes unavailable for testers after 90 days.

Add internal testers:
> Required role: Account Holder, Admin, App Manager, Developer, or Marketing.

> You can choose to automatically distribute builds to internal groups or add them manually.

> If automatic distribution isn't enabled, you must manually add all builds to the group.

> Internal testers can download and test all builds for 90 days.

TestFlight's page for testers, "Managing automatic updates":
> you’ll be prompted to turn on automatic updates. This allows the latest available beta builds to install automatically.
> [...] Automatic updates can be turned off at any time.

> Open TestFlight and go to the app’s page. Under App Information, turn Automatic Updates On or Off. (iOS or iPadOS)

Stop testing a build: the steps end with "Click Expire Build."

App build statuses, "Expired":
> Your build can't be used for testing with TestFlight because it has passed its 90-day availability window.

Upload builds:
> Required role: Account Holder, Admin, App Manager, or Developer.

> The build string is used to uniquely identify the build throughout the system.

The page names Xcode, the App Store Connect API, `altool` and Transporter as ways to upload.

Add a new app:
> Required role: Account Holder, App Manager, or Admin.

## Not found on these pages
- What an app that is already installed does when its 90 days are over, or when its build is expired by hand.
- What name a tester sees as the developer's.
