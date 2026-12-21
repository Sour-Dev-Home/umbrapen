- URL: https://developer.apple.com/tutorials/data/documentation/uikit/uiscreen/brightness.json ;
  https://developer.apple.com/tutorials/data/documentation/uikit/uiapplication/isidletimerdisabled.json
- Read: 2026-12-21
- Licence: quoted for review (Apple developer documentation)
- Commit: n/a

UIScreen.brightness (iOS/iPadOS 5.0, get/set, no deprecation shown): "a number between 0.0 and 1.0, inclusive";
"This property is only supported on the main screen." "Brightness changes remain in effect until the person locks
their device, even if the person closes your app before then. The next time the person unlocks the device, the system
restores the brightness setting to the original value in Settings or Control Center." Related:
`UIScreen.wantsSoftwareDimming` (dim below the hardware minimum by software emulation).

UIApplication.isIdleTimerDisabled: "A Boolean value that controls whether the idle timer is disabled for the app."
"You should set this property only if necessary and should be sure to reset it to false when the need no longer
exists." "The only apps that should disable the idle timer are mapping apps, games, or programs where the app needs
to continue displaying content when user interaction is minimal."

Not checked: Apple statements on OLED black UI, Reduce White Point, Guided Access.
