# Atlas Air

Supported from 0.4.0 with every function Neap has for it (DECISIONS.md,
31 October 2026), and Parametric from 0.5.0 (DECISIONS.md, 6 November 2026).
It connects and stays connected on Windows and Linux; on Linux, Neap started
by hand some time after it last read the transmitter needs the transmitter
plugged in again once, which Home asks for. SP2Tools has read the headset's
firmware for every open question (F114 to F126).

- **Hardware:** USB Transmitter `225E`; the headset reports itself as `2260`;
  firmware 6.163.1646.0. No dock.
- **Turtle Beach's feature list:**
  [Atlas Air – Swarm II App (Desktop Version)](https://support.turtlebeach.com/s/?language=en_US&co=en_US#/331/Atlas-Air/1/PC/article/a32UR0000025kijYAA),
  updated 20 March 2026.
- **Testers:** one on Windows, one on Linux (CachyOS), on
  [issue 1](https://github.com/lykosapps/Neap/issues/1) (closed 28 December 2026).
- **Latest test build:** `0.6.1.1`, published 28 December 2026 (`RNG`/`RTX`
  noise gate and transmitter light readback fix; earlier `0.4.0.1` Parametric
  test build was superseded by 0.5.0).
- **SP2Tools:** the questions and answers are in its
  `knowledge/iceman-neap-asks.md`, the findings in
  `side-session-notes/iceman-re/`. All are read from the firmware; none has
  been tried on an Atlas Air.

## Connection

| System | Neap connects | How sure | Next |
|---|---|---|---|
| Windows | Yes, through the USB Transmitter, and stays connected | Confirmed: 0.2.1.8 ran 17 minutes with no drop (22 October) | — |
| Linux | Yes, and stays connected. When Neap starts with the PC it connects at once; started by hand some time later, it needs the transmitter unplugged and plugged back in once, which Home asks for | Confirmed: 0.2.1.9 stayed connected 10 minutes (24 October); every start with the PC in a day's USB trace answered at once (30 October) | See Problems: the transmitter stops answering. |

## Features

### Audio

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Master volume, on/off | Listed | Yes | Has | Seen | Blocked | Set through the system's output | `0x2A0` has no off flag of its own; a 0 there is the PC's mute echoed (F120, Read). |
| Master volume, level | Listed | Yes | Has | Confirmed | Blocked | Set through the system's output; shown from `0x260` | `0x260` is the wheel, in steps of 6, and the PC's level comes back after it, so a big turn can shake the slider (F120). Rare; left. |
| Superhuman Hearing, on/off | Listed | Yes | Has | Confirmed | Blocked | `0x800` | Heard to work. A change to the equaliser turns it off without saying so (F122); 0.2.1.7 reads it again after every equaliser write. Off after every power cycle. |
| Superhuman Hearing, type (Legacy, Footsteps, Gunshots) | Listed | Yes | Has | Confirmed | Blocked | `0x810`, 0–2 | — |
| Superhuman Hearing, level | Listed | Yes | Has | Confirmed | Blocked | `0x820`, 0–100 | A blend: 0 is unprocessed, 100 all processed (F122, Read). |
| Loudness boost | Not listed | Possibly, by the Stealth Pro II's command (F114, Read) | Hidden | Fails | Blocked | RACE `0x000A`, as on the Stealth Pro II | In 0.2.1.7 Neap set levels from −12 to +6 dB, and the tester heard no difference. Hidden from the next build. |
| Game and chat mix | Listed | Yes | Has | Confirmed | Blocked | Done on the PC | The headset mixes only for an Xbox (F121, Read). Saved in profiles. |
| Chat Boost | Listed | Only on the PC: the headset keeps a flag with no sound stage behind it (F121, Read) | Not planned | — | — | `0x270`, a flag | Not planned. |
| Waves 3D (Games, Music, Movies) | Listed | Only with Neap's own sound processing | Not planned | Read | — | Done on the PC by Turtle Beach's Waves software | Not planned unless Neap does its own sound processing. |
| High Bandwidth Audio | Listed | Yes, through the PC's sound format | Has | Seen | Missing | The PC's sound format: the transmitter offers 48 and 96 kHz | Ask the tester to try 96 kHz. |

### Microphone

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Microphone mute | Listed | Yes | Has | Seen | Blocked | Done on the PC. The headset's own is `0x600`, refused while the boom's switch is low (F120, Read) | No key reports the boom, and which position the switch is low in is not known. 0.2.1.7 also turns monitoring down while Neap has the microphone muted, as the headset's own mute does, and logs the headset's record of its inputs, which shows each contact of the mute switch move (answered on a Stealth Pro II, Seen; the Atlas Air's bits from SP2Tools F126, Read). Ask the tester to flip the boom up and down once while recording. |
| Sensitivity | Listed | Yes | Has | Confirmed | Blocked | Done on the PC; the transmitter copies the PC's level into `0x610` (F120, Read) | The tester says it works (0.2.1.5). |
| Monitoring, on/off | Listed | Yes, at `0x620` (F120, Read) | Hidden | Untried | Blocked | `0x620`, 1 off, 0 on | The level at 0 is off, so no switch is offered. |
| Monitoring, level | Listed | Yes | Has | Seen | Blocked | `0x630`, 0–100: −30 dB to 0 dB, 0 off, 20 as shipped (F120, Read) | Every level read back as the gain F120 gives, 100 as 0 dB, the most the headset's own key allows (Seen, 22 October). The tester hears a difference between 0% and 100%, but not his own voice clearly. Ask whether Swarm II at 100% is any louder; see Problems. |
| Noise gate, on/off | Listed | Yes | Has | Confirmed | Blocked | `0x700` | Previously refused at connect (`70 00`) because Neap sent `SNG` instead of `RNG` (CoAP Uri-Path length 2, SP2Tools F227). Fixed to `RNG` (and `RTX` for `TX`) in test build `0.6.1.1`; awaiting tester confirmation that `0x700`/`0x710` read at connect. Turning it on or off works. |
| Noise gate, level | Listed | Yes | Has | Confirmed | Blocked | `0x710` | Heard clear at 0%, cut at 50%, almost muted at 100%. As the on/off for reading it. |
| High Bandwidth Microphone | Listed | Yes, through the PC's sound format | Has | Seen | Missing | The PC's sound format: the transmitter offers 16 and 48 kHz | As High Bandwidth Audio. |

### Equaliser

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Game equaliser, 4 presets | Listed | Yes | Has | Seen | Blocked | `0x1210` | Encoded as on the Stealth Pro II (F122, Read). Ask the tester to listen. |
| Game equaliser, 10 bands | Listed | Yes | Has | Seen | Blocked | `0x1220`–`0x12B0`, tenths of a dB, ±9 dB | As above. Bands are not kept through a power cycle (F122). |
| Parametric game equaliser: each band's filter, frequency, width and gain, live | Not listed | Yes, as on the Stealth Pro II (read from its firmware) | Has | Heard, system not said | Heard, system not said | `0x000A`, `0x500B` | On from 0.5.0 (DECISIONS.md, 6 November). Both testers heard a band change in test build 0.4.0.1; one hears crackling while a band is dragged. Whether a band change turns Superhuman Hearing off is not known. |
| Mic equaliser, 4 presets | Listed | Yes | Has | Seen | Blocked | `0x1310` | As above. |
| Mic equaliser, 10 bands | Listed | Yes | Has | Seen | Blocked | `0x1320`–`0x13B0` | As above. |
| Custom presets, save and delete | Listed | Yes | Has | Untried | Blocked | `0x1600`–`0x1630` | Ask the tester to save and delete one. |

### Additional settings

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Battery level | Listed | Yes | Has | Seen | Seen | `0x240` | — |
| Connection and transmitter status | Listed | Yes | Has | Confirmed | Seen | `0x290` | — |
| Drivers status, platform | Listed | — | Not planned | — | — | — | Swarm II's own drivers; nothing for Neap to show. |
| Auto shut-off (never, 5, 10, 20, 30 min) | Listed | Yes | Has | Seen | Blocked | `0x280`, 0 never to 4 thirty minutes, 4 as shipped (F122, Read) | The same values as Neap's. Ask the tester to check one. |
| Battery pop-up warnings | Listed | Yes, on the PC | Missing | — | — | Done on the PC | Decide whether Neap should warn. |
| Transmitter light brightness | Listed | Yes | Has | Confirmed | Blocked | Written at `0x430`; read from the transmitter itself, RACE `0x0006` operation 3 (F116, Read) | Changing it works. 0.2.1.7 reads it at start; ask the tester whether it shows. |
| Voice and tone prompt level | Listed | Yes | Has | Confirmed | Blocked | `0xC00`, 0–15, each step 2 to 3 dB; above 15 is 15 (F120, Read) | Works in 0.2.1.6. |
| Firmware updates | Listed | No | Not planned | — | — | — | Neap never writes this headset's firmware. |

### Swarm II's own settings

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Updates | Listed | Neap's own | Has | Seen | Seen | — | Neap's own; both logs show the check running. |
| Start with the PC | Listed | Neap's own | Has | Untried | Untried | — | Neap's own. |
| Language | Listed | Yes | Not planned | — | — | — | English only, written so it can be translated. |
| Macro manager | Listed | Yes, on the PC | Not planned | — | — | — | Out of scope. |
| Profiles | Listed | Neap's own | Has | Seen | Blocked | — | Neap's own, by the app in use. |

### Physical controls

From the quick start guide. Neap describes them; it doesn't set them.

| Control | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| Volume wheel | Quick start guide | — | Has | Confirmed | Blocked | `0x260` | — |
| Flip-to-mute microphone | Quick start guide | — | Has | Seen | Blocked | `0x600` | See Microphone mute. |
| QuickSwitch (transmitter or Bluetooth) | Quick start guide | — | Has | Seen | Blocked | `0x290` | — |
| Bluetooth button (pairing, calls) | Quick start guide | — | Has | Confirmed | Blocked | `0x290`, signal `0x310` | The tester says Bluetooth shows properly. |

### Shown by Neap, not on the Atlas Air

| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |
|---|---|---|---|---|---|---|---|
| AI noise reduction | Not listed | No: the headset doesn't have it | Hidden | Fails | — | `0x630` is mic monitoring here | Not offered. |
| Dial functions | Not listed on PC; the quick start guide has no second wheel | No: its one wheel is the volume, which cannot be given another job | Hidden | — | — | `0xA00`–`0xA30`: reported (Seen), but for a second wheel it does not have; a write is kept and does nothing, `0xA30` is refused (SP2Tools F126, Read) | Not offered. |
| Button function | Not listed on PC; the mobile article lists it | Possibly: one button's short press, as the next game preset, the noise gate or chat boost | Hidden | — | — | `0xB00`–`0xB20`, one for each of PlayStation, Xbox and PC (`0xB20`); 0, 1 or 2 (SP2Tools F126, Read). Which button it is, and whether it is a button at all, needs a test on the headset; 0.2.1.7 logs the headset's record of its inputs, which shows it | Would be a choice of three on the Controls page, writing `0xB20`. Needs the tester's recording to name the button first, then a tester to try the write. |
| Headset name | — | Yes | Has | Untried | Untried | The USB product string of its transmitter, not yet seen; `0x220` holds "My Headset" and is not shown | The transmitter's own name, else "Atlas Air", and "Headset" with nothing connected. A tester's app log names it. |

## Problems

| Problem | Found in | Status | Next |
|---|---|---|---|
| Sound stops while the headset stays connected; changing the sound format, or another option in the system's sound settings, brings it back | Before Neap | Open, on Windows 11 and CachyOS. Not Neap's: both testers saw it before Neap (including under Swarm II). Changing the format or toggling Spatial Sound restarts the sound stream, so the transmitter stops playing a stream the PC is still sending. | On 18 November the Linux tester attached two `app.log` files (before and after switching output profiles); on 13 December the owner asked whether replugging the transmitter fixes it. Issue 1 closed on 28 December 2026; track in a separate issue if it recurs. |
| Windows: Not connected every 20 seconds to two minutes, with the headset on and nothing touched | 0.2.1.7 | Fixed in 0.2.1.8, confirmed: 17 minutes with no drop (22 October). 0.2.1.7 read the headset's inputs after every report it sent, several times a second, and while each read waited the transmitter seems to have handed back its last report again (Seen in the recording; the cause is inferred): one signal report came back 4,998 times in under a second, where 0.2.1.2's recording has one every ten seconds. The headset then missed two heartbeats in a row, and Neap let go of it. The inputs are now read once at connect, a repeated report is taken once, the heartbeat waits its turn after other requests, and the log says when two heartbeats go unanswered. | — |
| Linux: Not connected for about 5 seconds in every 24 | 0.2.1.8 | Fixed in 0.2.1.9, confirmed: 10 minutes with no drop (24 October), and a whole evening in the 30 October trace. The transmitter hands back its last report until it has a new one. The first part of the long Prm reply at connect came back again and again, and each copy was taken in as the start of another reply that never closed. Every reply after it was then read as part of that one: TX and NG, which come next, gave "no answer", and so did every heartbeat, so Neap let go 16.4 seconds after each connect (Seen, 23 October: both groups "sent" Prm's first part, byte for byte, and six drops came 16.4 seconds after a connect). A copy of the report before is now taken in once on every read, not only during the RACE requests 0.2.1.8 covered, and a reply left unfinished is dropped when the next request goes out. Neap also no longer asks for `SAF`, which this headset does not have, about once a second while connected. Tests repeat the tester's case. When the headset sent its signal strength every few seconds, the heartbeat was never needed, which is why the session after the replug stayed connected. | — |
| Linux: the transmitter stops answering | 0.2.1.2 | Open, and narrowed. A day's USB trace (30 October) has three starts with the PC, each answered at once, and no start where it was silent. The transmitter keeps its power and its unread replies through a shutdown: at the next start it hands back the end of the last session's replies before Neap asks anything. Quitting Neap and asking again 8 seconds later was answered too. So the silence comes only when Neap starts by hand some time after it last read the transmitter, as on 24 October, when 0.2.1.9's restart read nothing and Home asked for the replug, which worked. It happens when Neap starts long after the transmitter was plugged in: on every start by hand since 20 October, not on 23 October's start with the PC. Neap's one restart brought nothing back under the new rule (23 October, 0 reports); unplugging it and plugging it back in did, at once. That matches the Stealth Pro II's dock, which answers only when something has read it since it was plugged in (SP2Tools, proven on the dock). The ~445 reports earlier restarts "read" were one old report handed back again, not answers. In 0.2.1.9: a transmitter restarted once and still silent is asked whether the headset is linked again, and with no answer, Home asks the person to unplug it and plug it back in. | Left as it is: with Neap starting with the PC, as is the default, no replug is needed. Not yet known is what the transmitter misses while nothing reads it; Linux reads a USB device's reports only while a program has it open, where Windows always does, which would fit (untried). |
| Linux: Neap's restart switches the headset off | 0.2.1.5 | It happened on every start of Neap. 0.2.1.7 restarts only a transmitter that gives no answer at all, not one that says no headset is linked. Not the transmitter's doing (F118); probably the headset reacting to the link going. | Ask the Linux tester whether it still happens. |
| Linux: the restart's log said the transmitter answered when it hadn't | 0.2.1.5 | Fixed for 0.2.1.7: a report with a length of 0 is empty, whatever is left in it | — |
| Mic monitoring too quiet: heard only when speaking very loudly | 0.2.1.6 | Open. On 22 October every level read back as the gain the firmware gives it, with 100% at 0 dB, the most its own key allows; the tester hears 0% and 100% differ, but not his voice clearly. Left: the noise gate, which Neap still cannot read (it was never confirmed off), and whether 0 dB is simply this headset's most. A gain above 0 dB is possible only by writing the sound chip's saved sidetone setting directly (F120: its block allows up to +12 dB), never tried, and not offered. | Ask whether Swarm II at 100% is any louder than Neap at 100%. If not, Neap matches the headset. |
| Mic monitoring goes on while muted | 0.2.1.6 | Fixed for 0.2.1.7: Neap mutes in the system, which the headset never hears of, so it now turns monitoring down too, as the headset's own mute does (F120) | Ask the tester. |
| Master volume shakes on big dial turns | 0.2.1.2 | Rare; explained by F120 | Left. |
| Transmitter light has no reading at start | 0.2.1.5 | Fixed for 0.2.1.7: read from the transmitter itself (F116) | Ask the tester. |
| Superhuman Hearing shows on after the equaliser has turned it off | 0.2.1.6 | Fixed for 0.2.1.7 (F122) | Ask the tester to change a preset with it on. |
| Master volume's mute button is highlighted when muted | 0.2.1.2 | By design: the mute button is on while muted | — |
| Noise gate shows no reading at start | 0.2.1.2 | Fixed in `0.6.1.1` (not yet confirmed on hardware): Neap sent `SNG`/`STX` instead of `RNG`/`RTX` (CoAP Uri-Path length 2, SP2Tools F227) | Check the next recording for `0x700` and `0x710` at connect. |
| Neap marked Superhuman Hearing and voice prompts as unread, so profiles left them out | — | Fixed for 0.2.1.7: the headset reports both, seen in the recordings since 0.2.1.3 | — |

## Next

- [x] Publish test build 0.2.1.7 and ask both testers for one recording each.
- [x] Publish test build 0.2.1.8: the Windows drops, the Linux restart order
      and its notice, the loudness boost hidden; ask the Windows tester for ten
      minutes untouched and Swarm II's monitoring at 100%, the Linux tester for
      one start with the headset on.
- [ ] Windows tester: with the noise gate off, monitoring at 100% while
      speaking normally, recorded, flipping the boom and pressing each button
      once in the same recording; the loudness boost; the light at start; which
      boom position mutes; and the checks never answered (equalisers, a custom
      preset, auto shut-off, the volume's mute, profiles with different mixes).
- [x] Publish test build 0.2.1.9: the Linux drops, the replug asked for on
      Home, and `SAF` no longer watched.
- [x] Linux tester, 0.2.1.9: start Neap by hand with the headset on,
      follow what Home asks, then leave it ten minutes while recording.
- [ ] Ask the Windows tester to check the equalisers, a custom preset and
      auto shut-off.
- [ ] Decide on battery warnings and the High Bandwidth switches.
- [ ] Find which button `0xB00`–`0xB20` sets from the tester's recording,
      which logs the headset's record of its inputs, before offering the
      button's job.
- [ ] Add what Swarm II's Atlas Air plugin showed to SP2Tools.
- [x] Before 0.3.0: hide on the Atlas Air whatever the testers have not
      confirmed. Done by leaving the Atlas Air out of 0.3.0 altogether.

## Evidence

Newest first.

- 2026-12-28 — Test build `0.6.1.1`: fixed the `NG` and `TX` read verbs from
  `SNG`/`STX` to `RNG`/`RTX` (CoAP Uri-Path length 2, SP2Tools F227) so noise
  gate and transmitter light settings can be read at connect; awaiting tester
  confirmation on hardware.
- 2026-12-28 — GitHub issue 1 closed as completed after Atlas Air support
  shipped in 0.4.0 and Parametric in 0.5.0, inviting separate issues for
  any remaining bugs.
- 2026-11-18 — Linux tester attached two `app.log` files from a
  sound-stopping incident (before and after switching output profiles),
  noting nothing new appeared; another user (10 November) reported the same
  symptom on Windows at start-up, including under Swarm II.
- 2026-11-06 — Parametric goes into 0.5.0, the owner's call. On GitHub
  issue 1 both testers said a band change is heard with 0.4.0.1; one hears
  crackling while dragging a band, which the headset's filter swap explains.
- 2026-10-31 — Test build 0.4.0.1 published, 0.4.0 with Parametric on for
  the Atlas Air. Both testers asked to turn it on, raise one band by a lot
  and say whether they hear it; the Linux tester also asked to attach the
  app log the next time sound stops, before changing anything, and told the
  trace script can be removed.

Older entries: [docs/headsets/history/atlas-air.md](history/atlas-air.md).
