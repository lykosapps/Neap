# Decisions

## Contents

- [2026-12-30 — Automatic audio switching instead of hiding Windows audio devices](#2026-12-30-automatic-audio-switching-instead-of-hiding-windows-audio-devices)
- [2026-12-27 — New headsets start in test builds](#2026-12-27-new-headsets-start-in-test-builds)
- [2026-12-27 — Guided headset capture, Swarm II diffs, and in-app feedback](#2026-12-27-guided-headset-capture-swarm-ii-diffs-and-in-app-feedback)
- [2026-12-27 — Warn when Swarm II is running and offer to close it](#2026-12-27-warn-when-swarm-ii-is-running-and-offer-to-close-it)
- [2026-12-27 — Global keyboard shortcuts for profiles](#2026-12-27-global-keyboard-shortcuts-for-profiles)
- [2026-12-27 — Headset battery in the notification area](#2026-12-27-headset-battery-in-the-notification-area)
- [2026-11-12 — Transparency on the Mode button is one feature with two ways to it](#2026-11-12-transparency-on-the-mode-button-is-one-feature-with-two-ways-to-it)
- [2026-11-12 — Which firmware runs the Mode button is read, not asked](#2026-11-12-which-firmware-runs-the-mode-button-is-read-not-asked)
- [2026-11-06 — Firmware edits ship in 0.5.0, on Windows, for the Stealth Pro II](#2026-11-06-firmware-edits-ship-in-050-on-windows-for-the-stealth-pro-ii)
- [2026-11-06 — Parametric is on for the Atlas Air in 0.5.0](#2026-11-06-parametric-is-on-for-the-atlas-air-in-050)
- [2026-11-05 — The mix's settings live on its card](#2026-11-05-the-mix's-settings-live-on-its-card)
- [2026-11-05 — The mix shows on screen as the wheel or the keys move it](#2026-11-05-the-mix-shows-on-screen-as-the-wheel-or-the-keys-move-it)
- [2026-10-31 — A release's changelog is a short summary by theme](#2026-10-31-a-release's-changelog-is-a-short-summary-by-theme)
- [2026-10-31 — The Linux AppImage updates itself](#2026-10-31-the-linux-appimage-updates-itself)
- [2026-10-31 — Parametric is on for the Stealth Pro II in 0.4.0](#2026-10-31-parametric-is-on-for-the-stealth-pro-ii-in-040)
- [2026-10-31 — The Atlas Air ships with every function](#2026-10-31-the-atlas-air-ships-with-every-function)
- [2026-10-31 — The routing warning sets Windows' defaults when pressed](#2026-10-31-the-routing-warning-sets-windows'-defaults-when-pressed)

Older decisions (0.1.0 to 0.3.0, 2026-09-23 through 2026-10-30) are in [docs/archive/DECISIONS-0.1-0.3.md](docs/archive/DECISIONS-0.1-0.3.md).

## 2026-12-30 — Automatic audio switching instead of hiding Windows audio devices

- **Options:** hide/disable the transmitter's Windows audio endpoints via
  `IPolicyConfig.SetEndpointVisibility` when the headset powers off (issue
  #32's literal suggestion); build opt-in default-device switching directly in
  Neap on Windows (`IPolicyConfig.SetDefaultEndpoint`) and Linux (`libpulse`);
  or leave routing manual-only.
- **Chosen:** opt-in automatic default-device switching in Settings
  (`AudioAutoSwitch`, `AudioAutoSwitchService`), off by default, returning to
  the previous output or a pinned fallback when the headset switches off, with
  separate toggles for calls (on by default on Windows) and microphone (off by
  default). Wireless power-off detection also polls the transmitter's direct
  link inquiry (`RACE 0x9931`) every 2 seconds with `GSI` confirmation and
  heartbeat fallback.
- **Why:** disabling an endpoint persists machine-wide across reboots, so a
  crash, uninstall, or stuck-off read can leave the headset hidden in Windows
  until manually re-enabled; it also lets Windows pick an arbitrary fallback
  (such as a monitor) and hides the USB-C audio device that `LinkTracker`
  needs to tell powered-on from charging-while-off. Default switching avoids
  all of those downsides, works identically on Windows and Linux without admin
  rights, and never fights manual output changes while the headset stays on.
- **Revisit if:** owners confirm they specifically rely on a third-party audio
  switcher or apps pinned to a non-default device that require real endpoint
  removal events.

## 2026-12-27 — New headsets start in test builds

- **Options:** recognise new headsets in public releases as read-only only;
  enable them directly in public releases; gate new models behind
  `TestBuildOnly` so they activate only in four-number test builds and
  pretend runs.
- **Chosen:** `TestBuildOnly` gating (`HeadsetModels.Active`,
  `HeadsetModels.IsTestBuild`), with a release-build banner pointing owners
  to test builds when a gated model connects.
- **Why:** testers can verify reads and writes on real hardware without
  exposing half-verified controls to everyone on a public release.
- **Revisit if:** a headset's reads and writes are confirmed on Windows and
  Linux, in which case `TestBuildOnly` comes off.

## 2026-12-27 — Guided headset capture, Swarm II diffs, and in-app feedback

- **Options:** keep only the manual Start/Stop recording flow and GitHub
  link; build guided capture with Swarm II before-and-after diffs, surface
  unsupported-headset banners across all headset pages, and add a dedicated
  Send feedback entry in Settings.
- **Chosen:** guided capture (`CaptureGuide`, `RecordingDialogs.RunGuided`)
  with pre-flight checks, a power-cycle step, telemetry noise filtering, Back
  and Discard on Cancel, optional Swarm II before/after comparison on Windows,
  priority-ordered banners (`HeadsetNoticeLook`), and a three-card section in
  Settings (`Help support another headset`, `Record a problem`, `Send
  feedback`).
- **Why:** manual "count slowly to five" recordings and USBPcap captures
  added friction for non-technical owners, and unsupported-headset users had
  no clear next step on Home or other pages.
- **Revisit if:** a headset's key layout proves too dynamic for snapshot
  diffs alone.

## 2026-12-27 — Warn when Swarm II is running and offer to close it

- **Options:** mention Swarm II only in the README; warn when Swarm II runs
  and offer a button to close it (`SwarmService`).
- **Chosen:** check every 10 seconds on Windows, show a warning banner on
  headset pages (and inside guided capture pre-flight), and offer **Close
  Swarm II**, falling back to manual instructions if it won't exit.
- **Why:** Swarm II fights Neap for the same HID channel, producing empty or
  contradictory readings that look like Neap bugs.
- **Revisit if:** Swarm II changes its process names.

## 2026-12-27 — Global keyboard shortcuts for profiles

- **Options:** switch profiles only from the menu and automatic app rules;
  allow optional global shortcuts per profile.
- **Chosen:** store an optional `Shortcut` on each profile (`ProfileHotkey`),
  registered through the same OS hotkey seam as the mix shortcuts, with
  conflict warnings and clean release on delete.
- **Why:** lets players jump between setups mid-game without alt-tabbing.
- **Revisit if:** Wayland desktops gain a standard global-shortcut portal
  worth supporting directly.

## 2026-12-27 — Headset battery in the notification area

- **Options:** keep Neap's static tray mark only; let people choose the tray
  icon style (`Default`, `Battery`, `Percentage`) with an optional low-charge
  threshold.
- **Chosen:** `TrayBattery` settings in Settings, defaulting to Neap's mark
  and switching to a battery icon or percentage while connected (optionally
  only at or below a chosen threshold).
- **Why:** requested in issue #14 so charge is readable at a glance without
  opening Neap or the mini panel.
- **Revisit if:** a desktop environment clips percentage text at small tray
  sizes.

## 2026-11-12 — Transparency on the Mode button is one feature with two ways to it

- **Options:** keep Neap's own cycle on Controls and the firmware's on the
  Firmware page, with nothing joining them; show both on the Mode button's
  card.
- **Chosen:** both on the card, the owner's call. Neap's cycle is a job to
  choose, and says it needs Neap running. Under the jobs a row names the
  firmware's cycle, says whether it is on the headset and opens the Firmware
  page; it is not a job, as putting it on takes a cable and a write. The row
  shows where the Firmware page has been asked for in Settings, or the edit
  is already on the headset.
- **One order.** Both ways step off, transparency, cancelling, the
  firmware's order, the owner's call, so the modes sit in the same order on
  every screen whichever way is in use and the two ways share one name.
  Neap's cycle ran off, cancelling, transparency before. It now goes to
  transparency from off by turning the level down after the headset has
  turned noise cancellation on, so that press passes through noise
  cancellation for a moment, as the press to noise cancellation passes
  through off; the level is not left at zero while off to avoid it, as the
  button would then turn transparency on and off with Neap closed.
- **Only one runs.** With the edit on, Neap's cycle is turned off and cannot
  be turned on, by a profile either, so a press never steps twice. Taking
  the edit off leaves the button at noise cancellation on and off: the cycle
  chosen before the edit is not brought back, which could be weeks old. A
  profile that asks for Neap's cycle keeps asking, and does not read as
  edited while the headset runs its own.
- **Read everywhere.** The flash is read on Linux too, where edits are not
  written, since a headset edited on Windows runs its cycle on every PC.
- **Why:** to a person it is one thing, three steps on the button, and the
  two ways differ in what they need and where they work. Without the row,
  nothing on Controls said the firmware way existed or why Neap's had gone.
- **Not yet:** the edit as first written did not tell Neap the level, so the
  modes shown were wrong after a press. The edit now sends it, seen on the
  owner's headset the same day (headset tracker). The firmware's cycle
  still comes back at full strength (BACKLOG.md).

## 2026-11-12 — Which firmware runs the Mode button is read, not asked

- **Options:** keep the Stock or Edited choice on Controls; read the noise
  cycle edit from the headset's flash and keep the choice as a fallback;
  read it and drop the choice.
- **Chosen:** read it and drop the choice. Each time the headset connects
  Neap reads the flash where the edit changes it, and noise cancellation's
  modes and the Mode button's jobs follow what is there. What the flash last
  said is kept for when it cannot be read: the headset off, or a write under
  way.
- **Why:** the owner's headset had the edit installed, shown as Installed on
  the Firmware page, while Controls still said Stock, so the modes were in
  the wrong order and the app's own cycle was still offered. Neap has read
  the edits from the flash since 2 November, which the choice was made
  before.
- **Changes:** the Mode button's firmware choice in "Firmware edits ship in
  0.5.0" (6 November).
- **Revisit if:** a headset is found whose flash cannot be read through its
  transmitter.

## 2026-11-06 — Firmware edits ship in 0.5.0, on Windows, for the Stealth Pro II

- **Options:** keep them out until checks 42 to 44 pass; ship them on
  Windows and Linux; ship them on Windows only, with Linux in a test build.
- **Chosen:** Windows only, the owner's call. `FirmwareEdit.Released` is on
  for Windows, and the page, its switch in Settings and the Mode button's
  firmware choice show only once a Stealth Pro II has connected
  (`FirmwareEdit.Offered`). Linux testers get the page in test build
  0.5.0.1.
- **Why:** Neap's own writer has written and restored the owner's headset
  on Windows (checks 37 to 41), which is what the hold of 22 October waited
  for. It has never run on Linux. The edits are made for the Stealth Pro
  II's firmware alone, so another headset has nothing to apply.
- **Not yet tried on the headset:** unplugging part way (check 42), a
  Swarm II recovery (43), Linux (44), and the run over the whole window,
  the backups list and Restore from file, which have run only against the
  pretend headset.
- **Changes:** "Firmware edits wait for a later release" (22 October).
- **Revisit if** a write on a user's headset goes wrong, or check 44 passes:
  turn it on for Linux.

## 2026-11-06 — Parametric is on for the Atlas Air in 0.5.0

- **Options:** keep it in test builds only; turn it on for everyone.
- **Chosen:** on for everyone, the owner's call; the Atlas Air has
  `HasParametricBands`.
- **Why:** both testers heard a band change in test build 0.4.0.1 (GitHub
  issue 1), which is what the decision of 31 October waited for. One hears
  crackling while a band is dragged, as the headset swaps filters with no
  fade between them.
- **Changes:** "Parametric is on for the Stealth Pro II in 0.4.0"
  (31 October), for the Atlas Air.
- **Revisit if** a tester reports a shape that does not play as drawn.

## 2026-11-05 — The mix's settings live on its card

- **Options:** keep the keyboard shortcuts and the overlay's switch on the
  Controls page, under one heading, with Home's mix card linking there; or a
  settings button on the mix card itself, opening a flyout with both.
- **Chosen:** the settings button and its flyout, the owner's call. The
  Controls page is left to the headset's own buttons and dials.
- **Why:** both settings are about the mix, and people look for them on the
  mix, not on a page about the headset's buttons; the card already linked
  away to them. A flyout keeps Home for changing things, with the setup one
  press away beside what it sets up.
- **Revisit if:** the mix gains enough settings that a flyout gets long.

## 2026-11-05 — The mix shows on screen as the wheel or the keys move it

- **Options:** no overlay; an overlay by the notification area, where the
  mini panel opens; an overlay at the foot of the screen; off or on by
  default.
- **Chosen:** one slim row, a game pad icon, the track and a chat bubble,
  no bigger than the system's own volume flyout (the owner's call), at the foot of the screen,
  centred and raised clear of where Windows 11 draws that flyout, for a
  second and a half after the last move. Only for the chat wheel and the keys, and never while a Neap
  window is in front, where the dial already shows it. Never over an
  exclusive full-screen game or a presentation; over a game in a borderless
  window it shows without taking the keyboard or a click. On by default,
  with a switch on the Controls page. Windows only for now.
- **Why:** a mix moved mid-game gave nothing to see. The owner asked that it
  never get in the way of the system's volume flyout or of a full-screen
  game: a window put over an exclusive full-screen game can knock the game
  out of full screen, so there it stays away.
- **Revisit if:** people want it over exclusive full-screen games, on
  another screen than the main one, or on Linux.

## 2026-10-31 — A release's changelog is a short summary by theme

- **Options:** keep every line under the version, with Highlights first, as
  0.3.0 did; a short summary by theme only.
- **Chosen:** the short summary, the owner's call. Lines still go under
  Unreleased as changes are made, and are bundled at the release.
- **Why:** the release page and the app's notes are read by people deciding
  whether to update; three hundred lines hid what mattered. The commit
  history keeps every change in detail.
- **Revisit if:** testers or users need the detail to tell whether a
  particular bug is fixed.

## 2026-10-31 — The Linux AppImage updates itself

- **Options:** keep opening the release page; a delta update tool for
  AppImages (AppImageUpdate); download the whole new AppImage and rename it
  over the running one, as Windows unzips over its folder.
- **Chosen:** the whole AppImage, renamed over the old one under the same
  name, after its SHA-256 matches the one published in the same release.
  Only a copy run from its AppImage does this; any other Linux copy still
  opens the release page.
- **Why:** an AppImage is one file, so a rename puts it in place whole or not
  at all, and the running copy keeps reading the image it started from, so
  the crash that ruled updates out on 7 October does not arise. The delta
  tool would need another program fetched and run, and a file more on every
  release, to save part of one download. The same path keeps the sign-in
  entry working. Proven against the real 0.3.0 release in a Linux virtual
  machine (read, hash, swap, and the new file runs); a release-to-release
  update in the app is proven only once two releases have it.
- **Revisit if:** an update leaves a copy that does not start, or a desktop
  shows the old version's name for the file and people are confused by it.

## 2026-10-31 — Parametric is on for the Stealth Pro II in 0.4.0

- **Options:** keep it held back until its headset checks are done; turn it
  on now, with the checks still to pass before the tag.
- **Chosen:** on now, the owner's call. `FirmwareEdit.ParametricReleased` is
  on, so the Stealth Pro II's Equaliser page offers it; a headset without
  live bands does not. The Atlas Air gets it in a test build only, after its
  firmware was read to have the same controls, until a tester has heard it.
- **Why:** SP2Tools proved the live bands audible on the owner's headset,
  wired and through the dock, and Neap read and wrote the stored record
  there. What is left is checks of Neap's own flows on the headset.
- **Revisit if** a headset check fails: turn it off again before the tag.

## 2026-10-31 — The Atlas Air ships with every function

- **Options:** ship only what its testers confirmed, as the rule of
  8 October says, which hides both equalisers, auto shut-off, mute and
  custom presets, and everything on Linux; ask the testers for one more
  round first; or ship every function Neap has for it.
- **Chosen:** every function, the owner's call. Neap knows the Atlas Air in
  every build; `HeadsetModels.AtlasAirReleased` is gone.
- **Why:** both connection fixes are confirmed, on Windows (17 minutes) and
  Linux (10 minutes, and every start with the PC in a day's USB trace). The
  functions not yet confirmed by a tester are seen in recordings to take
  their values, and use the Stealth Pro II's encoding. Hiding the equaliser
  would take away what people use the app for.
- **This sets aside, for the Atlas Air only,** the decision of 8 October that
  a release carries only what a tester confirmed.
- **Revisit if** a tester reports a function doing nothing or the wrong
  thing: hide it in Core until it is fixed.

## 2026-10-31 — The routing warning sets Windows' defaults when pressed

- **Options:** keep opening Windows' Sound settings and leave the change to
  the person; open the old Sound panel, where the device for calls can be
  chosen; or make the change from the warning.
- **Chosen:** on Windows, the warning's button, "Choose for me", makes
  each device it names the default for what it names it for: sound, the
  microphone, or calls. If Windows refuses one, Neap logs it and opens
  Sound settings as before. Linux keeps opening its sound settings.
- **Why:** seen on the headset on 31 October: with the USB-C cable in,
  the warning said to choose the cable for calls, but Windows 11's Settings
  app has no way to choose the device for calls, so the warning could not be
  acted on from where it sent the person. Neap already set the default
  device through the same Windows interface for the audio format. The
  earlier stance, that changing the default is too unreliable to do on
  anyone's behalf, came with the move from the first app and had no case
  behind it; the button acts only when pressed, and falls back if refused.

---

Older decisions: [docs/archive/DECISIONS-0.1-0.3.md](docs/archive/DECISIONS-0.1-0.3.md).
