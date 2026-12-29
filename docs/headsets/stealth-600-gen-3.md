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
- **Latest test build:** `0.6.1.1`, published 28 December 2026.

## Connection

| System | Neap connects | How sure | Next |
|---|---|---|---|
| Windows | Not yet tried | Untried | Needs a Windows tester. |
| Linux | Yes, through the USB Transmitter (`2232` and `224C`), including reconnect after power cycle via silent-transmitter restart | Seen in 0.5.1 and 0.6.0 recordings (14, 26 and 27 December 2026) | Confirm sustained stability and writes in test build `0.6.1.1`. |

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
| Noise gate, on/off | Listed | Yes | Has, test | Untried | Untried | `0x700` | `NG` went unanswered in 0.6.0 due to malformed `SNG`; fixed to `RNG` (SP2Tools F227). Confirm read and write in test build. |
| Noise gate, level | Listed | Yes | Has, test | Untried | Untried | `0x710`, 0–100 | As Noise gate on/off. |

### Equaliser

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Game equaliser, 4 presets | Listed | Yes | Has, test | Untried | Seen | `0x1210` | Mode button cycled `1` Signature Sound, `2` Bass Boost, `3` Bass & Treble Boost, `4` Vocal Boost, and custom slot `16`. Confirm write in test build. |
| Game equaliser, 10 bands | Listed | Yes | Has, test | Untried | Seen | `0x1220`–`0x12B0`, tenths of a dB, ±9 dB | Seen matching Stealth Pro II and Atlas Air curves. Confirm write in test build. |
| Parametric game equaliser | Not listed | Probably, as on Atlas Air | Hidden | Untried | Untried | `0x000A`, `0x500B` | `LogsParametricBands = true` in test build to verify stock bands safely before enabling live writes. |
| Mic equaliser, 4 presets | Listed | Yes | Has, test | Untried | Seen | `0x1310` | Read `1` Signature Sound; confirm write in test build. |
| Mic equaliser, 10 bands | Listed | Yes | Has, test | Untried | Seen | `0x1320`–`0x13B0` | Confirm write in test build. |
| Custom presets, save and delete | Listed | Yes | Has, test | Untried | Seen | `0x1600`–`0x1630` | `0x1600` read `1` matching slot `16` `"Music"` in issue 27. Confirm save and delete in test build. |

### Controls

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Mode button | Listed | Yes | Has, test | Untried | Seen | `0xB20`: `0` next Game EQ preset, `1` noise gate | `0` cycling Game EQ presets confirmed in both recordings; `1` from SP2Tools F126 (v6 firmware). Confirm `0` and `1` writes in test build. |
| Lower dial | Listed | Yes | Has, test | Untried | Seen | `0xA20`, 1–5; `0x500`–`0x540` (`Swm`) | `1` confirmed as mic monitoring level in both recordings. Value `2` (game/chat mix) now enables `0x500` (`SwarmActive`) in test builds via `Swm`, with `0x530 → 0x800` Superhuman Hearing forwarding; unverified on hardware. Confirm `2`–`5`. |

### Additional settings

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Battery level | Listed | Yes | Has, test | Untried | Seen | `0x240` | Reported `98%`–`100%` in both recordings. |
| Connection and transmitter status | Listed | Yes | Has, test | Untried | Seen | `0x290` | `1` on transmitter, `0` when switched to Bluetooth (`LinkStateIsSource = true`). |
| Auto shut-off (never, 5, 10, 20, 30 min) | Listed | Yes | Has, test | Untried | Seen | `0x280`, 0–4 | Reported `4` (30 minutes) in both recordings. Confirm write in test build. |
| Transmitter light brightness | Listed | Yes | Has, test | Untried | Untried | `0x430`; read via `RTX` / RACE `0x0006` op 3 | Confirm read and write in test build. |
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
| Guided capture `power_cycle` step did not detect the headset powering back on, even though Neap reconnected cleanly via silent-transmitter restart | 0.6.0 | Open | `RecordingDialogs` listens to `DeviceEvent` rather than `Headset.StateChanged` during the power-cycle step. |

## Next

- [ ] Publish test build `0.6.1.1` and ask testers on issues 25 and 27 to confirm writes (EQ, custom preset, monitoring, Superhuman Hearing, noise gate, voice prompts, light, auto shut-off, Mode button `0`/`1`, lower dial `1`–`5`) and return an app log showing `RNG`/`RTX` reads and stock parametric bands.
- [ ] Verify lower-dial game/chat mix (`Swm` + scoped `0x500 = 1` while `0xA20 = 2`) and physical Superhuman Hearing button forwarding on hardware.
- [ ] Add remaining PlayStation (`600P`) and colourway PIDs from Swarm II's `settings.json` or future recordings.
- [ ] Once writes are confirmed, remove `TestBuildOnly` and decide on `HasParametricBands`.

## Evidence

- 2026-12-29 — Added `Swm` (`SSwm`), `0x500`–`0x540` registry entries, `SwarmChatWheel` (scoped `0x500 = 1` only while `0xA20 = 2`, cleared on release, `0x530 → 0x800` forwarding), and `Feature.ChatWheel` for test builds (unverified on 600 Gen 3 hardware).
- 2026-12-27 — 600X Gen 3 0.6.0 guided capture on Fedora 45 (issue 27): probed `SHH` (`0x800`–`0x830`) and `Prm` (`0xC00`–`0xC10`), confirmed `0x260` volume wheel, `0x630` lower-dial mic monitoring, `0x600`/`0x620` boom mute, `0xB20 = 0` cycling Game EQ presets including custom slot `16` (`"Music"`), EQ preset turning `0x800` off, and `0x290` flipping `1 → 0 → 1` on QuickSwitch.
- 2026-12-26 — 600X Gen 3 0.5.1 recording on Debian (issue 27): transmitter `2232`, headset `2235`, firmware `6.173.1669.0`.
- 2026-12-14 — 600PC Gen 3 0.5.1 recording on Nobara (issue 25): transmitter `224C`, headset `224E`, firmware `6.173.1669.0`, matching 600X key layout and Mode button `0xB20 = 0` cycling Game EQ presets.
