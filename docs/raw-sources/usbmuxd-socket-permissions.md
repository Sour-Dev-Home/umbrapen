- URL: https://github.com/libimobiledevice/usbmuxd/blob/78a75a31a6c016782a7aeb82cc14b331a7adbc83/src/main.c
- Read: 2026-12-21
- Licence: GPL-2.0/GPL-3.0 per repo [NEEDS VERIFICATION]; quoted for review
- Commit: 78a75a31a6c016782a7aeb82cc14b331a7adbc83 (master on 2026-12-21; distro packages may be older)

main.c:58  `static const char *socket_path = "/var/run/usbmuxd";`

main.c:227-232

```c
		if (bind(listenfd, (struct sockaddr*)&bind_addr, sizeof(bind_addr)) != 0) {
			usbmuxd_log(LL_FATAL, "bind() failed: %s", strerror(errno));
			return -1;
		}
		chmod(socket_addr, 0666);
```

main.c:511 `"  -U, --user USER\tChange to this user after startup (needs USB privileges).\n"`;
main.c:844-879 drop privileges to that user (initgroups/setgid/setuid) when started as root.
