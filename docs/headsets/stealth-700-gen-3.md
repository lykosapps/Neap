# Stealth 700 Gen 3

In progress, gated behind `TestBuildOnly` for four-number test builds. Two
Windows owners on issue 19 sent full `0.6.1.1` recordings for the PC edition
(`700PC`, transmitter `2262`, headset `2264`, firmware `6.163.1646.0`). One
recording connected cleanly and answered for every expected group; the second
Windows unit stayed `Quiet` even after closing Swarm II. Support is in test
build `0.6.1.2` behind `TestBuildOnly`, along with CoAP Block2 follow-up reads
and Mode button `ChatBoost`, awaiting write confirmation on hardware.

- **Hardware:** PC edition (`700PC`): USB Transmitter `2262`, headset `2264`;
  firmware `6.163.1646.0` on both, the same as the Atlas Air. A second
  CrossPlay transmitter (`2262`) appeared transiently in `Inf` (`0x180`–`0x1b0`)
  and `TX` (`0x450`–`0x490`). Xbox (`700X`) and PlayStation (`700P`) PIDs not
  yet recorded. No charging dock seen.
- **Turtle Beach's feature list:** Stealth 700 Gen 3 (Xbox) – Swarm II App
  (Desktop Version), updated 22 June 2026 (summarised in
  [FINDINGS.md](../../FINDINGS.md)). It says the firmware must first be
  updated from the mobile Swarm II before the desktop app can change settings.
