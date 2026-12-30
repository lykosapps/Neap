# Stealth 700 Gen 3

In progress, gated behind `TestBuildOnly` for four-number test builds. Two
Windows owners on issue 19 sent recordings for the PC edition (`700PC`,
transmitter `2262`, headset `2264`, firmware `6.163.1646.0`). In test build
`0.6.1.2`, the first Windows owner confirmed connecting (including CoAP Block2
`Inf` with a second CrossPlay transmitter and power-cycle reconnect), Mode button
writes (`0xB20`), stock parametric bands (`0x500B`), sound/mic/96 kHz matching,
and reported all controls working except the lower chat dial (`0xA20 = 2`).
`Swm` reading with scoped `0x500` chat-dial support (and `0x530`→`0x800`
Superhuman Hearing forwarding) plus `HasParametricBands = true` are now added
for the next test build. The second Windows unit stayed `Quiet` even after
closing Swarm II.

- **Hardware:** PC edition (`700PC`): USB Transmitter `2262`, headset `2264`;
  Xbox edition (`700X`): USB Transmitter `2251`, headset `2253`; firmware
  `6.163.1646.0` on both, the same as the Atlas Air. A second CrossPlay
  transmitter (`10F5:9000` in `0.6.1.2` and `0.6.1.4`, `10F5:2262` in
  `0.6.1.1`) appeared in `Inf` (`0x180`–`0x1b0`) and `TX` (`0x450`–`0x490`).
  PlayStation (`700P`) PIDs not yet recorded. No charging dock seen.
- **Turtle Beach's feature list:** Stealth 700 Gen 3 (Xbox) – Swarm II App
  (Desktop Version), updated 22 June 2026 (summarised in
  [FINDINGS.md](../../FINDINGS.md)). It says the firmware must first be
  updated from the mobile Swarm II before the desktop app can change settings.
