# Stealth 600 Gen 3

In progress, gated behind `TestBuildOnly` for four-number test builds. Two Linux
owners sent recordings — a 600X Gen 3 (issue 27, including a 0.6.0 guided
capture) and a 600PC Gen 3 (issue 25) — both running firmware `6.173.1669.0`.
Both share the Atlas Air's key layout (`0x260` volume mirror, `0x290` source,
`0x630` mic monitoring level, `SHH` at `0x800`–`0x820`, `Prm` at `0xC00`, no
`SAF` or `3DT`) plus a lower dial (`0xA20`) and a Mode button (`0xB20` with `0`
cycling Game EQ presets).

- **Hardware:** Xbox (600X): USB Transmitter `2232`, headset `2235`; PC
  (600PC): USB Transmitter `224C`, headset `224E`; firmware `6.173.1669.0`. No
  dock. PlayStation (`600P`) and other colourway PIDs not yet recorded.
- **Turtle Beach's feature list:** Stealth 600 Gen 3 (Xbox) – Swarm II App
  (Desktop Version), updated 24 June 2026 (summarised in
  [FINDINGS.md](../../FINDINGS.md)).
- **Testers:** two on Linux — Nobara on
  [issue 25](https://github.com/lykosapps/Neap/issues/25) (600PC) and
  Debian/Fedora on [issue 27](https://github.com/lykosapps/Neap/issues/27)
  (600X). No Windows tester yet.
- **Latest test build:** `0.6.1.4`, published 29 December 2026.

## Connection

| System | Neap connects | How sure | Next |
|---|---|---|---|
| Windows | Not yet tried | Untried | Needs a Windows tester. |
| Linux | Yes, through the USB Transmitter (`2232` and `224C`), including reconnect after power cycle via silent-transmitter restart | Seen in 0.5.1 and 0.6.0 recordings (14, 26 and 27 December 2026) | Confirm sustained stability and writes in test build `0.6.1.4`. |

## Features

### Audio

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Master volume, on/off | Listed | Yes | Has, test | Untried | Seen | Set through the system's output | Confirm in test build. |
| Master volume, level | Listed | Yes | Has, test | Untried | Seen | Set through the system's output; shown from `0x260` | `0x260` followed the volume wheel (`21 → 0 → 100`) while `0x2A0` stayed at `100`. |
| Superhuman Hearing, on/off | Listed | Yes | Has, test | Untried | Seen | `0x800` | Seen in 0.6.0 capture (`SHH` group); turned off automatically when Mode button changed EQ preset (`HearingOffAfterEqualiser = "SHH"`). Confirm write in test build. |
| Superhuman Hearing, type (Legacy, Footsteps, Gunshots) | Listed | Yes | Has, test | Untried | Seen | `0x810`, 0–2 | Seen reading `0`; confirm audible change in test build. |
| Superhuman Hearing, level | Not listed | Probably, at `0x820` | Has, test | Untried | Seen | `0x820`, 0–100 | Reported `100` in 0.6.0 capture; ask tester whether changing it is audible or should be hidden. |
| Game and chat mix | Listed | Yes | Has, test | Untried | Untried | Done on the PC | `3DT` returns Not Found; confirm PC mix in test build. |
| Chat Boost | Listed | Only on the PC (`0x270` is a flag) | Not planned | — | — | `0x270` | Not planned. |

### Microphone

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Microphone mute | Listed | Yes | Has, test | Untried | Seen | Done on the PC; headset boom switch at `0x600` | `0x600` flipped `0 ↔ 1` with boom in both recordings and synced system mute. |
| Sensitivity | Listed | Yes | Has, test | Untried | Seen | Done on the PC; mirrored in `0x610` | `0x610` mirrored capture volume (`34 → 100`). Confirm write in test build. |
| Monitoring, on/off | Listed | Yes, at `0x620` | Hidden | Untried | Seen | `0x620`, 1 off, 0 on | Toggled with boom mute and dial movement; level `0` is off, so no separate switch is offered. |
| Monitoring, level | Listed | Yes | Has, test | Untried | Seen | `0x630`, 0–100 | Lower dial stepped `0x630` by 5 in both recordings. Confirm write and `ReadsMonitoringBack` gain log in test build. |
| Noise gate, on/off | Listed | Yes | Has, test | Untried | Seen | `0x700` | Read cleanly as `1` at connect in `0.6.1.1` and `0.6.1.3` (`NG` via `RNG`); `Unread` cleared. |
| Noise gate, level | Listed | Yes | Has, test | Untried | Seen | `0x710`, 0–100 | Read cleanly as `60` (`0.6.1.1`) and `50` (`0.6.1.3`); `Unread` cleared. |

### Equaliser

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Game equaliser, 4 presets | Listed | Yes | Has, test | Untried | Seen | `0x1210` | Mode button cycled `1`–`4` and custom slot `16` (`"Music"`). Custom preset switch is silent in firmware (factory presets beep 1–4 times; Turtle Beach docs list beeps for the 4 built-in presets only). |
| Game equaliser, 10 bands | Listed | Yes | Has, test | Untried | Seen | `0x1220`–`0x12B0`, tenths of a dB, ±9 dB | Live band changes confirmed audible in `0.6.1.1` (takes effect on mouse release without saving). |
| Parametric game equaliser | Not listed | Yes, as on Atlas Air | Has, test | Untried | Seen | `0x000A`, `0x500B` | `0.6.1.3` logged stock `0x500B` bands (`31.5 Hz`, width `1.414`, filter `4`, band 6 `1000 Hz`) matching Atlas Air, Stealth Pro II and Stealth 700 Gen 3; `HasParametricBands = true` enabled for test builds. Live changes also reported audible in `0.6.1.1`. |
| Mic equaliser, 4 presets | Listed | Yes | Has, test | Untried | Seen | `0x1310` | Read `1` (`Signature Sound`) and custom slot `17` (`"Voice EQ"`); confirm write in test build. |
| Mic equaliser, 10 bands | Listed | Yes | Has, test | Untried | Seen | `0x1320`–`0x13B0` | Live band changes reported audible in `0.6.1.1`. |
| Custom presets, save and delete | Listed | Yes | Has, test | Untried | Seen | `0x1600`–`0x1630` | `0.6.1.1` deleted Mic slot 1 while slot 2 (`"Voice EQ"`) stayed, and `0x1620` drifted to `2` in `0.6.1.3` even though all 5 slots answered explicitly (1 preset, 4 empty); `CustomsRead.Complete` now accepts explicitly answered slots. |

### Controls

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Mode button | Listed | Yes | Has, test | Untried | Seen | `0xB20`: `0` next Game EQ preset, `1` noise gate | `0` cycling Game EQ presets confirmed in both recordings (no beep on custom slot `16` from firmware); `1` from SP2Tools F126 (v6 firmware). Confirm `0` and `1` writes in test build. |
| Lower dial | Listed | Yes | Has, test | Untried | Seen | `0xA20`, 1–5; `0x500`–`0x540` (`Swm`) | `1` confirmed as mic monitoring level in both recordings. Value `2` (game/chat mix) now enables `0x500` (`SwarmActive`) in test builds via `Swm`, with `0x530 → 0x800` Superhuman Hearing forwarding; unverified on hardware. Confirm `2`–`5`. |

### Additional settings

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Battery level | Listed | Yes | Has, test | Untried | Seen | `0x240` | Reported `98%`–`100%` in `0.6.1.1` on the headset's own 60 s cadence (`:16.3`, moving `100 ↔ 99 ↔ 98`); read `100%` after a fresh full charge in `0.6.1.3`. Staying near 100% after ~20 h of an 80 h cell is the headset firmware's upper voltage-curve gauge, not Neap caching. |
| Connection and transmitter status | Listed | Yes | Has, test | Untried | Seen | `0x290` | `1` on transmitter, `0` when switched to Bluetooth (`LinkStateIsSource = true`). |
| Auto shut-off (never, 5, 10, 20, 30 min) | Listed | Yes | Has, test | Untried | Seen | `0x280`, 0–4 | Reported `4` (30 minutes) in 0.6.0 capture and `1` (5 minutes) in `0.6.1.1`/`0.6.1.3`. |
| Transmitter light brightness | Listed | Yes | Has, test | Untried | Seen | `0x430`; read via `RTX` / RACE `0x0006` op 3 | Read cleanly as `100` in `0.6.1.1` and `0.6.1.3`; `Unread` cleared. |
| Voice and tone prompt level | Listed | Yes | Has, test | Untried | Seen | `0xC00`, 0–15 | Reported `50` (max step 15) in 0.6.0 capture (`Prm` group). Confirm audible write in test build. |

### Physical controls

| Control | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Volume wheel | Quick start guide | — | Has, test | Untried | Seen | `0x260` | — |
| Flip-to-mute microphone | Quick start guide | — | Has, test | Untried | Seen | `0x600` | — |
| QuickSwitch (transmitter or Bluetooth) | Quick start guide | — | Has, test | Untried | Seen | `0x290` | — |
| Bluetooth button | Quick start guide | — | Has, test | Untried | Seen | `0x290`, signal `0x310` | — |
| Chat wheel (lower dial assigned to mix) | Listed | Yes, via `Swm` | Has, test | Untried | Untried | `0x510` while `0x500 = 1` | Scoped `0x500 = 1` (only while `0xA20 = 2`, cleared on release) and `0x530 → 0x800` forwarding added for test builds; unverified on 600 Gen 3 hardware. |

### Shown by Neap, not on the Stealth 600 Gen 3

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Noise cancellation / transparency | Not listed | No | Hidden | — | — | `SAF` returns Not Found | Not offered. |
| AI noise reduction | Not listed | No | Hidden | — | — | `0x630` is mic monitoring here | Not offered. |
| Wake on motion | Not listed | No | Hidden | — | — | Not in `GSI` | Not offered. |
| CrossPlay / charging dock | Not listed | No | Hidden | — | — | `TX1`–`TX4` silent | Not offered. |

## Problems

| Problem | Found in | Status | Next |
|---|---|---|---|
| Guided capture `power_cycle` step did not detect the headset powering back on, even though Neap reconnected cleanly via silent-transmitter restart | 0.6.0 | Fixed | `CaptureGuide` now gives `power_cycle` its own step kind tracked through `Headset.StatusChanged`, logs status transitions in recordings, and filters `0x310`/`0x360` RSSI noise. Confirm in test build `0.6.1.4`. |
| Custom EQ preset switch via Mode button plays no beep | 0.6.1.3 | Firmware behaviour | Turtle Beach's Stealth 600 Gen 3 documentation only defines 1–4 beeps for the 4 built-in presets; Neap sends no write and does not touch `0xC10`. |
| Battery stays at 98–100% after ~20 h of use | 0.6.1.3 | Firmware behaviour | Neap reads `0x240` directly with no caching; `0x240` ticked `100% ↔ 99% ↔ 98%` every 60 s in `0.6.1.1`. Ask tester for another recording once the battery drops lower. |
| Mic `0x1620` (`mic_preset_count`) drifted to `2` with 1 preset left after deleting slot 1 and power-cycling | 0.6.1.3 | Fixed | `CustomsRead.Complete` now accepts banks where all 5 slots explicitly answer preset or empty, with a catch-up retry and log line when the count disagrees. |
| Relayed RACE replies on connect left stale `Swm` tail bytes in the parser buffer and raw control bytes in the log | 0.6.1.3 | Fixed | `Frames.PayloadOf` now masks the `0x80` relay flag bit, `Exchange` and `ReadGameEqRecord` record `_lastReport`, and `EventParser.Clipped` escapes non-printable/non-ASCII bytes. |

## Next

- [x] Publish test build `0.6.1.4` with guided `power_cycle` tracking, `Frames.PayloadOf` relay-bit masking, `CustomsRead.Complete` slot-answer handling, `HasParametricBands = true`, cleared `Unread`, and `"Ver"` in `MissingCategories`.
- [ ] Ask testers on issues 25 and 27 to confirm in `0.6.1.4` the guided power-cycle step, custom Mic preset saving, clean startup log, live parametric EQ, lower-dial game/chat mix (`Swm` + scoped `0x500 = 1` while `0xA20 = 2`), physical Superhuman Hearing button forwarding, and remaining writes (Superhuman Hearing level, voice prompts, light, Mode button `0`/`1`, lower dial `1`–`5`).
- [ ] Check a follow-up Stealth 600X Gen 3 recording after longer discharge to confirm how `0x240` tracks lower battery levels.
- [ ] Add remaining PlayStation (`600P`) and colourway PIDs from Swarm II's `settings.json` or future recordings.
- [ ] Once writes are confirmed, remove `TestBuildOnly`.

## Evidence

- 2026-12-29 — Published test build `0.6.1.4` with the Stealth 600 Gen 3 updates and fixes above.
- 2026-12-29 — 600X Gen 3 `0.6.1.3` recording on Fedora 45 (issue 27): `NG` (`0x700 = 1`, `0x710 = 50`) and `TX` (`0x430 = 100`) read cleanly, `Ver` returned Not Found, stock `0x500B` parametric bands read `31.5 Hz`, width `1.414`, filter `4`, band 6 `1000 Hz`, and `0x240` read `100%` after a fresh full charge. Mode button cycled `1`–`4` and custom slot `16` (`"Music"`) with no Neap writes (`0xC10 = 0`, firmware plays no beep on custom slot `16`). Found `0x1620` drifted to `2` with only slot 2 (`"Voice EQ"`) populated, and relayed RACE replies leaked stale `Swm` tail bytes (`0x80` flag unmasked in `Frames.PayloadOf`). Enabled `HasParametricBands = true`, cleared `Unread`, added `"Ver"` to `MissingCategories`, and fixed `power_cycle`, `Frames.PayloadOf`, `_lastReport`, `EventParser.Clipped`, and `CustomsRead.Complete`.
- 2026-12-28 — 600X Gen 3 `0.6.1.1` recording on Debian (issue 27): `NG` (`0x700 = 1`, `0x710 = 60`) and `TX` (`0x430 = 100`) read cleanly; tester reported live 10-band Game/Mic EQ and live parametric EQ worked audibly; `0x240` moved `100% ↔ 99% ↔ 98%` on the headset's 60 s cadence (`:16.3`); `0x280` read `1` (5 minutes); Mic slot 1 was emptied while slot 2 (`"Voice EQ"`) stayed and `0x1620` jumped from `1` to `2`.
- 2026-12-29 — Added `Swm` (`SSwm`), `0x500`–`0x540` registry entries, `SwarmChatWheel` (scoped `0x500 = 1` only while `0xA20 = 2`, cleared on release, `0x530 → 0x800` forwarding), and `Feature.ChatWheel` for test builds (unverified on 600 Gen 3 hardware).
- 2026-12-27 — 600X Gen 3 0.6.0 guided capture on Fedora 45 (issue 27): probed `SHH` (`0x800`–`0x830`) and `Prm` (`0xC00`–`0xC10`), confirmed `0x260` volume wheel, `0x630` lower-dial mic monitoring, `0x600`/`0x620` boom mute, `0xB20 = 0` cycling Game EQ presets including custom slot `16` (`"Music"`), EQ preset turning `0x800` off, and `0x290` flipping `1 → 0 → 1` on QuickSwitch.
- 2026-12-26 — 600X Gen 3 0.5.1 recording on Debian (issue 27): transmitter `2232`, headset `2235`, firmware `6.173.1669.0`.
- 2026-12-14 — 600PC Gen 3 0.5.1 recording on Nobara (issue 25): transmitter `224C`, headset `224E`, firmware `6.173.1669.0`, matching 600X key layout and Mode button `0xB20 = 0` cycling Game EQ presets.
