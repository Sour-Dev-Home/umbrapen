- URL: https://developer.apple.com/tutorials/data/documentation/networkextension/routing-your-vpn-network-traffic.json ;
  https://developer.apple.com/tutorials/data/documentation/networkextension/nevpnprotocol/includeallnetworks.json ;
  https://developer.apple.com/tutorials/data/documentation/networkextension/nevpnprotocol/excludelocalnetworks.json ;
  https://developer.apple.com/tutorials/data/documentation/networkextension/nevpnprotocol/enforceroutes.json ;
  https://developer.apple.com/tutorials/data/documentation/network/nwparameters/requiredinterface.json ;
  https://developer.apple.com/tutorials/data/documentation/network/nwparameters/requiredinterfacetype.json ;
  https://developer.apple.com/tutorials/data/documentation/network/nwinterface/interfacetype.json
- Read: 2026-12-26
- Licence: quoted for review (Apple developer documentation)
- Commit: n/a

Read through a tool that quotes from the page; not compared letter by letter.

## Which connections go into a VPN

"Routing your VPN network traffic":

> If you include the default route (0.0.0.0/0 or ::/0) in the includedRoutes property, the system routes network traffic that
> doesn't match some other more specific rule in the system routing table through the VPN.

> Note that the system routing table supersedes the includedRoutes and excludedRoutes properties. For example, if a table routes
> traffic to hosts on the local network, those routes supersede these properties.

> Also, if an app creates a network connection that routes traffic over a specific network interface, called scoping, then it
> supersedes the system routing table.

> For packet tunnel providers, use the per-app VPN rules to override any scoping operations that apps perform.

`enforceRoutes` (default "false"):

> the system scopes the included routes to the VPN and the excluded routes to the current primary network interface. This property
> supersedes the system routing table and scoping operations by apps.

`includeAllNetworks` (default "false"): "indicates whether the system sends most network traffic over the tunnel."

`excludeLocalNetworks`:

> If this property is true, the system excludes network connections to hosts on the local network — such as AirPlay, AirDrop, and
> CarPlay — but only when the includeAllNetworks or enforceRoutes property is also true.

> The default value for this property is false in macOS and true in iOS.

## Choosing the interface in an app

`NWParameters.requiredInterface`: "A specific interface to require on connections, listeners, and browsers."
`NWParameters.requiredInterfaceType`: "An interface type to require on connections and listeners."

`NWInterface.InterfaceType`: `wifi`, `cellular`, `wiredEthernet`, `loopback`, and `other`, "used for communication over virtual
networks or networks of unknown types". The page doesn't name VPNs.

None of these pages says how an app can tell that a VPN is on.
