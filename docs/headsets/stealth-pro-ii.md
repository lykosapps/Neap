# Stealth Pro II

Supported. It is the headset Neap is built for. Every function has been tried
on the owner's headset, on one Windows PC and on a Steam Deck's desktop. The
gaps are Swarm II features that run in its Waves software, Swarm II's hotkeys,
and its battery warnings.

- **Hardware:** Xbox black: docks `2283`, `2284`; transmitters `2285`, `229F`;
  headset `2286`. Xbox white: docks `229B`, `229C`; transmitters `229D`,
  `22A0`; headset `229E`. PC: dock `2287`, transmitter `2288`, headset `2289`.
  Only `229B`, `229D` and `229E` have been plugged in here.
- **Turtle Beach's feature list:**
  [Stealth Pro II PC – Swarm II App (Desktop Version)](https://support.turtlebeach.com/s/?language=en_US&co=en_US#/390/Stealth-Pro-II/1/PC/article/a32UR0000025kpyYAA),
  updated 7 October 2026. The owner's headset is the Xbox edition, so check
  the Xbox article for any differences.
- **Testers:** the owner, on Windows and on a Steam Deck (SteamOS, desktop mode).
  The PlayStation edition: several users on Reddit report it working (31
  October); which ids it has is not recorded, and Swarm II's catalogue names
  none for PlayStation, so it is probably the PC set.
- **Latest release:** 0.6.1, 28 December 2026.

## Connection

| System | Neap connects | How sure | Next |
|---|---|---|---|
| Windows | Yes: Charging Dock, USB Transmitter and USB-C cable | Confirmed | Once, unplugging the Charging Dock with the cable in left the headset silent until it was switched off and on. Repeat it to learn whether it always does. On the cable alone the chat wheel reaches nothing, read or sent, with `0x500` at 0 or 1; the dial and keys still move the mix. |
| Linux, Steam Deck | Yes, after the one-time access rule | Confirmed | — |
| Linux, other systems | Yes, in an Ubuntu 24.04 VM with the Charging Dock passed through from Windows, under the access rule: ten minutes idle with no restart, and a change of noise cancellation read back | Seen in a VM | A real Linux PC, to show the rule keeps the transmitter from being suspended; the VM never suspended it. |

## Features

"Confirmed" on Linux means it was checked on the Steam Deck, the only Linux
system tried with a real headset.

### Driver and profile

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Driver: Turtle Beach, Dolby Atmos, Waves | Listed | Partly: Dolby through Windows' spatial sound | Not planned | — | — | — | Neap works with whatever driver the PC uses. Spatial sound covers Dolby on Windows. |
| On-board profile slots (5) | Listed | Unknown | Not planned | — | — | — | Neap keeps its own profiles, switched by the game or app in use. |

### Audio

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Master volume, on/off | Listed | Yes | Has | Confirmed | Confirmed | Done on the PC | — |
| Master volume, level | Listed | Yes | Has | Confirmed | Confirmed | `0x2A0`, mirror `0x260` | — |
| Pre-gain: the level before the equaliser | Not listed | Yes, over RACE `0x000A` | Has | Confirmed | Untried | RACE `0x000A`, parameter `0x00040000`, NVKey `0x5008` | On the Audio page, from 12 dB below the headset's stock level to 18 dB above it (-24 dB to +6 dB, with stock at -12 dB), in steps of 1 dB; saved on the headset. Try it on Linux. |
| Superhuman Hearing, on/off | Listed | Yes | Has | Confirmed | Confirmed | `0x720` | — |
| Superhuman Hearing, type (Legacy, Footsteps, Gunshots) | Listed | Yes | Has | Confirmed | Confirmed | `0x730` | — |
| Superhuman Hearing, intensity | Listed | Yes | Has | Confirmed | Confirmed | `0x740` | — |
| Game and chat mix | Listed, Waves driver only | Yes, on the PC | Has | Confirmed | Confirmed | Done on the PC; the chat wheel reports at `0x510` | Works on the Xbox edition, unlike Swarm II's. On Windows a turn of the wheel shows the mix on screen, seen over a game on 5 November 2026. Once, the mix didn't follow the wheel; see Problems. |
| Active noise cancellation, on/off | Listed | Yes | Has | Confirmed | Confirmed | `0x750` | Neap adds transparency: noise cancellation at zero. |
| Active noise cancellation, level | Listed | Yes | Has | Confirmed | Confirmed | `0x760` | — |
| Chat Boost (Bold, Dynamic, Active) | Listed, Waves driver only | Only with Neap's own sound processing | Missing | — | — | Waves software on the PC | Decide whether Neap should do it. |
| Waves 3D (Games, Music, Movies) | Listed, Waves driver only | Only with Neap's own sound processing | Missing | — | — | Waves software on the PC | Not planned unless Neap does its own sound processing. |
| High Bandwidth Audio (24-bit, 96 kHz) | Listed | Yes | Has | Confirmed | Missing | The PC's audio format | The dock's ring turns white once an app opens the microphone and purple again when anything plays at 96 kHz. Neap's switch to put it back at once is out of 0.3.0 (docs/archive/DECISIONS-0.1-0.3.md, 23 October). Linux has no format choice yet. |
| Spatial sound | Not listed | Yes, on Windows | Has | Confirmed | Missing | Windows | Windows only. |

### Microphone

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Mute | Listed | Yes | Has | Confirmed | Confirmed | Done on the PC; `0x600` reads the boom arm, and a write to it is ignored; `0x650` reads the built-in microphones' mute | With the boom in, nothing found mutes it on the headset, `0x3D` included; see FINDINGS. |
| Sensitivity | Listed | Yes | Has | Confirmed | Confirmed | Done on the PC; `0x610` mirrors the PC's microphone level | — |
| Monitoring, on/off and level | Listed | Yes | Has | Confirmed | Confirmed | `0x620` | — |
| Noise gate, on/off | Listed | Yes | Has | Confirmed | Confirmed | `0x700` | — |
| Noise gate, level | Listed | Yes | Has | Confirmed | Confirmed | `0x710` | — |
| High Bandwidth Microphone (16-bit, 48 kHz) | Listed | Yes | Has | Confirmed | Missing | The PC's audio format | As High Bandwidth Audio. |
| AI noise reduction | Listed | Yes | Has | Confirmed | Confirmed | `0x630` | — |

### Equaliser

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Game equaliser, 4 presets and 10 bands | Listed | Yes | Has | Confirmed | Confirmed | `0x1210`–`0x12C0` | The fitted parametric equaliser and its test tone are removed; the true one is in the next row. |
| Parametric game equaliser: each band's filter, frequency, width and gain, live | Not listed | Yes, over RACE `0x000A` (apm `0x0007_01pp`), and the stored record `0x500B` | Has | Confirmed | Untried | `0x000A`, `0x500B` | On from 0.4.0 (DECISIONS.md, 31 October), with headset checks 32 to 36 passed and 31, a Swarm II flash, skipped for 0.4.0: turning on and off from the Equaliser page, through the dock or the cable, Neap's own presets, filter import, profiles that hold a shape, giving way to another app's ten-band equaliser, turning off after a Swarm II flash, and the measured response, a target and Auto-EQ drawn on the curve. SP2Tools proved the live commands on the owner's headset; Neap read and wrote the stored record through the dock on the owner's headset (28 October); the record write has not been tried on Linux. |
| Mic equaliser, 4 presets and 10 bands | Listed | Yes | Has | Confirmed | Confirmed | `0x1310`–`0x13C0` | — |
| Custom presets on the headset, save and delete | Listed | Yes | Has | Confirmed | Confirmed | `0x1600`–`0x1630` | Swarm II's software-only presets aren't in Neap; Neap's are all on the headset. |

### Assignment

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Mode button: noise cancellation, cycle game presets, noise gate | Listed | Yes | Has | Confirmed | Confirmed | `0xB20` | Stock firmware: while Neap runs, the Mode button steps through noise cancellation, transparency and off. Edited firmware (written on Windows from 0.5.0; read from the headset's flash on both Windows and Linux as it connects): the headset steps through off, transparency and noise cancellation itself, and Neap only follows, each press seen on the owner's headset on 12 November; see Evidence. |
| Lower wheel: monitoring, game and chat mix, bass, treble, noise gate | Listed | Yes | Has | Confirmed | Confirmed | `0xA20` | — |

### Additional settings

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Battery level | Listed | Yes | Has | Confirmed | Confirmed | `0x240` | Shown as "Settling…" until a fresh battery's reading steadies. |
| Spare battery charging in the dock | Not listed | Yes | Has | Confirmed | Confirmed | `0x250` | Shown with a bolt while it charges, since the level isn't reliable then. |
| Drivers status | Listed | — | Not planned | — | — | — | Swarm II's own drivers. |
| Connection, transmitter status, platform | Listed | Yes | Has | Confirmed | Confirmed | `0x290`, `0x400`–`0x460` | — |
| Bluetooth on/off and pairing | Not listed | Yes (volatile until restart) | Has | Confirmed | Untried | RACE `0x1680` (`0x1423ebf0`), `0x0D00`, `0x0D01` -> `0x0F92` | Turn Bluetooth off/on independently of 2.4 GHz (`BT_STANDBY` / `BT_ACTIVE`) and start/stop pairing while already connected (`DSC` / `EXIT-DSC`), confirmed on the owner's Stealth Pro II on 2026-12-31. Open follow-ups: master-only firmware edit to keep Bluetooth off across restarts away from the PC while keeping physical BT button wake/pairing working, plus slave read-back for connected Bluetooth device name and already-connected 2nd-device pairing completion. |
| Headset name | Not listed | Shown; changing it is unknown | Has | Confirmed on the dock | Untried; the reading passes a test laid out as sysfs is, on Linux | The USB product string of the piece Neap talks through: "Stealth Pro II Xbox" from the white Xbox dock (Seen, and read by Neap on the headset); "Stealth Pro II Xbox Headset" from the headset on its cable (Seen in Windows' device list). Shown as the firmware gives it, so the cable alone shows the longer name. With the dock answering too, Neap goes on talking through the dock and shows its name. `0x220`, "My Headset" from the factory, is no longer shown | Check the name on the USB Transmitter and the PC edition, and on Linux. A rename of the Bluetooth name (SP2Tools: NVKey `0xF202`) is not offered. |
| Pop-up battery warnings | Listed | Yes, on the PC | Missing | — | — | Done on the PC | Decide whether Neap should warn. |
| Battery in the notification area | Listed | Yes | Has | Confirmed | Confirmed | — | Shown in the icon's tooltip, and from 0.6.0 optionally as a battery icon or percentage in place of Neap's tray icon (always or at/below a chosen level). |
| Auto shut-off (off, 5, 10, 20, 30 min) | Listed | Yes | Has | Confirmed | Confirmed | `0x280` | — |
| Wake on motion | Listed | Yes | Has | Confirmed | Confirmed | `0x2E0` | Turtle Beach's article lists it in Swarm II's desktop app. |
| Hotkeys: volume mute, Superhuman Hearing, noise gate, mic mute, noise cancellation | Listed | Yes, on the PC | Missing | — | — | — | Neap has global shortcuts for the game/chat mix and for switching profiles (0.6.0); per-setting hotkeys are not built. |
| Voice prompt for each transmitter (none, 1–4) | Listed | Unknown: not yet found | Missing | — | — | Unknown | Turtle Beach's article lists it under Charging Hub. Find where it's kept. |
| Voice prompt volume | Listed; mobile app only since June 2026 | Yes | Has | Confirmed | Confirmed | `0x2D0` | Swarm II's desktop app has had it switched off since 1.0.0.47. |
| Dock light brightness, two lights | Listed | Yes | Has | Confirmed | Confirmed | `0x401`, `0x402` | — |
| Firmware updates | Listed | Yes, but Neap leaves updates to Swarm II | Not planned | — | — | — | Neap never updates the firmware; use Swarm II for official firmware updates. |
| Firmware edits (Mode button cycle, idle LED, transmitter lights) | Not listed | Yes | Has | Confirmed | Untried; writing is disabled on Linux (reading flash state works) | `0x08232000`, `0x082F9000`, `0x08349000`, `0x08203000`, `0x08204000` | Windows only (`FirmwareEdit.Released`), for a Stealth Pro II only (DECISIONS.md, 6 November): headset edits (`0x08232000`, `0x082F9000`, `0x08349000`) shipped in 0.5.0 after passing checks 37 to 41 in `docs/design/HEADSET-CHECKS.md` on the owner's headset; transmitter edits shipped in 0.6.1 for the disconnected status ring (`0x08203000`, rows `0x32` and `0x35`, proven on the owner's Charging Dock on 27 December 2026, GitHub issue 20) and the mic-mute light (`0x08204000`, row `0x3d`, steady red / steady orange / off). On Linux, the Firmware page is hidden until check 44 passes on hardware, though Neap still reads flash state so edits applied on Windows are detected automatically. Checks 42 (unplugged part way), 43 (Swarm II recovery) and 44 (Linux) are still to run. A firmware write is the riskiest thing Neap could do. |

### Swarm II's own settings

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Updates | Listed | Neap's own | Has | Confirmed | Confirmed | — | One button on Windows and Linux AppImage (from 0.4.0); non-AppImage Linux installs open the download page. |
| Start with the PC | Listed | Neap's own | Has | Confirmed | Confirmed | — | — |
| Language | Listed | Yes | Not planned | — | — | — | English only, written so it can be translated. |
| Macro manager | Listed | Yes, on the PC | Not planned | — | — | — | Out of scope. |

### Physical controls

| Control | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Volume wheel | Quick start guide | — | Has | Confirmed | Confirmed | `0x260` | — |
| Flip-to-mute microphone | Quick start guide | — | Has | Confirmed | Confirmed | `0x600` | — |
| Mute button, with the boom microphone off | Quick start guide | — | Has | Confirmed | Untried | `0x650` | The button is followed, and a write to `0x650` mutes and unmutes with the headset's tone. `0x640` says which microphone is in use and is reported the moment the boom is unplugged or plugged in. Neap follows the arm with the boom in and the button with it out. With the boom in the button does nothing, and the headset undoes a write to `0x650`, so Neap's switch mutes in Windows then and on the headset with the boom out. Confirm the switch with the boom on and off. |
| CrossPlay button (switch transmitters) | Quick start guide | — | Has | Confirmed | Confirmed | `0x400`–`0x460` | Moving between PCs needs the headset switched off and on; see Problems. |
| Bluetooth button | Quick start guide | — | Has | Confirmed | Confirmed | `0x290`, `0x320` | — |

## Problems

| Problem | Found in | Status | Next |
|---|---|---|---|
| The mix didn't follow the chat wheel, on Windows, with the headset connected | Before 0.2.1 | Seen once | Needs the headset to pin down. |
| After the link dropped and came back several times, profiles kept loading and the mic button stopped working | Before 0.2.1 | Not reproduced | Needs the headset, with no other program asking the transmitter. |
| Neap showed the headset off for 30 hours while sound played through the dock | Before 0.2.1 | Logged better; waiting for it again | Read the log next time. |
| Moving the headset to a transmitter on another PC needs it switched off and on before settings can be read | Before 0.2.1 | Open; high priority | Research how Swarm II handles it. Every experiment needs the owner's go-ahead. |
| With both transmitter lights amber, no sound can still show as connected | Before 0.2.1 | Known limit | — |
| At power-on, a transmitter's stale answer can show the wrong transmitter for about 16 seconds | Before 0.2.1 | Known limit | — |

## Next

- [ ] Find where the per-transmitter voice prompt (none, 1–4) is kept.
- [ ] Decide on hotkeys for more than the mix, Chat Boost and battery warnings.
- [ ] Read the Xbox edition's article for anything it lists differently.
- [ ] Linux: the audio format on other systems, and a tester on a system
      other than the Steam Deck.

## Evidence

Newest first. [FINDINGS.md](../../FINDINGS.md) has every key and how each
was confirmed.

- 2026-12-31 — Owner, Charging Dock (`229B`), GitHub issues 28 and 29
  (`SP2Tools` `F338`–`F348`): live slave Bluetooth state read reliably from
  master RAM `0x1423ebf0` via RACE `0x1680` (`0x00` off, `0x01` on/idle,
  `0x02` pairing, `0x03` connected, `0x18` A2DP streaming; CoAP `0x290` reads
  `2` for both off and on/idle). Partner check `0x0D00` (`05 5A`, HID relay
  bit `0x80`) returned `00 02`, and `0x0D01 -> 0x0F92` relayed allowlisted
  volatile ATCI commands (`status=0x00`): `AT+BTCMIT=BT_STANDBY` /
  `AT+BTCMIT=BT_ACTIVE` toggled Bluetooth off and back on cleanly across two
  consecutive cycles without dropping 2.4 GHz or CoAP settings, and
  `AT+BTCMIT=DSC` / `EXIT-DSC` started and stopped discoverable pairing (blue
  LED flashing, visible to a second device) while phone 1 stayed connected.
  Neap UI check pending: tap-to-pair completion on a second device, phone 1
  bond survival, and repeated off/on toggles from the Device page.
- 2026-12-27 — Owner, Charging Dock (`229B`), GitHub issue 20: dock BootROM
  sector write and revert proven end to end on empty sector `0x08252000`
  using the same `WriteProgram` stub as the headset (`SP2Tools` `F336`),
  and sector `0x08203000` (rows `0x32` and `0x35` set to off `01 00 00 00 00 00`)
  written and verified byte-for-byte over RACE `0x0201` (`F337`). Confirmed
  by eye: status ring stays dark both after reboot (`0x32`) and after
  switching the headset on and back off (`0x35`), while connected and
  battery-slot lights work normally.
- 2026-11-13 — GitHub issue 13: Home said the spare battery was Charging
  with the dock's slot empty, after Neap restarted or the headset
  reconnected. Reproduced on the owner's headset: switched off, spare taken
  out, switched on, and the dock reported the spare as 0, not the 255 of an
  empty slot, which Neap read as a battery charging. 0 is now an empty slot
  (0.5.1); not yet seen on the headset with the fix.
- 2026-11-13 — Owner, the try-it copy, through the Charging Dock, the
  reworked noise cycle edit's last checks, each matched in the app log.
  Switched off and on in transparency, the headset came back in
  transparency and Neap showed it (`0x750` 1, `0x760` 0 on reconnect). Each
  mode chosen in Neap, then one Mode press, moved on to the next step from
  where Neap had put it. The three modes and their tones sounded as before
  the re-write (owner, by ear). In the same sitting the flash read two
  seconds after the reconnect gave the noise cycle as Changed, while the
  edit went on working and every earlier read had said Installed: a read
  gone wrong. Neap now reads such a value again before believing it (not
  yet seen to catch one).
- 2026-11-12 — Owner, the try-it copy: the reworked noise cycle edit applied
  over the older code, which read as Changed. Both sections read back as
  written; the light edit was already on, so its session wrote nothing.
  Switched on again through the Charging Dock, the edit read as Installed
  and four Mode presses were each reported as they happened: off, then
  transparency (`0x750` 1, `0x760` 0), then noise cancellation (`0x760`
  100), then off. So the level now reaches the PC, and the press from
  transparency to noise cancellation, silent before, is seen *(measured,
  from the app log)*. The owner then pressed through the modes again and the
  mode Neap showed matched what was heard each time.
- 2026-11-12 — Owner's headset, edited firmware, the try-it copy's log of
  four Mode presses through the Charging Dock: off to transparency was
  reported as `0x750` 1 with `0x760` still 100, the step to noise
  cancellation sent nothing, and the step to off was reported. Asked about
  every 0.7 seconds, `0x760` stayed 100 throughout. So Neap shows Cancelling
  in transparency. SP2Tools reads in the firmware that a level change is
  never passed to the chip that answers the PC *(read from the code)*. The
  edit Neap carries now sends the level itself after setting it, 158 bytes
  in place of 108 at the same address with the same call *(SP2Tools, read
  from the firmware of both chips and checked by decoding the bytes)*.

Older entries: [docs/headsets/history/stealth-pro-ii.md](history/stealth-pro-ii.md).
