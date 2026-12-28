# Threats

A one-page record of what could go wrong, and what is done about it. Revisited at every major release.

## The picture

**In:** HID reports from the headset and its transmitters, over USB; Windows' own audio APIs (which programs are playing, their volumes, a device's format) or, on Linux, the sound server's answers (PulseAudio or PipeWire) and the kernel's description of the headset's control channel; key presses for the few shortcuts the person set, from the X window system on Linux; the desktop's answer about a notification area; a second launch of the app asking the running copy to show its window; the app's own files under the person's profile (settings, log, volume-restore journal); command-line flags at launch; and, only when started with `--pretend`, commands from a local named pipe; and GitHub's answer about the latest release, with that release's zip (Windows) or AppImage (Linux) when someone chooses to update.

**Kept:** locally, under the person's own profile. Nothing about the person; see the project profile in `AGENTS.md`.

**Out:** writes to the headset over HID, every setting checked against `Settings/Registry.cs` and the headset it goes to, and the parametric bands, loudness level and game equaliser record, which are not settings, sent only to a headset known to take them and checked against their own limits; on Windows for the Stealth Pro II only, optional firmware edits written over USB download mode to the headset or transmitter flash after backing up and checking each section against known factory hashes; writes to the system's own volume, mute and format controls; a shortcut in the Startup folder (Windows) or an entry in the person's own autostart folder (Linux), only if that is turned on; on Linux, one command run as root, only when the person chooses **Allow access** and gives their password, which writes the headset's udev rule; a desktop or notification-area notice that a newer version exists. Over a network, only the update check: a request for GitHub's latest release, once a day unless turned off, carrying nothing but the app's name, which GitHub sees with the PC's internet address as with any website visit, and the download of that release when asked. At build time only, never from the app: Avalonia's build tools report each build to Avalonia unless `AVALONIA_TELEMETRY_OPTOUT` is set, as it is, with .NET's own opt-out, in the builds on GitHub; `CONTRIBUTING.md` says how to set it locally.

**Where trust changes:**

1. **The person at the keyboard.** Same trust level as the app: one person, one machine, no accounts.
2. **Other programs on the machine.** Read through Windows' Audio Session API to run the game/chat mix; can connect to a local pipe only when the app was started with `--pretend`.
3. **The headset and its transmitters.** An external USB device. Neap trusts it to answer honestly, but not to ask for anything: every write is checked, and a garbled reply is treated as a failure to parse, never guessed at.
4. **Distribution.** A zip (Windows) and an AppImage (Linux) on GitHub's release page, not signed yet, fetched by hand; also by the app's own updater (`UpdateService`): on Windows it replaces the app's files, and on Linux the AppImage it runs from, then restarts it, after checking the download against the SHA-256 published in the same release. A Linux copy not run from its AppImage never installs anything: it only says a newer version exists.
5. **The system's device permissions (Linux).** The headset's control channel belongs to root until a rule gives it to the person at the machine; Neap asks for that rule, through the system's own prompt.
6. **The sound server and the X server,** which other programs of the same person share with Neap.

## Threats and their status

1. **A device that shares the headset's product id, or one that is simply malfunctioning, sends malformed or hostile HID data.**
   Fixed. `HeadsetClient` caps how much unparsed data it will hold onto (8 KB), and every array read from a device reply is bounds-checked and returns "not known" rather than throwing (`Transmitters.At`). A reply that does not parse is kept as evidence, not silently dropped. Nothing here can grow without bound or crash the reader.

2. **A write reaches a transmitter slot's base address.**
   Fixed. `Registry.WireValue` is the one path to the headset and refuses it outright, whatever asked for it. Covered by direct tests as of today, not only indirectly through the pretend headset's own.

3. **Another local program drives the app, or a pretend-mode script, over the named pipe `--pretend` opens.**
   Fixed. The pipe is opened `CurrentUserOnly`, so only the same Windows account can connect, and it does not exist unless the app was started with `--pretend`. Nobody running the ordinary app has this surface at all.

4. **Neap exits abnormally and leaves another application's volume turned down.**
   Fixed. Every mix change is journalled before it is made and replayed on the next launch. As of today, a journal that cannot be read or written leaves a line in the app's log instead of failing silently, so a stuck volume is at least explainable.

5. **A file with the same name as a system library, planted next to `Neap.exe` (a Downloads folder, say), gets loaded instead of the real one.**
   Fixed today. Every native call now loads only from the system folder, and the build refuses a new call that does not say so.

