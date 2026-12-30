# Atlas Air — older evidence

Archived evidence entries moved from [atlas-air.md](../atlas-air.md). Newest first.

- 2026-10-30 — Linux tester, a USB trace over 28 to 30 October, 0.2.1.9
  starting with the PC. Only 30 October's traffic was kept, as the recorder's
  log filled with Neap's reads. Three starts with the PC: the transmitter
  answered at once each time, said no headset was linked while it was off,
  and connected when it came on (15:22, with no replug), then stayed
  connected all evening. At each start it first handed back the end of the
  previous session's replies, so it kept power through the shutdown. The
  headset refused `NG` and `TX` with an empty reset on every connect.
  Unplugged and plugged back in, the transmitter showed for a second as
  another device (`0E8D:0003`), came up at high speed, timed out on the
  system's sound requests, and came back at full speed 80 seconds later;
  before the replug it was running at full speed too. The tester also
  reported sound stopping while connected (see Problems) and other USB
  devices dropping: those were on another USB controller or flagged by the
  system as electrical interference, and one, the game controller, came
  back as its own firmware loader, so neither the recorder, which only
  listens, nor Neap caused them.
- 2026-10-24 — Linux tester, 0.2.1.9, started by hand with the headset on:
  silent; the restart read nothing and Home asked for the replug, which
  brought it back. Then 10 minutes connected with no drop. The battery fell
  from 60% to 55% in that time, as the Stealth Pro II's does just after it is
  switched on.
- 2026-10-23 — Windows tester, 0.2.1.8 (17 minutes): connected throughout.
  "So far so good." Swarm II's mic monitoring may sound a little clearer;
  he is not sure.
- 2026-10-23 — Linux tester, 0.2.1.8. Started by hand with the headset on:
  Quiet; the transmitter gave no answer to the link question, was restarted,
  read back nothing, and stayed silent. Unplugged and plugged back in: it
  connected at once and stayed for two and a half minutes, with the signal
  reported every few seconds. Started with the PC: the transmitter answered
  that no headset was linked, connected when the headset came on, then went
  Quiet 16.4 seconds after every connect, six times. At each connect `TX` and
  `NG` "sent" the same first part of the Prm reply. Read for the fix in main.
- 2026-10-22 — Windows tester, 0.2.1.7 (7 minutes): Not connected every 20
  seconds to two minutes, with no line in the log to say why; the recording
  filled in 14 seconds with one signal report repeated 4,998 times. Mic
  monitoring makes a difference between 0% and 100%, but sounds muffled
  rather than like hearing his own voice. The loudness boost made no
  difference he could hear. The inputs record showed the mute switch, the
  source switch and the media button. Linux tester, 0.2.1.7: Neap restarted
  the transmitter before offering the new access rule, the headset stayed
  on, and after the rule was allowed Neap stayed Quiet; the transmitter
  probably needs unplugging and plugging back in once the new rule is in.

- 2026-10-22 — SP2Tools answered Neap's questions from the Atlas Air's
  firmware (F114 to F122), all read, none tried on a headset. The Linux
  silence is the transmitter's USB state, with a suspend the likely cause.
  The light is read from the transmitter by RACE `0x0006`. `0x620` is
  monitoring's on/off and `0x630` its level, −30 to 0 dB. A mute from the PC
  or the headset's button silences monitoring too. `0x610` is a gain the
  transmitter sets from the PC's level. `0xC00` has 16 steps. The loudness
  boost's command is the Stealth Pro II's. An equaliser change turns
  Superhuman Hearing off. Built into 0.2.1.7.
- 2026-10-21 — Windows tester, 0.2.1.6: mic monitoring works, but only when
  speaking very loudly, and it goes on while the microphone is muted. The
  rest works. Sent Swarm II's firmware folder for the headset. Also: the new
  look is confusing in places, and the game and chat dial moved as the chat
  apps list opened, since fixed in main with a dropdown.
- 2026-10-21 — Linux tester, 0.2.1.6, a second start of Neap: the headset
  showed not connected while its sound played. The log shows Neap restarting
  the transmitter on every start, and every report after the restart empty
  (a length of 0, with old bytes after it), so the restarts of 20 and 21
  October did not bring it back.
- 2026-10-18 — Windows tester, 0.2.1.5. Voice prompts and the transmitter
  light change the sound and the light. The light has no reading at start.
  The voice prompts slider shakes. Mic monitoring does nothing: the
  recording shows 99 writes to `0x630` refused as a switch. The mic shows
  Muted after switching on with the arm down; the log shows Neap started
  with the headset off, so it had no earlier reading.
- 2026-10-18 — Linux tester, 0.2.1.5. After allowing the restart, the
  transmitter answered and the headset connected. The restart switched the
  headset off. The battery showed Settling once it was back on, as it does
  on Windows for the first minutes after switching on.
- 2026-10-18 — Tag `v0.2.1.4` failed its release build (the read-pace test
  on Linux caught reads about every 14 ms) and made no release. Fixed, all
  tests run on Linux first, and released as 0.2.1.5.

- 2026-10-18 — The owner's dock on Linux again, with 0.2.1.5's read pace:
  Neap answered in 0.6 seconds. The restart read 16 reports as the dock came
  back, the first holding the same start-up messages SP2Tools recorded from
  a real unplug (`05 5d 03 00 10 31 ..`, `05 5c 03 00 80 2c 01`,
  `05 5c 03 00 80 2c 03`, `05 5d 0e 00 b1 2c ..`), then Neap's own replies.
  So the restart puts a transmitter through its real start-up, and the log
  shows what it said.

