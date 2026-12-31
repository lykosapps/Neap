# Changelog

What Neap does and how that changes, in plain words, newest first. It is
the source for release notes and for the project page. [FINDINGS.md](FINDINGS.md)
holds the evidence behind each claim, and the commit history holds every
change in detail.

Each change a person could notice gets a line under **Unreleased**, in the
section it belongs to. At a release, those lines are bundled by theme
into a short summary under the version number and date, and the detail
stays in the commit history.

## Unreleased

- **Stealth Pro II Bluetooth controls.** The Bluetooth card on the **Device**
  page now shows live Bluetooth status (Off, On, Pairing…, or Connected), adds a
  switch to turn Bluetooth off and back on without dropping the 2.4 GHz link
  (Bluetooth turns back on when the headset restarts), and reveals a button to
  start or stop Bluetooth pairing while already connected with a clearer
  pairing indicator that clears automatically once a device connects or pairing
  times out
  ([#28](https://github.com/lykosapps/Neap/issues/28),
  [#29](https://github.com/lykosapps/Neap/issues/29)).
- **Stability and safety fixes.** Tightened firmware backup checks before
  restoring, stopped Auto-EQ from hanging on extreme imported frequency files,
  and fixed crash and leak paths when Linux audio services fail or close while
  the microphone meter is active.
- **Automatic audio switching.** Added an optional setting in **Settings** to
  switch your system's sound to the headset when it connects and back to your
  previous output (or a chosen one, such as PC speakers) when it switches off,
  with separate switches for calls on Windows and for the microphone. Wireless
  power-off is also detected more quickly
  ([#32](https://github.com/lykosapps/Neap/issues/32)).
- **Stealth 600 Gen 3 (test builds).** Added early support for the Stealth
  600X Gen 3 and Stealth 600PC Gen 3 in test builds, with Mode button options
  for Next equaliser preset and Noise gate on/off, lower-dial game and chat mix
  support without Swarm II's virtual audio device, the parametric equaliser,
  noise gate and transmitter light settings included in profiles, and a notice
  in regular releases pointing owners to test builds
  ([#25](https://github.com/lykosapps/Neap/issues/25),
  [#27](https://github.com/lykosapps/Neap/issues/27)).
- **Stealth 700 Gen 3 (test builds).** Added early support for the Stealth
  700PC Gen 3 and Stealth 700X Gen 3 in test builds, including volume syncing
  with Windows, Mode button options for Next equaliser preset, Noise gate
  on/off, and Chat Boost on/off, lower-dial game and chat mix support without
  Swarm II's virtual audio device, and the parametric equaliser
  ([#19](https://github.com/lykosapps/Neap/issues/19),
  [#34](https://github.com/lykosapps/Neap/issues/34)).
- **Test build version, update note, and launching newer copies.** Test builds
  now show their version number beside "Neap" in the top-left corner and note
  in **Settings** that test builds do not update automatically through Neap.
  Opening a newer version of Neap while an older copy is running in the
  background now replaces the older copy instead of bringing the older window
  back, and re-checking during guided recording setup no longer crashes
  ([#34](https://github.com/lykosapps/Neap/issues/34)).
- **Guided capture power-cycle tracking.** The final power-cycle step now shows
  when Neap sees the headset switch off and reconnect, ignores routine wireless
  signal ticks during step checks, and logs connection changes in the saved
  recording timeline.
- **Saving custom equaliser presets after deleting one.** Fixed an issue where
  Neap could refuse to save a new custom equaliser preset when a headset's
  stored preset count fell out of step after deleting an earlier preset, even
  though every preset slot answered.
- **Cleaner startup logs and recordings on wireless transmitters.** Fixed an
  issue where relayed startup checks could misread part of a reply and write
  false unreadable replies or stray characters into the log and saved
  recordings.
- **Noise gate and transmitter light settings on connect.** Fixed an issue
  where the Atlas Air and Stealth 600 Gen 3 could not read their current noise
  gate and transmitter light settings when connecting.
- **More reliable connection with a second CrossPlay transmitter.** Fixed an
  issue where headsets paired with a second CrossPlay transmitter could lose
  part of their device info and hiccup while connected.

## 0.6.1 — 2026-12-28

**Transmitter firmware edits for the Stealth Pro II.**

### Highlights

- **Transmitter firmware edits (Stealth Pro II).** The Firmware page now
  separates Headset and Transmitter edits into their own cards and adds two
  transmitter edits: keep the status ring dark while the headset is off
  ([#20](https://github.com/lykosapps/Neap/issues/20)), and change the
  pulsing red mic-mute light to steady red, steady orange, or off.

## 0.6.0 — 2026-12-27

**Battery in the notification area, profile shortcuts, Swarm II warning,
guided headset capture, and clearer unsupported-headset guidance.**

### Highlights

- **Battery in the notification area.** Choose in Settings to show the
  headset's battery as an icon or as a percentage in place of Neap's icon
  while connected, with an option to switch only at or below a chosen
  charge level. ([#14](https://github.com/lykosapps/Neap/issues/14))
- **Profile keyboard shortcuts.** Give any profile a global keyboard
  shortcut on the Profiles page to switch to it from anywhere, including
  mid-game.
- **Swarm II warning.** Neap spots when Turtle Beach Swarm II is running
  and offers a button to close it so both apps don't fight over the headset.
- **Guided headset capture.** Record an unrecognised headset step by step
  from Settings or the top banner, with pre-flight checks (Linux access,
  Swarm II and connection), a power-cycle step, Back, telemetry filtering,
  discard on cancel, skipped steps and USB product names filled into the
  GitHub form, and an optional before-and-after Swarm II comparison on
  Windows. Recordings now also probe every known setting group and include
  USB product names and Linux audio device names.
- **Unsupported-headset notices and feedback.** Every headset page now
  explains when a connected headset is read-only, gated to test builds, or
  plugged in without a Swarm II control channel, with a direct button to
  start guided capture or open test builds. Settings now separates **Help
  support another headset**, **Record a problem** and **Send feedback**,
  and shows a confirmation dialog with the filename, privacy summary,
  drag-and-drop guidance and a copy fallback if the browser can't open.

### Fixed

- Mix keyboard shortcuts stay free for other programs until a chat app is
  chosen.
- Screen readers announce the game and chat balance when the mix moves, and
  clear a shortcut's warning once the shortcut is fixed.
- Parametric equaliser edits made while the headset is disconnected are kept
  and sent once it connects, with a notice while changes are waiting.
- On headsets without a built-in measurement, such as the Atlas Air, Auto-EQ
  stays visible with an explanation, no target curve is drawn without a
  measurement, measurements stay tied to the headset they were loaded for,
  and Parametric warns when Superhuman Hearing is silencing it.
- Firmware edits keep confirmed edits ticked when another edit's state is
  unknown, list which edits go on or off before applying, separate runs that
  wrote nothing from failed rollbacks, keep Close in view at the smallest
  window, and keep a way from Controls and a note in Settings when the
  Firmware page is hidden with edits still installed.

## 0.5.1 — 2026-11-13

**A fix for the Charging Dock's spare battery.**

### Fixed

- With the dock's battery slot empty, Home no longer says the spare battery
  is charging after Neap restarts or the headset is switched on.
  ([#13](https://github.com/lykosapps/Neap/issues/13))

## 0.5.0 — 2026-11-13

**Firmware edits for the Stealth Pro II, a parametric equaliser for the
Atlas Air, and the mix on screen.**

### Highlights

- **Transparency on the Mode button, even with Neap closed.** On Windows,
  turn on Firmware edits in Settings to change the Stealth Pro II itself:
  the Mode button steps through off, transparency and noise cancellation,
  and the light stays dark while the headset is disconnected. Neap backs up
  the firmware first, checks every change, and can put it back as it was.
- **A parametric equaliser for the Atlas Air.** Place each band where you
  want it and set its width and gain, as on the Stealth Pro II.
- **The mix on screen.** On Windows, turning the chat wheel or pressing a
  mix shortcut shows the game and chat balance in a slim bar at the bottom
  of the screen. It never takes the mouse or keyboard, and stays off
  full-screen games.

### Improved

- **One order for noise cancellation:** off, transparency, cancelling, on
  the Mode button and on every screen.
- **The mix's settings are with the mix:** the bar's switch and the
  keyboard shortcuts are under Settings on Home's Game and chat card.
- **Saving over a parametric preset asks first,** as on the ten bands.

### Fixed

- Reading the equaliser through the Charging Dock no longer fails now and
  then.
- A preset that can't be saved or deleted, such as when the headset is
  unplugged, says so plainly.
- The mini panel shows only the controls you chose for it.

## 0.4.0 — 2026-10-31

**The Atlas Air, and a parametric equaliser for the Stealth Pro II.**

### Highlights

- **Atlas Air support.** Neap works with the Turtle Beach Atlas Air on
  Windows and Linux, and shows only the controls it has.
- **A true parametric equaliser.** On the Stealth Pro II, the headset's ten
  bands are no longer fixed: you choose where each one sits, how wide it is
  and how much it boosts or cuts, and the headset plays the shape as drawn.
  The old Parametric could only get close to your shape with the ten fixed
  bands, four adjustments at most. Import AutoEq and Equalizer APO filters,
  draw the headset's measured sound against a target and fit one to the
  other, save presets, and keep a shape in a profile. If another app or
  the headset changes the equaliser, Neap switches back to Bands and keeps
  your shape.
- **A mini panel you set up.** Choose its controls, including a new
  Superhuman Hearing tile and your current profile.
- **Sound in the right place.** On Windows, when sound or calls go to the
  wrong device, one button fixes it.
- **Linux updates itself,** as Windows does.
- **Pre-gain,** formerly Loudness boost, now goes lower as well as higher,
  so equaliser boosts have room.

### Fixed

- **Atlas Air:** a steadier connection, and its controls behave as in
  Swarm II.
- **Your settings are safer:** a power cut or a locked file no longer loses
  them.
- **Steadier when the headset drops:** fewer crashes, and Neap picks up
  again when it reconnects.
- **Easier with a screen reader and keyboard:** more controls are named and
  read out, and focus keeps its place.
- **A tidier look:** controls line up, switches and lists match, and high
  contrast is clearer.

## 0.3.0 — 2026-10-24

**A redesigned Neap for the Stealth Pro II.**

### Highlights

- **A redesign.** Home, Audio and a new Equaliser page are set out afresh,
  with a flatter, calmer look, a new icon and a typeface of its own that
  looks the same on Windows and Linux.
- **A mini panel by the clock.** The mix, the microphone, noise
  cancellation, spatial sound and the equaliser preset, mid-game, without
  opening the window.
- **See the mix.** On Windows, a live meter for each side shows chat
  speaking and the game's sound as you set it.
- **Louder than the headset's maximum.** A loudness boost raises the
  Stealth Pro II's own level, for when it is too quiet even at full volume.
- **An equaliser to try things on.** Drag the points or use the keyboard,
  hold Compare to hear the headset flat, and undo any change.
- **Profiles for calls.** A call app can switch to its profile only while
  it is using the microphone.
- **The microphone follows every mute:** the boom arm, the mute button, and
  the boom microphone going in or out.
- **Steadier on Linux.** Transmitters are kept from sleeping, and one that
  goes quiet is brought back.

### Added

- A mini panel for mid-game. A click on Neap's icon by the clock opens it:
  the headset's name and battery, the game and chat mix as a slim slider,
  tiles for the microphone, noise cancellation and spatial sound, and the
  equaliser preset. A press turns a tile off, or back on the way it was last
  on, and the arrow in its corner lists its choices. Spatial sound offers
  what the system has, and is left out where it has none. The panel closes
  on Escape or a click elsewhere, and "Open Neap", on it and on the icon's
  menu, opens the window. A switch in Settings turns the panel off; a click
  on the icon then opens the window.
- Live levels for the mix. On Windows, the game and chat card shows a meter
  for each side beside the dial, with the level the mix sets, so you can see
  chat speaking and the game's sound as you set the mix. The meters stop
  while the window is behind, and are left out when animation is off. When
  the chat wheel moves the dial, the dial glides to its place.
- A loudness boost on the Audio page raises the Stealth Pro II's own level,
  so everything through the dock plays louder, for when the headset is too
  quiet even at full volume. It starts at +0 dB, is saved on the headset, and
  only the Stealth Pro II shows it.
- The equaliser is easier to try things on. Points show they can be dragged:
  a resize cursor, a halo and a larger point under the pointer, and a bubble
  with the value while one is moved. The curve takes the keyboard, with Left
  and Right to choose a band and Up and Down to move it, and Shift for a
  bigger step. Compare plays the headset flat for as long as you hold it and
  puts your curve back when you let go. Undo and Redo, or Ctrl+Z and Ctrl+Y,
  step back through the edits made since the page was opened. The curve
  grows with the window and shows a dB scale, and the part of your curve the
  headset can't reach is shaded grey and named in the legend.
- An app given to a profile can switch to it only while it's using the
  microphone, rather than whenever it's open. A profile for Teams calls comes
  on as a call starts, and the default comes back when it ends.
- On its cable alone, where the headset sends nothing from its chat wheel,
  the mix says so, with what still moves it.
- With a headset whose settings Neap only reads, Home says so, rather than
  leaving its controls greyed out without a word.
- A recording lists each change Neap sends to the headset beside what the
  headset says, and says why when a change wasn't sent.
- What's new is always in Settings, beside Neap's version. With no update
  waiting, it shows what's new in the version you have, without going online.

### Changed

- A flatter, calmer look. Neutral grey grounds, with one deeper ground in
  the dark theme; cards, rows, tiles, buttons, fields and switches without
  outlines or gradients, each a gentle step of fill from what it sits on;
  smaller text, tighter rows and even spacing on every page, so more of each
  page fits on screen. Neap's ultraviolet accent marks only what is on,
  chosen or playing, so a tile that is on is a soft violet tint. High
  contrast keeps every outline, and the keyboard focus ring is as clear as
  before.
- The app's text is set in Figtree, and the name beside the mark in Outfit.
  Both are carried inside the app, so Windows and Linux show the same
  letters.
- The app icon is redrawn as a split half moon over one wave, and the icon by
  the clock is its own simpler drawing that follows a light or dark taskbar
  on Windows.
- The menu and the page each run the full height of the window, and the menu
  starts in the title bar's row, with the Neap mark and name at its top and
  the profile switcher under them. When the menu is icons only, just the mark
  and one profile icon show. The headset's status and the update bar sit at
  the top of the page.
- Home is redesigned. The headset's readings run across the top, with how it
  is connected, such as "Through the USB Transmitter". The game and chat mix
  is one shorter card, with a Keyboard shortcuts link; before any chat app is
  chosen, its dial shows faded, with the question about chat apps below it.
  Every other card works the same way: on or off is a switch at the top
  right, and the card is tinted while it is on; a choice among a few is a row
  of segments under the name, such as Off, Cancelling and Transparency for
  noise cancellation, or Off, Windows Sonic and Dolby Atmos for spatial
  sound. Superhuman Hearing gets a switch, with its sound (Legacy, Footsteps
  or Gunshots) under the name, and the equaliser card a preset choice.
- Audio holds what you hear and your microphone in two sections, with noise
  cancellation, Superhuman Hearing and spatial sound as choices you can see
  at once, a link from each section to its equaliser, and every slider
  ending at the same edge. The microphone settings live here, and Microphone
  has left the menu.
- The equalisers have a page of their own, Equaliser, with a Game and a
  Microphone tab, and Home's equaliser card opens it. Your presets sit beside
  a larger curve, with names on one line, and the test tone is folded away
  until it is wanted. Discard shows only once the curve has been edited, and
  a saved preset's delete button only on the row you point at, focus or have
  chosen. Saving or deleting a preset takes about half the time.
- On Controls, each job for the Mode button and the lower dial is a full-width
  row you can press anywhere, the chosen one tinted. The dial's first job is
  named Microphone monitoring volume.
- On Profiles, the profile in use has a soft tint and says "In use" under its
  name, following a switch from the menu or by an app starting as it
  happens, and New profile sits beside the page's title. A screen reader
  hears each profile's apps, and whether it is in use, on the button that
  changes its apps.
- Sliders are the system toolkit's own, in Neap's colours: a white thumb in
  the dark theme and a purple one in light. The value beside each slider
  shows it while dragged.
- The headset is called what its firmware calls it, the name the system and
  a phone show, such as "Stealth Pro II Xbox", rather than "My Headset".
  Where the firmware gives no name, it is called by its model, and a headset
  Neap doesn't recognise, or none at all, is simply "Headset".
- What Neap says is shorter and clearer throughout, with Noise cancellation,
  Strength, Noise reduction, Loudness boost and Microphone monitoring as
  names, and every failure says what to do next.
- When your system sends sound to a device the headset isn't listening on,
  Home's connection line says there's no sound, as the title bar does,
  rather than naming the transmitter.
- A microphone muted in Windows while the headset itself is live, as Neap's
  switch does with the boom microphone in, says "Muted on this PC", so
  nobody waits for the headset's tone or red ring.
- "Keep high-resolution audio" is gone from the Device page, for now. It
  restarted the headset's sound to turn the Charging Dock's ring purple again
  after an app used the microphone, and that only works while something is
  playing. Neap no longer restarts the sound. After a call the ring stays
  white until something plays, then turns purple by itself. Windows keeps
  sending the same format while the ring is white, and the ring is the only
  change seen.
- "Help support another headset" says it's for Turtle Beach headsets that
  work with Swarm II, as the GitHub form and the guide now do: Neap talks to a
  headset the way Swarm II does, so it can't support others.
- On a small screen, such as the Steam Deck's, text, rows, switches, sliders
  and the menu step up a size so they are easier to read and touch.
- Dialogs and the update banner share the app's spacing, a dialog's main
  button uses the accent colour, and long dialog headings wrap instead of
  being cut off.
- Start when you sign in says why when it can't be changed, as in a practice
  run.

### Fixed

- The Charging Dock's two light sliders no longer stop partway through a
  drag. The dock reports its lights back as they change, and the transmitter
  list was redrawn each time, taking the slider away from under the pointer.
- On Home, the dot beside how the headset is connected sits level with its
  words, and the headset's name and readings sit in the middle of their card.
- Profiles no longer ask you to turn the headset on when it is already on;
  they say Neap can't reach its settings.
- Switched off with only its cable plugged in, Home says the headset is
  off from the start, rather than first suggesting CrossPlay and the
  transmitters.
- On Linux, while the system keeps Neap from the headset, the title bar,
  Home, the mini panel and the notification-area icon say "No access",
  rather than "Not connected" with a hint that the headset is off.
- The connection status no longer shows the device's technical description
  when you point at it, and Home's connection line has no tooltip repeating
  what Home already says.
- The chat wheel no longer gets stuck at the middle. Turned quickly through
  the middle to its game or chat end, the mix stopped at the middle and the
  wheel then had no room left to turn it further; the mix now goes to that
  end with the wheel.
- On Linux, a transmitter that has stopped answering is restarted only once
  Neap's newer access rule is in. Under the older rule the system can put it
  straight back to sleep, so a restart before then was used up for nothing.
  The notice then says Neap's access needs updating, with an Update access
  button, rather than that Neap isn't allowed to use the headset.
- On Linux, Neap's access rule keeps Turtle Beach transmitters from being put
  to sleep to save power, which could leave one answering nothing until it
  was restarted. If an older rule is installed and a transmitter stops
  answering, Neap offers the new one with the same password prompt; a headset
  that is only switched off is no reason to ask.
- On Linux, a transmitter that answers but has no headset linked to it is no
  longer restarted. The restart switched the headset off as it came back.
- On Linux, when a transmitter stays silent after Neap has restarted it,
  Home asks you to unplug it and plug it back in. It used to say the headset
  was off or out of range, though switching it on could not help.
- Choosing which apps carry chat now opens in a dropdown over the page,
  instead of an in-card list that grew and shrank. The card keeps one height,
  so the game and chat dial and the settings below it no longer jump as you
  open or close it.
- The microphone follows the headset through every way it mutes: the boom
  arm while the boom microphone is in, the mute button while it is out, and
  the boom being plugged in or taken out while connected. A mute by the
  button mutes the PC too, and the microphone card says "Muted on the
  headset". Neap's own switch mutes the headset itself, with its tone, while
  the boom is out, and Windows while it is in. Before, Neap followed only
  the boom arm, so the PC stayed live; the switch did nothing with the boom
  in; and a mute left on the built-in microphones showed as muted after the
  boom went back in.
- Button text sits in the middle of its button; it sat a little high.
- A click anywhere along a slider moves it there. Before, only dragging the
  handle moved it.
- Links keep their size when pointed at, and show a soft fill instead of
  turning bold, which pushed the text around them.
- The line that shows the equaliser reading its presets, and a profile being
  saved, moves again. It stays still when animation is off in Windows.
- The microphone meter on the Audio page moves as soon as the page opens.
  It could stay still until you switched away and back or opened the page
  again.
- Sliders move in whole steps, so they no longer shake as they are dragged,
  and never show a number past the slider's end.
- If the headset muted the PC's microphone, by its arm or by being switched
  off, the microphone comes back on when the arm is seen down, even after
  Neap was closed or the headset was off in between. A mute you set
  yourself in Neap stays.
- When the headset gives no answer for a group of its settings, such as
  the transmitter light, the app log and recordings say so.
- A recording says "no answer" for a transmitter slot the headset didn't
  answer for, rather than calling it empty, and names each change Neap sends
  by the setting it changes.
- A screen reader now announces noise cancellation, the Mode button, the lower
  dial and Superhuman Hearing's sound as named groups of options, instead of
  leaving the group's name out.
- The volume and microphone sliders no longer jump back while they are moved.
  The headset reports each level a moment late, and a late report pulled the
  slider back, then forward again. They now leave the headset's reports alone
  for a moment after a change.
- A profile saved on one headset no longer shows as changed on another that
  lacks some of its settings, and saving over it keeps them.
- On Linux, a headset that seems to say nothing is also listened for where
  Linux keeps what the headset sends unasked. If it still says nothing, the
  log says what arrived there.
- On Linux, Neap waits for the headset's replies at the same pace as on
  Windows, rather than asking about four times as often.
- On Linux, a transmitter that stays silent is restarted once, as if it had
  been unplugged and plugged back in, with Neap listening as it comes back.
  Some transmitters answer only if something has listened since they were
  plugged in. Neap asks for permission once more where it was allowed
  before this.
- What the headset reports, under Device, can be selected and copied, and
  a Copy button puts all of it on the clipboard.
- Settings and recordings show a test build's full version, such as
  0.2.1.1, rather than the release it follows.
- When a transmitter opens but the headset gives no answer, the log and any
  recording say so and what was tried, rather than leaving "Quiet"
  unexplained, and the first ask after Neap starts waits longer, in case the
  answer is only slow.
- Neap no longer changes the settings of a headset it doesn't know, as it
  always said it wouldn't. It only reads them.
- A recording of another headset now says which functions the headset didn't
  answer about, rather than counting them as not found, and asks it again
  before giving up.
- A link in What's new sits in line with the words around it, rather than
  above them.
- A recording keeps going for well over an hour. It notes a sound level when
  it changes rather than every second, which filled it after about 37
  minutes.
- A recording made on Linux names Linux and its version, rather than calling
  it Windows, and says once rather than every second that it can't yet tell
  where sound is going.

## 0.2.1 — 2026-10-08

**A small fix.**

### Fixed

- The beep when the game and chat mix reaches the centre plays again on Windows.
  In 0.2.0 it went silent.
- The beep is no longer missed when the chat wheel is turned quickly. Turned
  through the centre at any speed, the mix now stops there for half a second
  and beeps; keep turning and it carries on.
- Turning the chat wheel on past the centre no longer sends the mix racing
  ahead of the wheel.
- On Windows, the beep is no longer lost after the headset has been quiet for
  a few seconds. It plays at once while anything else is playing, and a third
  of a second late after a quiet spell.
- What's new wraps its text, so no line is cut off at the edge, and leaves
  out the install steps, which are for someone downloading Neap by hand.

## 0.2.0 — 2026-10-08

**Neap now runs on Linux, and updates itself.**

### Highlights

- **Linux.** The same app, with the same pages, colours and words, on Windows
  and on Linux. Used with the real headset on a Steam Deck in desktop mode;
  other desktops have been run only against a pretend headset.
- **Help bring Neap to your headset.** Own another Turtle Beach headset? The
  Stealth 600 Gen 3, 700 Gen 3, 500 and Atlas Air share the Stealth Pro II's
  platform, and support for them can start from a ten-minute recording made in
  Neap. No technical knowledge needed.
  [Here's how](https://github.com/lykosapps/Neap/blob/main/docs/MAPPING.md).
- **Updates itself on Windows.** A banner tells you when a newer version is
  out, and one button installs it and keeps your settings.

### Updating

- **From 0.1.0:** quit Neap from its icon by the clock, then unzip this
  version over your Neap folder. Your settings and profiles are kept.
- **From 0.2.0 on, Windows:** choose **Update and restart** in the banner or in
  Settings.
- **From 0.2.0 on, Linux:** Neap opens the download page; download the new
  file in place of the old one.

### New on Linux

- **One file.** An AppImage: make it runnable, and run it. It works on any
  64-bit distribution with PulseAudio or PipeWire, and each release has a
  `.sha256` to check it with.
- **Allow the headset once.** If Linux keeps the headset from Neap, every page
  says so and **Allow access** asks for your password once.
- **Keyboard shortcuts for the mix** and **Start when you sign in**, the same
  as Windows. Shortcuts work in X programs, which is most games.
- **Not yet:** Gaming Mode on the Steam Deck (use desktop mode), spatial
  sound, and the audio format.

### Help support another headset

- **Record it in Neap.** In Settings, under Problems and other headsets,
  choose Start next to Record headset activity, then work through the steps
  the ? button lists.
- **See what Neap found,** before you send it: what it recognised on your
  headset, what it didn't, and what changed while you recorded.
- **Send it from Neap.** Report on GitHub opens a form with the details filled
  in and the recording ready to drag in. You'll need a free GitHub account.

### Updates

- **Neap updates itself** on Windows. A banner says a newer version is out,
  with **What's new** to read the notes in Neap, **Update and restart**, and
  **Not now** to put it off for a day or skip that version. On Linux it
  opens the download page.
- **If the new version doesn't open,** Neap says so and offers the download
  again, instead of leaving you with no Neap and no word why.
- **Only a version check.** Neap asks GitHub once a day for the latest
  release and sends nothing from your PC or your headset. Turn it off in
  Settings to keep Neap offline.

### Profiles and Settings

- **Profiles have their own page.** Save the headset's settings under a name,
  choose which apps bring a profile on, and pick the default. Switching is
  still in the bar at the top of every window.
- **Settings is tidier.** Neap's version and whether it is up to date come
  first, then Start when you sign in, then Problems and other headsets, which
  was called Diagnostics.

### Fixed

- **Choosing Off for noise control stays off** when the Mode button is set to
  cycle through all three modes.

## 0.1.0 — 2026-10-04, the first release

A Windows app for the Turtle Beach Stealth Pro II, in place of Swarm II.
No driver, no Turtle Beach software, no admin rights.

### Game and chat mix

- **Nothing to install.** Pick the apps that carry chat, such as Discord
  or Teams, and Neap turns them against everything else. No virtual audio
  cable, driver or reboot.
- **Works on the Xbox edition.** Swarm II's mix relies on the Waves driver
  and isn't officially supported there.
- **Three ways to move it:** the headset's chat wheel, the dial on Home, or
  keyboard shortcuts that work inside games.
- **More than one chat app at once.**

### Noise control

- **Transparency.** Choose noise cancellation, transparency or off.
  Transparency is noise cancellation at zero, which lets the room in.
- **The Mode button steps through all three** while Neap is running.

### Sound

- **Parametric equaliser** for game audio: up to four adjustments, fitted
  to the headset's ten bands, with a plot of what you'll actually hear.
- **Test tone.** Find a frequency that stands out, then cut or boost it on
  the spot.
- **Presets stored on the headset**, so they also appear in the phone app.
  Start one from flat, or duplicate one.
- **Spatial sound:** Windows Sonic, or Dolby Atmos where it's installed.
- **High-resolution audio, kept.** The Charging Dock drops out of high
  resolution whenever an app uses the microphone. Neap puts it back
  afterwards, waiting until a full-screen game has closed.

### Every day

- **Profiles** save your whole setup under a name, and can switch on by
  themselves when a game starts.
- **Clear status.** Connected, no sound, switched off or out of range, each
  with what still works and the one thing to do.
- **Catches the wrong device.** When Windows sends sound or the microphone
  somewhere the headset isn't listening, Neap names the right one.
- **The spare battery's charge** while the headset is on the Charging Dock.
- **Settings Swarm II's desktop app doesn't have:** wake on motion and voice
  prompt volume.
- **Every other setting** the headset has: microphone, noise gate,
  Superhuman Hearing, buttons and dial, lighting, power and audio format.
- **A microphone meter** that shows what other people hear.
- **Microphone mute follows the boom arm**, and mutes in Windows at once.
- **Runs from the notification area**, with the battery on the tray icon,
  and can start with Windows.
- **Works from the keyboard and with screen readers**, in light, dark and
  high contrast themes.

### Not included

- **Firmware updates and pairing.** Keep Swarm II for these, but don't run
  both at once.
- **Other Turtle Beach headsets**, for now. Tested on the Xbox edition; the
  PlayStation edition should work but hasn't been tried.
- **Calls in a web browser** can't join the mix, because the browser also
  carries game sound.
- **A parametric microphone equaliser.** The microphone keeps its ten bands.
- **Not possible on this headset:** changing what the lights do, remapping
  the Bluetooth button, or hiding Windows' volume pop-up.