6. **The downloaded zip is not signed**, so Windows warns about it and a tampered copy on a mirror cannot be told from the real one.
   Deferred; already on `BACKLOG.md` ("Sign the download"). The updater (threat 12) checks the SHA-256 published beside the zip, which catches a damaged download but not a release replaced by someone holding the account; once the download is signed, the updater should check the signature too.

7. **A headset serial number, a device address, or the owner's identity ends up in the repository, a capture file, or a screenshot.**
   Accepted, mitigated by process rather than by code: `FINDINGS.md` and `CONTRIBUTING.md` require this to be stripped before anything is shared, and the whole repository and its commit history were checked today with nothing found. This is ongoing discipline, not a one-time fix — worth a fresh look before anything captured from the hardware is committed.

8. **Another program or account on the machine reads Neap's own settings, log or journal.**
   Accepted. None of them holds a password or a token. The log names the programs playing to the headset and the profiles, presets and curve files the person named, and can hold paths under the person's profile, which that account can already see; Windows' ordinary per-user file permissions are enough for files this unremarkable.

9. **A vulnerability ships inside a NuGet package or a GitHub Action.**
   Accepted and monitored. Dependabot watches both, weekly; every version is pinned exactly rather than left to float, and Actions are pinned to a commit. No separate scanner (OSV-Scanner and the like) is wired in yet; low priority, since Dependabot already covers most of the same ground.

10. **The app runs with more rights than the task needs.**
    Already true, confirmed today. The manifest asks for no elevation (Windows defaults it to run as the person, not an administrator), and only the app's real connection to the headset ever asks to write; the probe defaults to read-only.

11. **A recording made for a bug report identifies the person or their hardware once it is posted.**
    Mitigated. The file blanks the headset's serial number, anything shaped like a radio address, the Windows account and PC names and the profile folder, and leaves out the time zone (`Redaction`, with tests). It names a sound device only when it is the headset's, since a device such as a person's earbuds often carries their name, and writes any other as "another device". It lists the programs playing sound, which is the point of it, and keeps the headset's own name, which a person may have changed; the owner chose to keep it (2026-10-05). Its copy of the log keeps the names the person gave profiles, presets and curve files. It is plain text the person can read before sending. Neap sends nothing itself. A USB capture for mapping another headset is not blanked; the guide says not to post one publicly.

12. **The updater installs something that isn't a genuine release.**
    Mitigated, 2026-10-05. It only talks to GitHub over HTTPS, and refuses a release whose links are anywhere but Neap's own repository on GitHub (`Release.Parse`, with tests, including links that climb out of it with `..` and other owners' repositories). It offers only a version newer than the one running, never a draft or a pre-release. Before anything is moved it checks the zip against the published SHA-256, reading it from disk while holding it so no other program can write to it until it is unzipped, so the bytes unzipped are the bytes checked, and the Neap.exe inside against the release's version, and unzipping refuses any entry that would land outside its folder. It runs as the person, never elevated, so it can't update a copy in a folder they can't write to; it says so and links to the download instead. A swap that fails part-way is undone (`FolderSwap`, with tests). Residual: the hash comes from the same release as the zip, so someone who takes over the GitHub account can publish both, the same exposure a manual download has today. Signing (threat 6) closes it. The release's notes are shown in the app as text: only bold and links are read, a link is kept only if it is to a web page over HTTPS, and nothing in them is run. The release kept between launches is read back through the same checks as one from GitHub, so a changed settings file can't point the updater anywhere else either (13).

13. **A release names files from a repository that isn't Neap's.**
    Fixed, 2026-10-05. Found in the first review: links only had to be on github.com. Every link must now start with Neap's repository, whether it comes from GitHub or from the settings file, and the check is tested against other owners, other repositories, a lookalike name and `..` in the path.

14. **The privacy wording says more than is true.**
    Fixed, 2026-10-05. A check is a request to GitHub, which sees the PC's internet address and the app's name, as any website visit does. The changelog, README, decision record and project profile said "nothing about you"; they now say what is sent: the request itself, and nothing from the PC or the headset.

15. **An update is cut off part-way.**
    Partly mitigated, accepted, 2026-10-05. A failed move is undone. If undoing it fails too, the files that could not be put back are the only copy left of the running version; they are kept, and a second try refuses to start while they are there (`FolderSwap`, with tests) rather than deleting them. Power loss or a killed process during the few seconds of the swap can leave a mix of two versions that may not start; the replaced files stay in the hidden update folder until the next start that works. Recovery is a download by hand. Not worth code that would itself have to run from a broken install. If the new version then won't open, the old one watches it for ten seconds and says so on screen, with a link to download again (`RestartWatch`), rather than closing with only a line in the log. Deferred (BACKLOG.md): a download has no size limit or overall time limit.