- **Testers:** two on Windows (`700PC`) on
  [issue 19](https://github.com/lykosapps/Neap/issues/19), one on Windows
  (`700X`) on [issue 34](https://github.com/lykosapps/Neap/issues/34). No
  Linux tester yet.
- **Latest test build:** `0.6.1.4`, published 29 December 2026.

## Connection

| System | Neap connects | How sure | Next |
|---|---|---|---|
| Windows | Yes, through USB Transmitter `2262` (`700PC`, including CoAP Block2 `Inf` with TX2 and reconnect after power cycle) and read-only through `2251` (`700X`, unrecognised until added); a second `700PC` unit stayed Quiet even after closing Swarm II | Confirmed (28–30 December 2026) | Add `700X` (`2251`/`2253`) to `HeadsetModels.Stealth700Gen3`; investigate why the second `700PC` unit stayed Quiet (powered on, CrossPlay on PC transmitter, replug after Swarm II, or firmware update). |
| Linux | Not yet tried | Untried | Needs a Linux owner. |

## Features

Turtle Beach's list is the Stealth 600 Gen 3's, with a Superhuman Hearing
level and different quick controls. Keys are from the `0.6.1.1` and `0.6.1.2`
Windows captures and SP2Tools `6.163.1646.0` firmware notes.

### Audio

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Master volume, on/off | Listed | Yes | Has, test | Confirmed | Untried | Set through the system's output | `"stealth 700"` matched `Speakers (Stealth 700PC Gen 3)` (and French `Haut-parleurs`) and applied `24-bit, 96 kHz` output format in `0.6.1.2`. |
| Master volume, level | Listed | Yes | Has, test | Confirmed | Untried | `0x2A0` (`VolumeKey = 0x2A0`); `0x260` stayed at `28` | Upper wheel moved Windows Speakers (`44% → 48% → 44%`) and `UP/GSI 0x2A0` (`44 → 48 → 52 → 44`) 1-to-1 while `0x260` stayed fixed. Re-check if `700X` or `700P` captures arrive. |
| Superhuman Hearing, on/off | Listed | Yes | Has, test | Seen | Untried | `0x800` (and `0x830` for Bluetooth); `0x530` forwarded while `0x500 = 1` | Read `0x800 = 0`, `0x830 = 0`; pressing the headset button toggled both `0 → 1 → 0` live in `0.6.1.1` and `0.6.1.2`. Owner reported it worked in `0.6.1.2`. Verify physical button still toggles audibly when `0x500 = 1` (via `0x530`→`0x800` forwarding) and after quitting Neap. |
| Superhuman Hearing, type (Legacy, Footsteps, Gunshots) | Listed | Yes | Has, test | Seen | Untried | `0x810`, 0–2 | Read `0`. Owner reported all controls except chat dial worked in `0.6.1.2`; not recorded mid-change. |
| Superhuman Hearing, level | Listed | Yes | Has, test | Seen | Untried | `0x820`, 0–100 | Read `60` (firmware default wet/dry blend). Owner reported working in `0.6.1.2`; not recorded mid-change. |
| Game and chat mix | Listed | Yes, on the PC | Has, test | Seen | Untried | Done on the PC; lower dial reports `0x510` while `0x500 = 1` (`Swm`) | On-screen PC mix detected apps (`steam`, `VBANReceptor`, `XboxPcApp`, `firefox`) and played the centre cue in `0.6.1.2`. Lower dial stayed silent without `0x500`. `Swm` reading and scoped `0x500 = 1` (while `0xA20 = 2`, cleared on release) added for the next test build; read from firmware only. |
| Chat Boost | Listed | Only on the PC (`0x270` is a flag) | Not planned | — | — | `0x270` (`0x540` while `0x500 = 1`) | Mode button option `2` still toggles `0x270` while `0x500 = 0`; no headset DSP stage on PC (SP2Tools F121). Not planned. |

### Microphone

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Mute | Listed | Yes | Has, test | Confirmed | Untried | `0x600` | Boom up/down toggled `0x600` and synced Windows mic mute live in `0.6.1.2`; microphone meter opened and listened on `Microphone (Stealth 700PC Gen 3)`. |
| Sensitivity | Listed | Yes | Has, test | Seen | Untried | `0x610` | Read `100`. |
| Monitoring, on/off | Listed | Yes | Has, test | Seen | Untried | `0x620` | Read `0`; boom up sent `0x620 = 1` ~100 ms after `0x600 = 1` (`QuietsMonitoringWhileMuted = true`). |
| Monitoring, level | Listed | Yes | Has, test | Seen | Untried | `0x630` | Read `0` (`-96.0 dB` sidetone readback confirmed via `RACE 0x000A` / `Sidetone` in `0.6.1.2`). Owner reported working; not recorded mid-change. |
| Noise gate, on/off | Listed | Yes | Has, test | Seen | Untried | `0x700` | `NG` answered cleanly via `RNG` (`0x700 = 0`). Owner reported working in `0.6.1.2`; not recorded mid-change. |
| Noise gate, level | Listed | Yes | Has, test | Seen | Untried | `0x710` | Read `0` via `RNG`. Owner reported working in `0.6.1.2`; not recorded mid-change. |

### Equaliser

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Game equaliser, presets | Listed | Yes | Has, test | Seen | Untried | `0x1210` | Cycled `1` Signature Sound, `2` Bass Boost, `3` Bass & Treble Boost, `4` Vocal Boost live from Mode button in `0.6.1.2`. |
| Game equaliser, 10 bands | Listed | Yes | Has, test | Seen | Untried | `0x1220`–`0x12B0` | Flat `0`s on Signature Sound; curves matched factory presets when cycled in `0.6.1.2`. Owner reported working; not recorded mid-change. |
| Parametric game equaliser | Not listed | Yes, as on Atlas Air | Has, test | Seen | Untried | `0x000A`, `0x500B` | `0.6.1.2` logged stock `0x500B` bands (`31.5 Hz`, width `1.414`, filter `4`, band 6 `1000 Hz`), matching Atlas Air and Stealth Pro II. `HasParametricBands = true` enabled for the next test build; confirm live edits by ear. |
| Mic equaliser, presets | Listed | Yes | Has, test | Seen | Untried | `0x1310` | Read `3` (`"Clarity"`). |
| Mic equaliser, 10 bands | Listed | Yes | Has, test | Seen | Untried | `0x1320`–`0x13B0` | Read `-30, -30, -20, 0, 0, 0, 30, 40, 40, 0`. |
| Custom presets, save and delete | Listed | Yes | Has, test | Seen | Untried | `0x1600`–`0x1630` | `CEC` answered (`0x1600 = 0`, `0x1620 = 0`). |

### Controls

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Mode button | Listed | Yes | Has, test | Confirmed | Untried | `0xB20`: `0` next Game EQ preset, `1` noise gate, `2` Chat Boost | Changed from `2` (Chat Boost) to `0` (next Game EQ preset), persisted across power cycle, and cycled all four factory presets live in `0.6.1.2`. |
| Lower dial | Listed | Yes | Has, test | Fails (fix ready) | Untried | `0xA20`, 1–5; `0x500`–`0x540` (`Swm`) | Read `0xA20 = 2`. Turning it sent no events in `0.6.1.2` (including guided capture) because value `2` on PC only emits `0x510` while `0x500` (`SwarmActive`) is `1` (SP2Tools batch G). Scoped `0x500` support added for the next test build; test dial movement, no unwanted tone, and physical Superhuman Hearing button. |

### Additional settings

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Battery level | Listed | Yes | Has, test | Seen | Untried | `0x240`, `0x250` | Read `0x240 = 58` (`63`/`87` earlier), `0x250 = 0`. |
| Connection and transmitter status | Listed | Yes | Has, test | Confirmed | Untried | `0x290`, `0x230`, `0x310` | `0x290` stayed `0` while connected to the PC transmitter (`0x230 = 1`) with Bluetooth active (`0x310` signal live). `LinkStateIsSource = false`. |
| Auto shut-off (never, 5, 10, 20, 30 min) | Listed | Yes | Has, test | Seen | Untried | `0x280`, 0–4 | Read `0` (Never). Owner reported working in `0.6.1.2`; not recorded mid-change. |
| Transmitter light brightness | Listed | Yes | Has, test | Seen | Untried | `0x430` (TX1), `0x480` (TX2); read via `RTX` | Read `0x430 = 18`, `0x480 = 100` (`LightReadFromTransmitter = 0x430`). Owner reported working in `0.6.1.2`; not recorded mid-change. |
| Voice and tone prompt level | Listed | Yes | Has, test | Seen | Untried | `0xC00` (0–15), `0xC10` | Read `0xC00 = 8`, `0xC10 = 0`. Owner reported working in `0.6.1.2`; not recorded mid-change. |

### Physical controls

| Control | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Upper volume dial | Listed | — | Has, test | Confirmed | Untried | `0x2A0` | Moves Windows Speakers and `UP/GSI 0x2A0` together while `0x260` stays fixed; `RACE 0x0000` reported `wheels 44, 1, 0`. |
| Flip-to-mute microphone | Quick start guide | — | Has, test | Confirmed | Untried | `0x600`, `0x620` | Confirmed toggling mic mute and monitoring mute. |
| Bluetooth volume dial | Listed | — | Missing | Read | Untried | `0x340` (`A2DPVolume`), `0x350` (`HFPVolume`) | `0x340` read `100 → 0` across power cycle; `0x350` read `0`. |
| CrossPlay button | Listed | Unknown | Has, test | Confirmed | Untried | `Inf` `0x180`–`0x1b0`, `TX` `0x450`–`0x490` | Second transmitter (`10F5:9000` in `0.6.1.2`, `10F5:2262` in `0.6.1.1`) read cleanly via Block2 and cleared live on `UP/Inf` (`0x180`/`0x190`). |
| Bluetooth multifunction button | Listed | — | Has, test | Seen | Untried | `0x300`–`0x360` | Bluetooth RSSI `0x310` streamed `-44` to `-63` in `UP/BT` while connected via transmitter. |

### Shown by Neap, not on the Stealth 700 Gen 3

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Noise cancellation / transparency | Not listed | No | Hidden | — | — | `SAF` returns Not Found | Not offered. |
| AI noise reduction | Not listed | No | Hidden | — | — | `0x630` is mic monitoring here | Not offered. |
| Wake on motion | Not listed | No | Hidden | — | — | Not in `GSI` | Not offered. |
| Charging dock / `TX1`–`TX4` slots | Not listed | No | Hidden | — | — | `TX1`–`TX4` silent; `Ver` returns Not Found | Not offered; CrossPlay uses `Inf`/`TX` TX2 keys instead. |

## Problems

| Problem | Found in | Status | Next |
|---|---|---|---|
| `Inf` (`0x100`–`0x1b0`) times out once TX2 (`0x180`/`0x190`) is populated, dropping identity keys and breaking every second heartbeat | 0.6.1.1 | Confirmed fixed (0.6.1.2) | All 12 `Inf` keys read cleanly with `0x180 = 10F5`, `0x190 = 9000` and cleared live via `UP/Inf` with zero timeouts or dropped heartbeats. |
| Lower dial on game/chat mix (`0xA20 = 2`) emits no events on PC without `0x500` (`SwarmActive`) = `1` | 0.6.1.1 / 0.6.1.2 | Fix ready (unverified on hardware) | `Swm` read verb (`SSwm`), `0x500`–`0x540` registry entries, and `SwarmChatWheel` (scoped `0x500 = 1` when `0xA20 = 2`, cleared on release, `0x530 → 0x800` forwarding) added for the next test build. |
| Second Windows unit (`2262`) stayed `Quiet` (`163`–`186` empty 62-byte reads) even after closing Swarm II | 0.6.1.1 | Open | Ask the second owner whether the headset was powered on and switched to the PC transmitter (output was on another device), whether replugging after closing Swarm II helps, and whether firmware was updated via mobile Swarm II. |

## Next

- [x] Support CoAP Block2 follow-up reads in `HeadsetClient` so 200-byte `Inf` replies (with TX2 populated) complete cleanly and heartbeats do not drop `Inf`.
- [x] Add `HeadsetModels.Stealth700Gen3` (`2262`/`2264`, `TestBuildOnly = true`, `VolumeKey = 0x2A0`, `LinkStateIsSource = false`, `OwnKeys`, `ExtraCategories`, `MissingCategories`, `QuietsMonitoringWhileMuted = true`, `HearingOffAfterEqualiser = "SHH"`, `LightReadFromTransmitter = 0x430`, `LogsInputs = true`, `LogsParametricBands = true`), add `"stealth 700"` to `HeadsetModels.SoundNames`, and map `ModeAction.ChatBoost` for `0xB20 = 2`.
- [x] Publish test build `0.6.1.2` and verify Block2 `Inf`, `0xB20` write/persistence, sound/mic/96 kHz matching, sidetone readback, and stock `0x500B` parametric bands on Windows.
- [x] Add `Swm` (`SSwm`) read verb, `0x500`–`0x540` registry entries, `SwarmChatWheel` (scoped `0x500 = 1` while `0xA20 = 2`, cleared on release, `0x530 → 0x800` forwarding), `Feature.ChatWheel`, and `HasParametricBands = true` for the next test build.
- [x] Publish test build `0.6.1.3` with `Swm`/`0x500` chat-dial support and `HasParametricBands = true`.
- [ ] Ask the owner on issue 19 to test `0.6.1.3`: (1) lower dial moves Neap's Game and chat mix without Swarm's virtual audio device, (2) connecting produces no unwanted headset tone, (3) physical Superhuman Hearing button still toggles audibly while Neap runs, (4) quitting Neap leaves the physical Superhuman Hearing button working on its own, and (5) Parametric EQ changes sound as expected.
- [x] Add Stealth 700X Gen 3 PIDs (`2251`/`2253`) to `HeadsetModels.Stealth700Gen3`.
- [ ] Confirm Stealth 700X Gen 3 controls and writes with the owner on issue 34 once the next test build (`0.6.1.5`) is published.
- [ ] Follow up with the second Windows owner on issue 19 on why their `2262` stayed `Quiet`, and collect `700P` or Linux captures if available.

## Evidence

- 2026-12-30 — Third Windows owner (`700X`), `0.6.1.4` recording (`Neap recording 2026-12-30 10.05.41.txt`, Windows `10.0.19044`, 4 min 35 s, issue 34): confirmed Xbox edition USB Transmitter `2251` (`"Stealth 700X Gen 3"`, usage pages `000c` and `ff13`), headset `2253` at `0x110`, firmware `6.163.1646.0` on both, TX2 `10F5:9000` (`0x180`/`0x190`), `0x2A0` tracking volume (`72 → 54`, `0x260 = 62`), `0xA20 = 1` with lower dial moving `0x630` (Mic Monitoring level, `100 → 85`, reported as `ai_noise_reduction` while unrecognised), `0x600`/`0x620` boom mute toggling live, `0xB20 = 0` cycling Game EQ presets `1`–`4`, `0x800`/`0x830` SHH toggling live (`0x810` `0 → 2`, `0x820` `60 → 22`), `0x430` transmitter light `20 → 10`, `0x710` noise gate `50 → 65`, `0xC00` voice prompt level `2 → 3`, `0x2B0 = 86` / `0x2C0 = 50`, `Speakers (Stealth 700X Gen 3)` at `24-bit, 48 kHz` / mic `16-bit, 48 kHz`, clean power-cycle reconnect, and `SAF`/`3DT`/`Ver` unanswered; app log also captured a `RecordingDialogs.RunPreflight` crash (`Cannot re-show a closed window`, logged in `BACKLOG.md`).
- 2026-12-29 — Published test build `0.6.1.3` with `Swm` (`SSwm`), `0x500`–`0x540` registry entries, `SwarmChatWheel` (`0x500 = 1` only while `0xA20 = 2`, cleared on release, `0x530 → 0x800` forwarding), `Feature.ChatWheel` on Stealth 600 and 700 Gen 3, and `HasParametricBands = true` on Stealth 700 Gen 3.
- 2026-12-29 — First Windows owner, `0.6.1.2` recording (`Neap recording 2026-12-28 19.00.02.txt`, 2 min 3 s, issue 19): Block2 `Inf` read all 12 keys with TX2 `10F5:9000` and cleared live on `UP/Inf` (`0x180`/`0x190`) with no timeouts; `0xB20` persisted at `0` across power cycle and cycled all 4 factory Game EQ presets live; `0x2A0` tracked Windows Speakers (`44%–48%`), `0x600`/`0x620` boom mute and `0x800`/`0x830` SHH toggled live; stock `0x500B` bands logged (`31.5 Hz`, width `1.414`, filter `4`, band 6 `1000 Hz`); sidetone read `-96.0 dB` (`0x630 = 0`); `RACE 0x0000` returned `wheels 44, 1, 0`; sound matched `Speakers`/`Microphone (Stealth 700PC Gen 3)`, mic meter listened, `24-bit, 96 kHz` applied, on-screen mix found apps (`steam`, `VBANReceptor`, `XboxPcApp`, `firefox`); power cycle reconnected cleanly; `0xA20 = 2` emitted no events without `0x500`. Owner reported all controls worked except the chat dial.
- 2026-12-29 — Published test build `0.6.1.2` with Stealth 700PC Gen 3 (`2262`/`2264`) behind `TestBuildOnly`, `ModeAction.ChatBoost`, and CoAP Block2 multi-block reads; the first Windows owner noted on issue 19 that they actively use CrossPlay switching to a PS5.
- 2026-12-28 — Added `HeadsetModels.Stealth700Gen3` (`TestBuildOnly = true`), `ModeAction.ChatBoost` (`Mode_ChatBoost`), and CoAP Block2 multi-block reads (`CoapBlock`, `Frames.BuildBlock`, `HeadsetClient`) locally awaiting the next test build.
- 2026-12-28 — Second Windows owner, `0.6.1.1` recording (Windows `10.0.22631`, French locale, 6 s, issue 19): confirmed `2262` `"Stealth 700PC Gen 3"` (usage pages `ff13` and `000c`) and localized endpoint `Haut-parleurs (Stealth 700PC Gen 3)`; stayed `Quiet` (`163` empty 62-byte reads, `186` in an earlier `2026-11-26` log) even 4.5 min after Neap closed Swarm II.
- 2026-12-28 — First Windows owner, `0.6.1.1` recording (Windows `10.0.26300`, 3 min 8 s, issue 19): confirmed `700PC` (`2262`/`2264`, firmware `6.163.1646.0`), `0x2A0` tracking Windows volume (`0x260` fixed at `28`), all groups answering except `SAF`/`3DT`/`Ver`/`TX1`–`TX4`, `NG` via `RNG` and `TX` via `RTX` (`0x430 = 18`, `0x480 = 100`), `SHH` (`0x800`/`0x830` toggling live, `0x820 = 60`), `Prm` (`0xC00 = 8`), `0x600`/`0x620` boom mute, `0xB20 = 2` toggling `0x270` Chat Boost, `0xA20 = 2` silent without `0x500`, `0x290` staying `0` with simultaneous BT (`0x310`/`0x340`), `0x2B0`/`0x2C0` confirmed as `XboxVolume`/`GameChatMix` defaults, transient TX2 (`0x180`/`0x190` = `10F5:2262`) triggering CoAP Block2 (`91 0B 51 C8`, 200 bytes) `Inf` timeout, reconnect after power cycle, and earlier `2026-11-15` unasked report `070700055C0300802C01`.
- 2026-12-28 — First Windows owner, `0.6.0` guided capture, headset values only (issue 19): headset `2264` at `0x110`, transmitter `2262` at `0x150`, firmware `6.163.1646.0`; `0x260` `28` and `0x2A0` `24`; `0x290` `0`; `0x630` `20`; `0xA20` `2`; `0xB20` `2`; `0x2B0` `86` and `0x2C0` `50`; no `SHH`, `Prm`, `NG` or `TX` values in the paste.
