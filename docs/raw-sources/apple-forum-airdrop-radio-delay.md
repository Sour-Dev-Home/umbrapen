- URL: https://developer.apple.com/forums/thread/819926
- Read: 2026-12-26
- Licence: quoted for review (a public forum; the words are the poster's)
- Commit: n/a

**One developer's report, not a statement of Apple's.** The thread is from March 2026. The poster sends video to a device over
the router's Wi-Fi, with a UDP protocol of their own. Read through a tool that quotes the page, not from the page's source.

- "When transmitting via WiFi over the router (not using peer-to-peer), there are periodic interruptions when the wireless card
  on the device changes channels for awdl polling."
- "This is resolved by changing the 5GHz WiFi channel on the router to channel 149 (or disabling AWDL altogether which is not
  really feasible)."
- "The actual latency introduced in 1 is approximately 30-50ms around once a second"

AWDL is the radio link between Apple devices that AirDrop uses. The figures come without a method, and the page has no
confirmation of them by Apple.