- 2026-10-17 — Before the headset first answers, Neap runs no Atlas Air
  code on Linux: the request is the same bytes as for the Stealth Pro II,
  and the same as on Windows, where the Atlas Air answers. The one
  difference in Neap's own behaviour is pace: on Linux each read takes
  about 1 ms, so Neap asked about every 4 ms (750 reads in three seconds),
  where Windows asks about every 15 ms (190). 0.2.1.5 asks at Windows' pace
  everywhere, as a test of whether the Atlas Air's transmitter can't keep
  up.

- 2026-10-17 — The owner's Stealth Pro II Charging Dock lent to Linux (WSL,
  kernel 6.18, through usbipd), plugged in with nothing reading it, on
  `hid-generic` as the tester's transmitter is. Neap's own connect code
  answered in 0.7 seconds. Neap's restart reset it cleanly, kept the same
  hidraw node, read 16 reports as it came back, and Neap answered again in
  0.4 seconds. So Neap's Linux path works with a real transmitter of this
  family, and the restart works as built. The Atlas Air's silence did not
  reproduce on the dock, so it is particular to the Atlas Air or the
  tester's system.

- 2026-10-17 — Tried to reproduce the lock-up on the owner's Stealth Pro II
  Charging Dock on Windows: replugged it with nothing reading it, headset on
  and its USB-C cable out, then started Neap two and a half hours later. It
  connected through the dock in three seconds, loudness level included. So
  the Stealth Pro II's dock does not lock up this way for Neap; the lock-up
  is not reproduced, and is now a weaker lead for the Atlas Air.

- 2026-10-17 — SP2Tools, proven on the Stealth Pro II's dock (`229B`): the
  dock answers only if the PC has been asking it since it was plugged in.
  Otherwise every reply is empty, `07 00 xx`, exactly as on Linux, and
  unplugging and replugging it with a program already asking puts it right.
  Just after plug-in it sends start-up messages, one of them
  `05 5c 03 00 80 2c 01`, which is the unasked report the Atlas Air's
  transmitter sent Neap on Windows straight after it was plugged in. So the
  Atlas Air's transmitter very likely shares the lock-up. On Linux the
  transmitter is plugged in long before Neap starts, so nothing reads those
  messages. Read across from another device, not yet seen on an Atlas Air.
- 2026-10-17 — The Windows tester's recordings show the transmitter giving
  the Linux symptom exactly, "opened and gave no answer: 190 reads of 62
  bytes with nothing in them, to a request of 62 bytes", then "Connected"
  within a minute, five times between 7 and 16 October: the headset off or
  out of reach. Report sizes are 62 bytes on both systems. While switched to
  Bluetooth the headset went on answering through the transmitter, so
  Bluetooth alone doesn't cause it. Every silent spell ended the moment the
  headset itself reported in (its sound link and battery first, then
  "Connected"), and one began as it switched itself off mid-session, so on
  Windows silence means the headset isn't linked. Just after the transmitter
  is plugged in, Windows' first ask gets an unasked report,
  `070700055C0300802C01`; Linux never has. On Linux, Neap stayed Quiet for
  ten minutes and more, so a headset in use should have linked in that time
  unless something else is wrong.
- 2026-10-17 — 0.2.1.5 built from the plugin's findings: the changes in Next,
  checked by the tests against the pretend Atlas Air. The screen check and the headset are still to come.
- 2026-10-17 — Turtle Beach's Swarm II article for the Atlas Air read: the
  feature list above. It has no AI noise reduction, no dial or button
  functions and no noise cancellation.
- 2026-10-17 — Swarm II's Atlas Air plugin (`ATLAS_AIR.dll` 1.0.0.24, from the
  Windows tester), read without running it. AI noise reduction and the
  monitoring switch write nothing. `0x630` is the monitoring level. Voice
  prompts are `0xC00`, 0–15. The transmitter light is `0x430`, 0–100. The
  name is always "Atlas Air". It also read Superhuman Hearing as going
  through Waves on the PC; the tester has heard it work from the headset's
  own keys, so that reading is set aside. `0x830` and `0xC10` are
  never used.
- 2026-10-16 — Windows tester, 0.2.1.3. Superhuman Hearing works. Master
  volume much better. Voice prompts change only from 1 to 20%. AI noise
  reduction does nothing and gives no beep. The name shows "My Headset", or
  "Stealth Pro II" with nothing connected.
- 2026-10-16 — Linux tester, 0.2.1.3. 750 empty replies to the first request.
  One hidraw device, on interface 3, `hid-generic`. The USB listing shows that
  interface has an interrupt input and no output, so Linux sends requests by
  the same route as Windows.
- 2026-10-15 — Windows tester, 0.2.1.2: notes, a recording, Swarm II's
  `ATLAS_AIR.ini` and the device information. Superhuman Hearing, voice
  prompts and the transmitter light did nothing. The noise gate worked.
  Bluetooth shows properly. The notes also list the problems above.
- 2026-10-15 — Linux tester, 0.2.1.2: the transmitter opens and doesn't
  answer, with or without sudo.
- 2026-10-13 — Linux tester, 0.2.1: no access until the access rule was
  added, then no answer.
- Before 2026-10-15 — Windows tester, 0.2.0 and 0.2.1 recordings: the
  hardware ids. The volume mirror is at `0x260`. `0x290` follows QuickSwitch.
  `0x620` follows the mute.
