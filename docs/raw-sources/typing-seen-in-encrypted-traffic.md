- URL: https://www.usenix.org/legacy/events/sec01/song.html ; https://www.openssh.com/txt/release-9.5
- Read: 2026-12-26
- Licence: quoted for review. The abstract is © the USENIX Association

**D. X. Song, D. Wagner and X. Tian, "Timing Analysis of Keystrokes and Timing Attacks on SSH", USENIX Security 2001,** from the
abstract:
- SSH pads packets "only to an eight-byte boundary [...], which reveals the approximate size of the original data".
- "every individual keystroke that a user types is sent to the remote machine in a separate IP packet immediately after the key is
  pressed, which leaks the interkeystroke timing information of users' typing."
- "even very simple statistical techniques suffice to reveal sensitive information such as the length of users' passwords".
- "we perform a statistical study of users' typing patterns and show that these patterns reveal information about the keys typed."
- With the timing, their program "can speed up exhaustive search for passwords by a factor of 50".
- "our results apply not only to SSH, but also to a general class of protocols for encrypting interactive traffic."

Only the abstract was read, not the paper.

**OpenSSH 9.5 (2023-10-04), release notes:** "add keystroke timing obfuscation to the client. This attempts to hide
inter-keystroke timings by sending interactive traffic at fixed intervals (default: every 20ms) when there is only a small amount of
data being sent. It also sends fake "chaff" keystrokes for a random interval after the last real keystroke."
