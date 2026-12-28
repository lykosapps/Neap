# Stealth 700 Gen 3

Not supported yet. One owner pasted the headset values from a 0.6.0 guided
capture (issue 19); the full recording, with the groups that did and did not
answer, is still needed before Neap can recognise it, even in a test build.

- **Hardware:** USB Transmitter `2262`, headset `2264` (edition not yet
  known); firmware `6.163.1646.0` on both, the same as the Atlas Air. No dock
  seen.
- **Turtle Beach's feature list:** Stealth 700 Gen 3 (Xbox) – Swarm II App
  (Desktop Version), updated 22 June 2026 (summarised in
  [FINDINGS.md](../../FINDINGS.md)). It says the firmware must first be
  updated from the mobile Swarm II before the desktop app can change settings.
- **Testers:** one, system not yet known, on
  [issue 19](https://github.com/lykosapps/Neap/issues/19); a second owner on
  the same issue has not sent a recording.
- **Latest test build:** none for this headset.

## Connection

| System | Neap connects | How sure | Next |
|---|---|---|---|
| Windows | Unknown | Untried | Ask which system the issue 19 capture came from. |
| Linux | Unknown | Untried | Needs a Linux owner. |

## Features

Turtle Beach's list is the Stealth 600 Gen 3's, with a Superhuman Hearing
level and different quick controls. Keys are from the one pasted capture and
the 600 Gen 3's layout; nothing has been written.

### Audio

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Master volume, level | Listed | Probably | Missing | Untried | Untried | `0x260` read `28`, `0x2A0` read `24` | Unlike the 600 Gen 3, `0x2A0` is not `100`; record turning the upper dial to see which key follows it. |
| Superhuman Hearing, on/off | Listed | Probably, at `0x800` | Missing | Untried | Untried | `SHH` not in the paste | Check the full recording's "Could not read" lines for `SHH`. |
| Superhuman Hearing, type | Listed | Probably, at `0x810` | Missing | Untried | Untried | `SHH` not in the paste | As above. |
| Superhuman Hearing, level | Listed | Probably, at `0x820` | Missing | Untried | Untried | `SHH` not in the paste | As above. |
| Game and chat mix | Listed | Yes, on the PC | Missing | Untried | Untried | Done on the PC | Arrives with recognition. |

### Microphone

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Mute | Listed | Probably | Missing | Untried | Untried | `0x600` read `1` | Record flipping the boom. |
| Sensitivity | Listed | Probably | Missing | Untried | Untried | `0x610` read `100` | Arrives with recognition. |
| Monitoring, level | Listed | Probably, at `0x630` | Missing | Untried | Untried | `0x620` read `0`, `0x630` read `20` | `0x630` is the monitoring level on the 600 Gen 3; record turning the lower dial to confirm. |
| Noise gate | Listed | Probably, at `0x700` | Missing | Untried | Untried | `NG` not in the paste | 0.6.0 asked with the malformed `SNG`; ask again with `0.6.1.1`. |

### Equaliser

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Game equaliser, presets | Listed | Probably | Missing | Untried | Untried | `0x1210` read `1`, "Signature Sound" | Arrives with recognition. |
| Game equaliser, 10 bands | Listed | Probably | Missing | Untried | Untried | `0x1220`–`0x12B0` | Arrives with recognition. |
| Mic equaliser, presets | Listed | Probably | Missing | Untried | Untried | `0x1310` read `3`, "Clarity" | Arrives with recognition. |
| Mic equaliser, 10 bands | Listed | Probably | Missing | Untried | Untried | `0x1320`–`0x13B0` | Arrives with recognition. |
| Custom presets, save and delete | Listed | Probably | Missing | Untried | Untried | `0x1600`–`0x1630`, none saved | Arrives with recognition. |

### Controls

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Mode button | Listed | Probably, at `0xB20` | Missing | Untried | Untried | `0xB20` read `2` | Value `2` has no meaning in Neap; record pressing it. |
| Lower dial | Listed | Probably, at `0xA20` | Missing | Untried | Untried | `0xA20` read `2` | Value `2` is game and chat mix on the 600 Gen 3; record turning it. |

### Additional settings

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Battery level | Listed | Probably | Missing | Untried | Untried | `0x240` read `63`, `0x250` read `0` | Arrives with recognition. |
| Connection and transmitter status | Listed | Probably, at `0x290` | Missing | Untried | Untried | `0x290` read `0` with `0x230` at `1` | `0` means Bluetooth on the 600 Gen 3; ask which the owner was using. |
| Auto shut-off | Listed | Probably | Missing | Untried | Untried | `0x280` read `0` | Arrives with recognition. |
| Transmitter light brightness | Listed | Probably, at `0x430` | Missing | Untried | Untried | `TX` not in the paste | 0.6.0 asked with the malformed `STX`; ask again with `0.6.1.1`. |
| Voice and tone prompt level | Listed | Probably, at `0xC00` | Missing | Untried | Untried | `Prm` not in the paste | Check the full recording. |

### Physical controls

| Control | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Upper volume dial | Listed | — | Missing | Untried | Untried | `0x260` or `0x2A0` | See master volume. |
| Bluetooth volume dial | Listed | — | Missing | Untried | Untried | Unknown; `0x2B0` read `86` and `0x2C0` read `50`, seen on no other headset | Record turning it. |
| CrossPlay button | Listed | Unknown | Missing | Untried | Untried | Unknown | Record pressing it; check the transmitter slots for a second transmitter. |
| Bluetooth multifunction button | Listed | — | Missing | Untried | Untried | `0x290`, signal `0x310` read `-44` | Record pressing it. |

## Problems

| Problem | Found in | Status | Next |
|---|---|---|---|

## Next

- [ ] Get the whole recording file from `0.6.1.1` on issue 19, with the edition and system, using each dial and button during the steps.
- [ ] Get a second recording from the other owner on issue 19.
- [ ] Settle the volume key, `0xA20`/`0xB20` value `2`, `0x2B0`/`0x2C0` and CrossPlay, then add the headset to `HeadsetModels` behind `TestBuildOnly`.
- [ ] Publish a test build with a list of headset checks for each write.

## Evidence

- 2026-12-28 — 0.6.0 guided capture, headset values only (issue 19): headset `2264` at `0x110`, transmitter `2262` at `0x150`, firmware `6.163.1646.0`; `0x260` `28` and `0x2A0` `24`; `0x290` `0`; `0x630` `20`; `0xA20` `2`; `0xB20` `2`; unknown `0x2B0` `86` and `0x2C0` `50`; no `SHH`, `Prm`, `NG` or `TX` values in the paste.
