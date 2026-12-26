- URL: https://developer.apple.com/tutorials/data/documentation/technotes/tn3179-understanding-local-network-privacy.json ;
  https://developer.apple.com/tutorials/data/documentation/bundleresources/entitlements/com.apple.developer.networking.multicast.json ;
  https://developer.apple.com/tutorials/data/documentation/bundleresources/information-property-list/nsbonjourservices.json ;
  https://developer.apple.com/app-store/review/guidelines/
- Read: 2026-12-26
- Licence: quoted for review (Apple developer documentation)
- Commit: n/a

More of TN3179 is in `apple-local-network-and-websocket.md` and `apple-ats-and-network-framework.md`.

## TN3179, local network privacy

"DNS operations", a table of what needs local network access: "Resolving a local DNS name": "yes".

> In this context, a local DNS name is one ending with .local (or .local.), per <https://tools.ietf.org/html/rfc6762>.

> This check applies to a wide variety of APIs including <dnssd>, <net_db.h>, and any APIs that use them.

"Bonjour operations": registering, browsing and resolving all need local network access.

> If your app's local network usage involves registering or browsing for specific Bonjour services, add a list of service types
> to the <NSBonjourServices> property in your app's Info.plist.

"Multicast operations", a table of what needs the multicast entitlement on iOS: sending a UDP unicast "no"; sending or receiving a
UDP multicast or a UDP broadcast "yes". Then: "Some uncommon Bonjour operations also require the multicast entitlement":
"Working with arbitrary Bonjour service types" and "Browsing for all advertised service types".

**Resolving a local DNS name isn't in the entitlement's table,** neither as "yes" nor as "no". Its table is about access, above.

> In many cases you can avoid this problem by reworking your code. For example, if you're building a custom service discovery
> protocol on top of UDP broadcasts, life will be easier if you use Bonjour instead.

## The entitlement com.apple.developer.networking.multicast

> Your app must have this entitlement to send or receive IP multicast or broadcast on iOS. It also allows your app to browse and
> advertise arbitrary Bonjour service types.

> This entitlement requires permission from Apple before you can use it in your app.

## NSBonjourServices

> Include all service types that your app expects to use.

## App Review Guidelines

**Not found:** a rule about an app that tries the addresses of the local network. The whole page was searched for "scan", "local
network", "bonjour" and "IP address". Only "scan" was found, twice: Apple's own check of apps for malware, and apps that pretend to be
virus scanners. The control: the same search found 2.5.5 (IPv6) and 4.2.7 (remote desktop).