- **Testers:** two on Windows on
  [issue 19](https://github.com/lykosapps/Neap/issues/19). No Linux tester
  yet.
- **Latest test build:** `0.6.1.2`, published 29 December 2026.

## Connection

| System | Neap connects | How sure | Next |
|---|---|---|---|
| Windows | Yes, through USB Transmitter `2262` on one unit (including reconnect after power cycle); a second Windows unit stayed Quiet even after closing Swarm II | Seen (28 December 2026) | Investigate why the second unit stayed Quiet (powered on, CrossPlay on PC transmitter, replug after Swarm II, or firmware update). |
| Linux | Not yet tried | Untried | Needs a Linux owner. |

## Features

Turtle Beach's list is the Stealth 600 Gen 3's, with a Superhuman Hearing
level and different quick controls. Keys are from the `0.6.1.1` Windows
capture and SP2Tools `6.163.1646.0` firmware notes; nothing has been written
yet.

### Audio

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Master volume, on/off | Listed | Yes | Has, test | Seen | Untried | Set through the system's output | `"stealth 700"` added to `HeadsetModels.SoundNames` (matches localized endpoint names such as `Haut-parleurs (Stealth 700PC Gen 3)`). Confirm in test build. |
| Master volume, level | Listed | Yes | Has, test | Seen | Untried | `0x2A0` (`VolumeKey = 0x2A0`); `0x260` stayed at `28` | Upper wheel moved Windows Speakers (`16%`–`50%`, settling at `44%`) and `UP/GSI 0x2A0` 1-to-1 while `0x260` stayed fixed, matching SP2Tools `6.163.1646.0` PC-profile routing. Re-check if `700X` or `700P` captures arrive. |
| Superhuman Hearing, on/off | Listed | Yes | Has, test | Seen | Untried | `0x800` (and `0x830` for Bluetooth) | Read `0x800 = 0`, `0x830 = 0`; pressing a headset button toggled both `0 → 1 → 0` live. `HearingOffAfterEqualiser = "SHH"`. Confirm write in test build. |
| Superhuman Hearing, type (Legacy, Footsteps, Gunshots) | Listed | Yes | Has, test | Seen | Untried | `0x810`, 0–2 | Read `0`. Confirm audible change in test build. |
| Superhuman Hearing, level | Listed | Yes | Has, test | Seen | Untried | `0x820`, 0–100 | Read `60` (firmware default wet/dry blend). Confirm audible write in test build. |
| Game and chat mix | Listed | Yes, on the PC | Has, test | Untried | Untried | Done on the PC (`0x2C0` read `50` default) | `3DT` returns Not Found; `0x2C0` is the Xbox-only `GameChatMix` default (`0x6054`), not a PC mixer. Confirm PC mix in test build. |
| Chat Boost | Listed | Only on the PC (`0x270` is a flag) | Not planned | Seen | Untried | `0x270` | Seen toggling `0 → 1 → 0 → 1` via Mode button (`0xB20 = 2`). No headset DSP stage on PC (SP2Tools F121). Not planned. |

### Microphone

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Mute | Listed | Yes | Has, test | Seen | Untried | `0x600` | Boom down sent `0x600 = 0` and unmuted Windows mic; boom up sent `0x600 = 1` and muted Windows mic. Confirm write in test build. |
| Sensitivity | Listed | Yes | Has, test | Seen | Untried | `0x610` | Read `100`. Confirm write in test build. |
| Monitoring, on/off | Listed | Yes | Has, test | Seen | Untried | `0x620` | Read `0`; boom up sent `0x620 = 1` about 100 ms after `0x600 = 1` (`QuietsMonitoringWhileMuted = true`). Confirm write in test build. |
| Monitoring, level | Listed | Yes | Has, test | Seen | Untried | `0x630` | Read `20` (firmware default `MicMonitorLevel`). Confirm audible write in test build. |
| Noise gate, on/off | Listed | Yes | Has, test | Seen | Untried | `0x700` | `NG` answered cleanly with `0.6.1.1`'s `RNG` fix (`0x700 = 0`). Confirm write in test build. |
| Noise gate, level | Listed | Yes | Has, test | Seen | Untried | `0x710` | Read `0` via `RNG`. Confirm write in test build. |

### Equaliser

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Game equaliser, presets | Listed | Yes | Has, test | Seen | Untried | `0x1210` | Read `1` (`"Signature Sound"`). Confirm write in test build. |
| Game equaliser, 10 bands | Listed | Yes | Has, test | Seen | Untried | `0x1220`–`0x12B0` | Flat `0`s in `0.6.1.1` (initial `0.6.0` paste showed mid-band boost). Confirm write in test build. |
| Parametric game equaliser | Not listed | Probably, as on Atlas Air | Hidden | Untried | Untried | `0x000A`, `0x500B` | Same `6.163.1646.0` firmware as Atlas Air. `LogsParametricBands = true` in test build to verify stock bands before enabling writes. |
| Mic equaliser, presets | Listed | Yes | Has, test | Seen | Untried | `0x1310` | Read `3` (`"Clarity"`). Confirm write in test build. |
| Mic equaliser, 10 bands | Listed | Yes | Has, test | Seen | Untried | `0x1320`–`0x13B0` | Read `-30, -30, -20, 0, 0, 0, 30, 40, 40, 0`. Confirm write in test build. |
| Custom presets, save and delete | Listed | Yes | Has, test | Seen | Untried | `0x1600`–`0x1630` | `CEC` answered (`0x1600 = 0`, `0x1620 = 0`). Confirm save and delete in test build. |

### Controls

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Mode button | Listed | Yes | Has, test | Seen | Untried | `0xB20`: `0` next Game EQ preset, `1` noise gate, `2` Chat Boost | Read `0xB20 = 2`; three presses toggled `UP/GSI 0x270 = 1 → 0 → 1`, confirming SP2Tools F126 on hardware. `ModeAction.ChatBoost` mapped in `ModeButton`, `OptionNames` and `Resources.resw`. Confirm `0`/`1`/`2` writes in test build. |
| Lower dial | Listed | Yes | Has, test | Seen | Untried | `0xA20`, 1–5 | Read `0xA20 = 2`. Turning it sent no events because value `2` (game/chat mix) on PC only emits `0x510` while `0x500` (`SwarmActive`) is `1` (SP2Tools batch G). Confirm `1`–`5` writes in test build. |

### Additional settings

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Battery level | Listed | Yes | Has, test | Seen | Untried | `0x240`, `0x250` | Read `0x240 = 63 → 58` (and `87` in earlier log), `0x250 = 0`. |
| Connection and transmitter status | Listed | Yes | Has, test | Seen | Untried | `0x290`, `0x230`, `0x310` | `0x290` stayed `0` while connected to the PC transmitter (`0x230 = 1`, `0x2A0` tracking Windows volume) with Bluetooth also active (`0x310` signal live). `LinkStateIsSource = false`. |
| Auto shut-off (never, 5, 10, 20, 30 min) | Listed | Yes | Has, test | Seen | Untried | `0x280`, 0–4 | Read `0` (Never). Confirm write in test build. |
| Transmitter light brightness | Listed | Yes | Has, test | Seen | Untried | `0x430` (TX1), `0x480` (TX2); read via `RTX` | `TX` answered cleanly with `0.6.1.1`'s `RTX` fix: TX1 `0x400 = 1`, `0x410 = 2`, `0x420 = 1 → 0`, `0x430 = 18`, `0x440 = 0`; TX2 `0x450 = 1 → 0`, `0x460 = 0`, `0x470 = 0`, `0x480 = 100`, `0x490 = 0`. Confirm writes in test build (`LightReadFromTransmitter = 0x430`). |
| Voice and tone prompt level | Listed | Yes | Has, test | Seen | Untried | `0xC00` (0–15), `0xC10` | `Prm` answered with `0xC00 = 8` (customised inside 0–15 steps, SP2Tools F120) and `0xC10 = 0`. Confirm audible write in test build. |

### Physical controls

| Control | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Upper volume dial | Listed | — | Has, test | Seen | Untried | `0x2A0` | Moves Windows Speakers and `UP/GSI 0x2A0` together while `0x260` stays fixed. |
| Flip-to-mute microphone | Quick start guide | — | Has, test | Seen | Untried | `0x600`, `0x620` | Confirmed toggling mic mute and monitoring mute. |
| Bluetooth volume dial | Listed | — | Missing | Read | Untried | `0x340` (`A2DPVolume`), `0x350` (`HFPVolume`) | `0x340` read `100 → 0`; `0x350` read `0`. Earlier unknown keys `0x2B0` (`86`) and `0x2C0` (`50`) are `XboxVolume` (`0x6055`) and `GameChatMix` (`0x6054`) defaults, not Bluetooth volume. |
| CrossPlay button | Listed | Unknown | Has, test | Seen | Untried | `Inf` `0x180`–`0x1b0`, `TX` `0x450`–`0x490` | Transient second transmitter `10F5:2262` appeared at `0x180`/`0x190` and cleared with `0x450 = 0`. Does not use `TX1`–`TX4`. |
| Bluetooth multifunction button | Listed | — | Has, test | Seen | Untried | `0x300`–`0x360` | Bluetooth RSSI `0x310` streamed `-36` to `-56` in `UP/BT` (`211`/`201`/`216` unsigned in `OR/BT`) while connected via transmitter. |

### Shown by Neap, not on the Stealth 700 Gen 3

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Noise cancellation / transparency | Not listed | No | Hidden | — | — | `SAF` returns Not Found | Not offered. |
| AI noise reduction | Not listed | No | Hidden | — | — | `0x630` is mic monitoring here | Not offered. |
| Chat wheel | Not listed | No | Hidden | — | — | `3DT` returns Not Found | Not offered. |
| Wake on motion | Not listed | No | Hidden | — | — | Not in `GSI` | Not offered. |
| Charging dock / `TX1`–`TX4` slots | Not listed | No | Hidden | — | — | `TX1`–`TX4` silent; `Ver` returns Not Found | Not offered; CrossPlay uses `Inf`/`TX` TX2 keys instead. |

## Problems

| Problem | Found in | Status | Next |
|---|---|---|---|
| `Inf` (`0x100`–`0x1b0`) times out once TX2 (`0x180`/`0x190`) is populated, dropping identity keys and breaking every second heartbeat | 0.6.1.1 | Fixed (unverified on hardware) | CoAP Block2 follow-up reads implemented in `CoapBlock`, `Frames.BuildBlock`, and `HeadsetClient`; confirm with a TX2-populated Windows capture in the next test build. |
| Second Windows unit (`2262`) stayed `Quiet` (`163`–`186` empty 62-byte reads) even after closing Swarm II | 0.6.1.1 | Open | Ask the second owner whether the headset was powered on and switched to the PC transmitter (output was on another device), whether replugging after closing Swarm II helps, and whether firmware was updated via mobile Swarm II. |

## Next

- [x] Support CoAP Block2 follow-up reads in `HeadsetClient` so 200-byte `Inf` replies (with TX2 populated) complete cleanly and heartbeats do not drop `Inf`.
- [x] Add `HeadsetModels.Stealth700Gen3` (`2262`/`2264`, `TestBuildOnly = true`, `VolumeKey = 0x2A0`, `LinkStateIsSource = false`, `OwnKeys`, `ExtraCategories`, `MissingCategories`, `QuietsMonitoringWhileMuted = true`, `HearingOffAfterEqualiser = "SHH"`, `LightReadFromTransmitter = 0x430`, `LogsInputs = true`, `LogsParametricBands = true`), add `"stealth 700"` to `HeadsetModels.SoundNames`, and map `ModeAction.ChatBoost` for `0xB20 = 2`.
- [ ] Follow up with the second Windows owner on issue 19 on why their `2262` stayed `Quiet`, and collect `700X`/`700P` or Linux captures if available.
- [x] Publish test build `0.6.1.2` with Stealth 700PC Gen 3 (`TestBuildOnly`), `ModeAction.ChatBoost`, and CoAP Block2 reads.
- [ ] Run a headset-checks list on Windows in `0.6.1.2` to confirm writes (EQ, custom preset, monitoring, Superhuman Hearing and level, noise gate, voice prompts, transmitter lights `0x430`/`0x480`, auto shut-off, Mode button `0`/`1`/`2`, lower dial `1`–`5`, and Bluetooth/CrossPlay state) and verify CoAP Block2 `Inf` on hardware.

## Evidence

- 2026-12-29 — Published test build `0.6.1.2` with Stealth 700PC Gen 3 (`2262`/`2264`) behind `TestBuildOnly`, `ModeAction.ChatBoost`, and CoAP Block2 multi-block reads; the first Windows owner noted on issue 19 that they actively use CrossPlay switching to a PS5.
- 2026-12-28 — Added `HeadsetModels.Stealth700Gen3` (`TestBuildOnly = true`), `ModeAction.ChatBoost` (`Mode_ChatBoost`), and CoAP Block2 multi-block reads (`CoapBlock`, `Frames.BuildBlock`, `HeadsetClient`) locally awaiting the next test build.
- 2026-12-28 — Second Windows owner, `0.6.1.1` recording (Windows `10.0.22631`, French locale, 6 s, issue 19): confirmed `2262` `"Stealth 700PC Gen 3"` (usage pages `ff13` and `000c`) and localized endpoint `Haut-parleurs (Stealth 700PC Gen 3)`; stayed `Quiet` (`163` empty 62-byte reads, `186` in an earlier `2026-11-26` log) even 4.5 min after Neap closed Swarm II.
- 2026-12-28 — First Windows owner, `0.6.1.1` recording (Windows `10.0.26300`, 3 min 8 s, issue 19): confirmed `700PC` (`2262`/`2264`, firmware `6.163.1646.0`), `0x2A0` tracking Windows volume (`0x260` fixed at `28`), all groups answering except `SAF`/`3DT`/`Ver`/`TX1`–`TX4`, `NG` via `RNG` and `TX` via `RTX` (`0x430 = 18`, `0x480 = 100`), `SHH` (`0x800`/`0x830` toggling live, `0x820 = 60`), `Prm` (`0xC00 = 8`), `0x600`/`0x620` boom mute, `0xB20 = 2` toggling `0x270` Chat Boost, `0xA20 = 2` silent without `0x500`, `0x290` staying `0` with simultaneous BT (`0x310`/`0x340`), `0x2B0`/`0x2C0` confirmed as `XboxVolume`/`GameChatMix` defaults, transient TX2 (`0x180`/`0x190` = `10F5:2262`) triggering CoAP Block2 (`91 0B 51 C8`, 200 bytes) `Inf` timeout, reconnect after power cycle, and earlier `2026-11-15` unasked report `070700055C0300802C01`.
- 2026-12-28 — First Windows owner, `0.6.0` guided capture, headset values only (issue 19): headset `2264` at `0x110`, transmitter `2262` at `0x150`, firmware `6.163.1646.0`; `0x260` `28` and `0x2A0` `24`; `0x290` `0`; `0x630` `20`; `0xA20` `2`; `0xB20` `2`; `0x2B0` `86` and `0x2C0` `50`; no `SHH`, `Prm`, `NG` or `TX` values in the paste.
