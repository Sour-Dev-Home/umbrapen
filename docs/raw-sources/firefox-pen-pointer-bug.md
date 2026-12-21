- URL: https://bugzilla.mozilla.org/show_bug.cgi?id=1487509
- Read: 2026-12-21
- Licence: quoted for review (Mozilla Bugzilla)
- Commit: n/a

Title: "Pointer events broken for pen devices" (Core :: DOM: Events). Reporter: pressure "always comes out as 0.0 or 0.5" on Wacom and Huion; "Only works when dom.w3c_pointer_events.dispatch_by_pointer_messages is set to true." Comment 5: "Windows is turning tablet pen inputs into touch inputs somehow." Comment 6: pointermove arrives as pen but `event.pressure` still 0. Status when read: open (NEW). Fetch-tool summary, quotes as returned.
Also (search snippet only, not fetched; 404 on direct fetch): Debian copy of Firefox widget/windows/WinPointerEvents.cpp https://sources.debian.org/src/firefox/149.0-1/widget/windows/WinPointerEvents.cpp
