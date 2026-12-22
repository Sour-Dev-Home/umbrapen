- URL: https://learn.microsoft.com/en-us/windows/security/application-security/application-control/user-account-control/settings-and-configuration
- Read: 2026-12-22
- Licence: quoted for review (Microsoft Learn)
- Commit: not recorded; the page's own date was 2026-10-08

**Switch to the secure desktop when prompting for elevation.** "This policy setting controls whether the elevation
request prompt is displayed on the interactive user's desktop or the secure desktop." Enabled (default): "All elevation
requests go to the secure desktop regardless of prompt behavior policy settings for administrators and standard users."
Disabled: "All elevation requests go to the interactive user's desktop." Registry value: `PromptOnSecureDesktop`.

**Not stated on this page:** that the Control Panel's "do not dim my desktop" level turns this setting off.
