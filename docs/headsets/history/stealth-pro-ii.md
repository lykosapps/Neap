# Stealth Pro II — older evidence

Archived evidence entries moved from [stealth-pro-ii.md](../stealth-pro-ii.md). Newest first.

- 2026-11-12 — Owner's headset, the try-it copy: the Firmware page read the
  noise cycle as Installed (app log) while Audio and Home offered Off,
  Cancelling, Transparency, the stock order, since Controls still said Stock.
  Neap now reads the edit as the headset connects and drops the Stock or
  Edited choice (DECISIONS.md, 12 November). Tests and a practice run only;
  not yet tried on the headset.
- 2026-11-06 — Firmware edits go into 0.5.0 on Windows, the owner's call,
  shown only once a Stealth Pro II has connected. Test build 0.5.0.1 turns
  them on for Linux testers, for check 44.
- 2026-11-05 — Owner, the try-it copy with the Firmware page on, first real
  write with the held run dialog: the light edit applied through "Write and
  check" in 48.5 seconds and read back as written (the noise cycle was already
  on, so its plug-in wrote nothing). Two earlier tries waited at Plug in with
  nothing reaching the PC: the wrong cable (owner). Neap said nothing while it
  waited.
  The owner then found the run's dialog could be minimised and lost, and the
  app behind it reached: a run now takes over the whole main window instead,
  with everything else switched off and Close the only way out once it ends
  (practice runs only so far).
  The page also read the flash again on reconnect only if it never had, so after
  a Swarm II recovery it could still show an edit as active; it now reads again
  every time the headset connects, and offers Check again only for a state it
  could not read (practice runs, with the pretend headset's new "recover").
  Swarm II is now looked for as Apply or Restore is pressed and again as the
  write starts: any program named "Turtle Beach ..." counts (the owner's PC has
  the app, its device service, a session monitor, an updater and a media
  control; which talk to the headset is not known). Practice runs only.
  Backups now list the newest of each part of the firmware (every file stays in
  its folder, and a part as its newest backup holds it is not saved again),
  with Show in folder and Restore from file. Every restore is checked first: a
  Neap backup, from the firmware the headset has now, holding only the factory
  firmware and Neap's edits, so a backup from before a Swarm II update is
  refused. Practice runs only, on the hidden desktop.

- 2026-11-04 — From the log of checks 40 and 41: Neap hands the chip each
  session's sections in about 50 ms and the chip writes and restarts on its own,
  but the headset first answers on the cable 51 to 60 seconds later (SP2Tools
  F328, cause open). The run showed "Write" done at once and then a minute of
  "Verify" with nothing to do. Now a run is a dialog held open until it ends
  (Quit from the notification area waits for it too), the two are one step,
  "Write and check", with a bar kept in time with the usual minute and "Keep the
  cable plugged in", and a note once it runs long. Built and checked in
  practice runs only; not yet tried on the headset.

- 2026-11-02 — Headset check 37 passed, read-only, owner's headset on the dock:
  the Firmware page read both edits as active from the flash 2 seconds after
  the headset connected (log: noise_cycle Installed, light_off_disconnected
  Installed). The first two tries showed "can't tell": the page read once,
  before the headset had connected, and never again; it now reads again as
  the headset connects, and a skipped read leaves a line in the app log.

- 2026-11-02 — Neap's firmware writer, read-only on the owner's headset: Neap's
  own download-mode code found the chip on COM8 in its first poll, shook hands,
  read the first firmware word 400107A2 and the three edited sections byte for
  byte as read through the dock (SP2Tools F303). The edits' state is now read
  live from the flash. Nothing written; checks 37-44 wait for the owner.

- 2026-10-31 — Owner, Parametric headset checks with the try-it copy, through the Charging Dock: 34 (turn on, a built-in shape, an edit, Discard, Turn off from the menu, Swarm II's presets as before), 35 (Compare, and switching windows while held) and 36 (Bands and back) pass. 33, the Mode button stepping game presets: the headset goes to the ten bands; Neap noticed but its Equaliser page stayed on Parametric, fixed the same day and confirmed on the headset (the page goes to Bands and says so). 32, the phone app's change, passes with Neap open and with Neap closed. 31, a Swarm II flash, is skipped for 0.4.0 by the owner's call, as it would replace the owner's edited firmware; the screen check covers what Neap does after one. Turning on now first reads band 1: through the dock it answered 31.5 Hz on the first try.
- 2026-10-31 — Owner: several users on Reddit have used Neap with the PlayStation edition and report it working. The README lists it as supported. Which ids it has, and which features each tried, is not recorded.
- 2026-10-31 — Parametric turned on for 0.4.0 by the owner's call; its headset checks (HEADSET-CHECKS.md, 31 to 36) were then run (see the line above).
- 2026-10-23 — Owner's headset on the white Xbox dock. The dock names
  itself "Stealth Pro II Xbox", and the headset on its cable "Stealth Pro II
  Xbox Headset"; Neap's title now shows that name. On the cable alone the
  chat wheel sends and changes nothing, with `0x500` at 0 or 1. Once,
  unplugging the dock with the cable in left the headset silent until it was
  switched off and on. A USB capture of the dock showed its ring turns white
  when a microphone stream starts and purple again only when playback
  starts at 96 kHz. In an Ubuntu VM with the dock passed through, Neap
  stayed connected for ten minutes under the access rule; handed back to
  Windows, the dock's ring blinked purple until the dock was replugged.
- 2026-10-23 — Headset checks 5, 7 and 24 to 29 passed through the Charging
  Dock with the try-it copy; the chat wheel stuck at the middle after a quick
  turn through it, fixed the same day. Both dock light sliders kept through a
  drag.

- 2026-10-22 — Owner's headset, edited firmware, Neap recording of one full
  Mode button cycle: four presses gave three reports, all `0x750`. The step
  from transparency to noise cancellation, which changes only `0x760`, sent
  nothing, and Neap went on showing Transparency although it asks the `SAF`
  group about every 0.7 seconds. So the edit changes the level the headset
  uses but not the `0x760` it reports, pushed or asked. A fix in Neap cannot
  help; the edit has to update and announce `0x760` as the stock path does.

- 2026-10-22 — SP2Tools F090, proven on the owner's headset: edited firmware
  makes the Mode button step off, transparency, noise cancellation, with a
  tone for each, and keeps `0x750` and `0x760` in step as it goes (read from
  the code, not yet seen on the wire). Neap now asks which firmware a headset
  has, since the headset reports the same version either way.

- 2026-10-30 — Tracker read against the code: Pre-gain, which ships, now has a row, and the ten-band row no longer promises a parametric equaliser and test tone, which no release has.
- 2026-10-31 — Owner, release candidate on the headset, through the Charging Dock: after the boom microphone was unplugged and plugged back in, the headset reported it as in use and unmuted (`0x640` 1, `0x600` 0), but the microphone sent only silence, every sample zero, through the dock and the cable alike, for over five minutes. Switching the headset off and on brought it back. Windows had it unmuted and allowed. Neap cannot tell this from a quiet room.
- 2026-10-30 — Owner, release candidate on the headset, through the Charging Dock: unplugging the dock while a preset saved stopped the save, and nothing was half-written. Afterwards the headset held a custom preset named "1" with flat bands that nobody saved (count 1, read by the probe); deleting the preset in use moved the headset to Signature Sound first and deleted it. One read of the bank on opening the Equaliser page found every slot empty while the count said 1, so saving was refused; the next read listed "1".
- 2026-10-30 — Owner, with a test build on the headset: deleting a saved parametric preset from its list with the mouse asks Delete or Cancel in the row and does not also choose it (works; row spacing to fix), and Discard in the side menu's profile list puts the profile back (works).
- 2026-10-29 — Neap carries a measured response of the Stealth Pro II on a B&K 5128 head (stock pads, left and right averaged), with noise cancellation off and on, and the 5128 diffuse field with a tilt as the target. On the measurement with cancellation off, Auto-EQ's nine bands bring it within 0.34 dB of the target below 10 kHz (3.55 dB before). Drawn only; nothing about it is sent to the headset beyond the bands.
- 2026-10-29 — Owner, with a test build: in Parametric, the phone app's ten-band changes reached the sound at once (heard), and Neap applied them to the parametric bands slot by slot, so a phone preset cutting the treble ("HIGH CUT TEST": +5, +5, +3.5, 0, 0, 0, -9, -8.5, -9, -9) came out as +5 dB at 3 kHz and a +3.5 dB high shelf. Neap's table did not show the change. Neap now goes back to the ten-band equaliser instead (docs/archive/DECISIONS-0.1-0.3.md, 29 October).
- 2026-10-28 — Neap, on the owner's headset with a test build, through the Charging Dock alone (cable out): read the stored equaliser record `0x500B`, then wrote it twice (the gain correction back on, then off), each read back as written. The record read before each write held the owner's own gains (0, -1, -2.5, +0.5 ... +3 dB, as SP2Tools read over the cable on 27 October), so the headset answered, not the dock from memory. With the dock and the cable both in, Neap opened the dock at one start and the headset's own cable at another.
- 2026-10-28 — Owner: the phone app does not write the game equaliser when it connects, so a parametric shape stays until someone changes a gain or a preset. Neap's parametric equaliser is built in practice runs only (none of it tried on the headset by Neap): its own saved presets, Equalizer APO and AutoEq filter import, profiles that hold the shape, following another app's gain changes into the shape (also those made while Neap was closed), and turning parametric off when the gain correction is back on or the firmware has changed. Not yet known: whether the Mode button's preset step moves the bands.
- 2026-10-27 — SP2Tools on the parametric equaliser (read from the firmware and one headset's saved record; none of it tried by Neap): the ten game bands ship as flat octave bells at 31.5, 63, 125, 250, 500, 1000, 2000, 4000, 8000 and 16000 Hz, counted from zero; the level before the equaliser is stock -12 dB and only lowering it is offered (guess: lowering it by what a band boosts keeps the boost from being squashed); a cut steeper than 12 dB an octave is made by stacking two or three bands, with widths of 0.5412 and 1.3066 for 24 dB and 0.5176, 0.7071 and 1.9319 for 36 dB (computed, not heard). Whether the level reaches wired or Bluetooth audio is open.
- 2026-10-27 — SP2Tools on the equaliser's frequency limit and firmware updates (read from the firmware; not tried by Neap): the filters follow the live stream's rate, so Neap holds a band's top frequency to 19.5 kHz, below 0.45 of the lowest rate the game path runs at. A Swarm II firmware flash, an update or Recover, overwrites the stored equaliser record and the input level with the package's defaults (proven from two captured flashes; the code flash alone does not), so the stock bands, the stock gain correction and a level of -12 dB all come back. Neap treats the gain correction back on, or the level back at -12 dB, as a sign Swarm II flashed, and offers to turn parametric on again.
- 2026-10-27 — Phone app and the game equaliser, on the headset over the cable: Turtle Beach's phone app saves a custom game preset by deleting it and writing it again, so its gain edits land on the same ten game bands Neap sets (seen: band 2 of a custom preset moved, `0x1610` read the preset's name afterwards, the Bluetooth bank `0x1640` unchanged). Bluetooth audio passes through the game equaliser (owner). Assumed, not tried: choosing a different preset on the phone changes the preset and all ten gains, and leaves each band's frequency, width and type as they were.

- 2026-10-17 — Turtle Beach's PC article read: the feature list above. It
  adds a per-transmitter voice prompt (none, 1–4) and lists wake on motion in
  the desktop app.
- 2026-10-08 — Release 0.2.0: every function tried on the owner's headset on
  Windows and on a Steam Deck's desktop.
- Before 0.2.0 — Each key found by watching every value while the hardware
  was used, then confirmed by writing it back; see FINDINGS.md.
