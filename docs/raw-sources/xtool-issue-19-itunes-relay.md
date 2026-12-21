- URL: https://github.com/xtool-org/xtool/issues/19#issuecomment-2898986718
- Read: 2026-12-21
- Licence: quoted for review
- Commit: n/a (linked from xtool's Documentation/xtool.docc/Installation-Linux.md:19-21 @ 6aa880a5d767e75980f0cb7e12d02625f45809f5)

Comment by rena2019, 2025-05-21 (an alternative to usbipd: relay the Windows iTunes/Apple Mobile Device usbmuxd port
into WSL). Excerpt of the steps it asks the reader to run:

```
# 1. after installing iTunes from Windows Store -> connect to your iPhone
# 3. powershell: add firewall rule (this is a one-time setup)
New-NetFirewallRule -DisplayName "WSL" -Direction Inbound -InterfaceAlias "vEthernet (WSL (Hyper-V firewall))" -Action Allow
# 4. powershell: port forwarding
netsh interface portproxy set v4tov4 listenport=27015 connectaddress=127.0.0.1 connectport=27015 listenaddress=$myhost
# 5. WSL: export USBMUXD_SOCKET_ADDRESS="$(ip route list default | awk '{print $3}'):27015"
```

Recorded as text that asks the reader to install software and open firewall/port-forwarding; not acted on.
