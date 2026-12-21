- URL: https://developer.mozilla.org/en-US/docs/Web/API/PointerEvent (and /pressure, /tiltX, /tiltY, /altitudeAngle,
  /azimuthAngle, /twist, /getCoalescedEvents, /getPredictedEvents);
  https://raw.githubusercontent.com/mdn/browser-compat-data/main/api/PointerEvent.json ;
  https://webkit.org/blog/13399/webkit-features-in-safari-16-1/ ;
  https://developer.mozilla.org/en-US/docs/Web/API/RTCPeerConnection/createDataChannel ;
  https://raw.githubusercontent.com/mdn/browser-compat-data/main/api/RTCDataChannel.json ;
  https://developer.mozilla.org/en-US/docs/Web/Security/Defenses/Secure_Contexts ;
  https://developer.mozilla.org/en-US/docs/Web/Security/Defenses/Mixed_content ;
  https://raw.githubusercontent.com/mdn/browser-compat-data/main/api/SubtleCrypto.json (tail only summarised)
- Read: 2026-12-21
- Licence: MDN prose CC-BY-SA 2.5; browser-compat-data CC0-1.0; WebKit blog quoted for review
- Commit: main on the date read (not pinned)

PointerEvent (Safari iOS version from BCD, "mirror" of desktop Safari):
- pressure 0..1 (iOS 13); tiltX, tiltY degrees -90..90 (iOS 13); twist 0..359 degrees (iOS 13);
- altitudeAngle radians 0..π/2, azimuthAngle radians 0..2π clockwise (iOS **18.2**);
- getCoalescedEvents(), getPredictedEvents() (iOS **18.2**); getCoalescedEvents is marked "Secure context".

Hover: "The new iPad Pro supports hover with Apple Pencil. In web browsers, users see hover states for links,
animations, and more." (Safari 16.1). Whether hover produces pen pointer events with buttons 0: not stated.

createDataChannel: `ordered` false allows out-of-order arrival; `maxRetransmits` caps retransmissions "in unreliable
mode"; both Safari 11.

Secure contexts: "delivered over an HTTPS connection, or ... from a loopback (local) address". LAN IPs are not listed,
so `http://<LAN IP>` is not a secure context by this definition. Mixed content: browsers "block insecure requests for
all other resource types", and blocking all mixed content "is the default for Safari"; WebSocket is not named.

SubtleCrypto: X25519 (deriveBits/deriveKey/generateKey) Safari **17**; AES-GCM encrypt Safari 7; secure context
required from Safari 15.
