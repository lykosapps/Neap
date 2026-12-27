<img src="docs/neap.png" alt="" width="96" align="right">

# Neap

Desktop app for controlling Turtle Beach Swarm II headsets on Windows and Linux
without installing Swarm II or the Waves driver. No account, no telemetry,
GPL-3.0.

[![Latest release](https://img.shields.io/github/v/release/lykosapps/Neap?label=release)](https://github.com/lykosapps/Neap/releases/latest)
[![Licence: GPL-3.0](https://img.shields.io/badge/licence-GPL--3.0-blue)](LICENSE)
![Windows and Linux](https://img.shields.io/badge/platform-Windows%20%7C%20Linux-lightgrey)

[Download the latest release](https://github.com/lykosapps/Neap/releases/latest)
(Windows 10 2004+ 64-bit, Linux x86_64 with PulseAudio or PipeWire) ·
[Changelog](CHANGELOG.md)

![Parametric equaliser in Neap](docs/screenshots/parametric.png)

## Supported headsets

| Headset | Windows | Linux | Notes |
| --- | --- | --- | --- |
| Stealth Pro II (Xbox & PlayStation) | Supported | Supported | Includes Charging Dock spare battery and optional Windows firmware edits for the Mode button and idle LED |
| Atlas Air | Supported | Supported | Tested with community owners; noise gate and lights are write-only until readback is confirmed |

Only features your headset actually has are shown. Full per-feature breakdown:
[docs/headsets](docs/headsets) and [docs/SUPPORT-MATRIX.md](docs/SUPPORT-MATRIX.md).

Have another Turtle Beach headset that works with Swarm II? Open **Settings →
Help support another headset → Start guided capture** in Neap to record a short
hardware profile — see [docs/MAPPING.md](docs/MAPPING.md).

## What it does

- **Parametric and 10-band equalisers** — move all 10 bands freely across six
  filter shapes (bell, shelves, cuts, notch), import AutoEq / Equalizer APO
  filters, run Auto-EQ against the built-in Stealth Pro II measurement (or load
  your own), and check peaks with a test tone and A/B Compare.
- **Driverless game/chat mix** — pick your chat apps (Discord, Teams, etc.) and
  balance them against everything else using the chat wheel, Home dial, or
  global shortcuts. Works on the Xbox edition too, with a brief on-screen level
  bar on Windows.
- **Automatic profiles** — save full headset setups, assign games or call apps
  (switches only while a call app uses the mic), or bind global shortcuts.
- **Full hardware control & daily conveniences** — noise cancellation and
  transparency, Superhuman Hearing, mic monitoring, noise gate, lights, power
  settings, tray battery icon/percentage, a configurable mini panel, wrong
  audio-device warnings, Swarm II conflict detection, and checksum-verified
  self-updates.

![Home screen with game and chat mix and quick controls](docs/screenshots/mix.png)
![Profiles page](docs/screenshots/profiles.png)
![Notification area mini panel](docs/screenshots/mini.png)

## Install

### Windows
1. Download and unzip `Neap-<version>-win-x64.zip` from
   [Releases](https://github.com/lykosapps/Neap/releases/latest) and run `Neap.exe`
   (unsigned, so SmartScreen asks you to choose **More info → Run anyway** once).
2. Quit Swarm II and disable its autostart (or uninstall it along with
   **Turtle Beach Audio Driver**). If Swarm II is running, Neap warns you and
   offers a **Close Swarm II** button.
3. Updates run in-app via **Update and restart**. To remove Neap, delete its
   folder and `%LOCALAPPDATA%\Neap`.

### Linux
1. Download `Neap-<version>-x86_64.AppImage`, mark it executable (`chmod +x`),
   and run it (requires `libfuse2`).
2. If Neap can't open the headset, click **Allow access** to install
   `/etc/udev/rules.d/70-neap.rules` once.
3. Updates run in-app for the AppImage. To remove Neap, delete the AppImage,
   `~/.local/share/Neap`, and the udev rule if installed.

Linux notes: Steam Deck works in Desktop Mode (not Gaming Mode); Windows-only
features (spatial sound, audio format picker, on-screen mix bar, firmware
edits) are omitted; Wayland global shortcuts work only while an X11 window is
focused.

## Privacy, feedback & development

Neap stores settings locally and makes one optional network call (daily GitHub
release check, off in Settings). Report bugs or request features from
**Settings → Problems, feedback and other headsets** or on
[GitHub Issues](https://github.com/lykosapps/Neap/issues). Security issues:
[SECURITY.md](SECURITY.md).

Developer docs: [CONTRIBUTING.md](CONTRIBUTING.md) ·
[ARCHITECTURE.md](ARCHITECTURE.md) · [FINDINGS.md](FINDINGS.md) ·
[BACKLOG.md](BACKLOG.md).

Written with AI assistance. Licensed under [GPL-3.0-or-later](LICENSE)
([third-party notices](THIRD-PARTY-NOTICES.txt)). Not affiliated with or
endorsed by Turtle Beach.
