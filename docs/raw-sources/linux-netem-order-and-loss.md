- URL: https://github.com/microsoft/WSL2-Linux-Kernel/blob/linux-msft-wsl-6.6.114.1/net/sched/sch_netem.c ;
  https://github.com/microsoft/WSL2-Linux-Kernel/blob/linux-msft-wsl-6.6.114.1/include/net/tcp.h
- Read: 2026-12-26
- Licence: GPL-2.0-only; short excerpts
- Commit: 308063c46f2741b64f3f9120fd85372ac842d6d8 (the tag's commit)

The kernel that Docker used for `scripts/dev/bad-wifi/`.

**With a `rate`, a packet never leaves netem before the one ahead of it** (`sch_netem.c`, `netem_enqueue`, from line 562).
`last` is the packet in the queue that leaves last:

```c
			if (last) {
				/*
				 * Last packet in queue is reference point (now),
				 * calculate this time bonus and subtract
				 * from delay.
				 */
				delay -= last->time_to_send - now;
				delay = max_t(s64, 0, delay);
				now = last->time_to_send;
			}

			delay += packet_time_ns(qdisc_pkt_len(skb), q);
```

So its time to leave is that of `last`, plus what is left of its own delay but at least 0, plus its time on the wire.

**`gemodel` counts packets, not time** (`sch_netem.c`, `loss_gilb_ell`, line 274; called once for each packet). In the bad state:

```c
	case BAD_STATE:
		if (prandom_u32_state(s) < clg->a2)
			clg->state = GOOD_STATE;
```

Only a packet can end the bad state. A sender that waits stays in it, however long it waits.

**Linux's shortest wait before TCP sends again by its timer** (`tcp.h`, line 143): `#define TCP_RTO_MIN	((unsigned)(HZ/5))`, a fifth
of a second.