16. **The password prompt is used to run something other than the udev rule.**
    Fixed by design; the shell's path fixed 2026-10-30. The command is one constant string built from three fixed lines (`UdevRule.RootCommand`); nothing from the headset, the network, a file or the person's input goes into it, and it is passed to `/bin/sh -c` as one argument. `pkexec` is started by its fixed path (`/usr/bin/pkexec`, or NixOS's wrapper), not by a name on the person's own PATH, so a look-alike earlier on it cannot show a prompt of its own. The shell it runs as root is named by its full path for the same reason: pkexec looks a bare name up on the person's PATH, so `sh` could have been a look-alike in `~/.local/bin`. A test keeps that path absolute (`AccessPrompt.Arguments`), and another runs the real shell on the command and compares the file written with the packaged rule. A prompt that ends for any reason but the person's refusal, such as a desktop with no polkit agent, is a failure that shows the command to run by hand, with the system's words in the app log.

17. **The udev rule gives more than the app needs.**
    Accepted. `uaccess` gives the person signed in at the machine, and only while they are, every program they run, the ability to open every Turtle Beach (vendor `10f5`) control channel on the machine, firmware update path included. Neap's own registry cannot bind other programs, as on Windows, where any program can open the same device. It is not a group the person joins, not world-writable, and not kept for someone who is not at the machine. Narrowing it to this headset's product ids would mean a rule to maintain for every transmitter and dock.

18. **Another account or program uses the wake-up channel a second launch uses, to show the window or hold it open.**
    Fixed. The channel is opened for the person's own account only (`PipeOptions.CurrentUserOnly`) and each end checks the other belongs to it, on both systems; before that, the socket's mode on Linux (listed as `rwxr-xr-x`, so others cannot write to it) and the pipe's default rights on Windows kept others out. Nothing is sent down it; the worst a connection could do is show the window. On Windows the pipe's name is shared by the whole machine, so another account can take it first; this copy then cannot be shown by a second launch, says so once in the log, and tries the name again every few seconds rather than over and over at once (2026-10-30).

19. **The Linux download is tampered with.**
    Deferred with threat 6. The AppImage is not signed; it is published with a SHA-256 beside it, built on GitHub from the tagged commit with the AppImage tool pinned to one release and checked against its published hash. The app cannot check a file it did not fetch.

20. **Keys taken from X are read by another program.**
    Not possible through this; accepted. The app takes only the combinations the person set, each with a modifier, so no bare key is ever taken, and hears only those. Any program on X can already read every key; that is X's model. On a Wayland desktop the grabs reach only X programs.

21. **A planted library next to the app on Linux.**
    Accepted. On Linux a library in the app's own folder is found first, and a person who can write there can replace the app itself. Windows loads only from the system folder (threat 5).

22. **A recording for a bug report carries the Linux account, machine or home folder.**
    Mitigated, as threat 11: the redaction takes the profile folder, account and machine name from the system, so on Linux it blanks `/home/<name>`, the user name and the host name. Names shorter than four letters are not matched, on either system.

## What wasn't examined

- Avalonia, the Windows HID and WASAPI stacks, and on Linux the password prompt's own stack (polkit, `pkexec`), udev, the X server, PipeWire and PulseAudio: trusted as platform code, not independently audited here.
- Flatpak or other sandboxes: not built, so there are no sandbox rules to check. Gaming Mode on the Steam Deck: the app does not run there. A Linux system that really refuses the headset: the Deck already has the rule, so the refusal was tested against the pretend headset and by unit test only.
- Physical access to the machine, or a headset whose firmware was already tampered with before Neap ever saw it.
- The GitHub account and repository's own settings (two-factor, token scopes): outside the code, a hosting-account matter.
- No automated scanner (OSV-Scanner, CodeQL) was run for this pass; it was a manual reading of the code at each boundary above.
- The updater was read in full on 2026-10-05, and unzipping was tried against a zip with entries named to escape its folder (both slash styles, a drive letter): all refused or kept inside. Redirects were checked against GitHub's own: downloads go on to githubusercontent.com over HTTPS, and .NET refuses a step down to HTTP. What wasn't examined: the update against a hostile server, and what Windows' own checks do to a replaced Neap.exe.
