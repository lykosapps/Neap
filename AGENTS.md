# Working on Neap

Neap is an app for Windows and Linux (Avalonia, .NET 10, C#) that controls the
Turtle Beach Stealth Pro II headset in place of Swarm II. It is open source, GPL-3.0-or-later.
Every change is held to the standard below: work as a senior .NET engineer
preparing code for experienced reviewers.

## Project profile

- **Team:** solo. Small commits straight to main, no pull requests.
- **Autonomy:** commit and update the owner's try-it copy without asking; never push, publish or delete without asking.
- **Accessibility target:** WCAG 2.2 level AA.
- **Languages:** English only, written so it can be translated.
- **Data and privacy:** no personal data kept, no analytics or tracking, nothing from the PC or the headset is sent anywhere. The one network call is the update check: a plain request to GitHub for the latest release, which sees the PC's internet address as any website does, and the download when asked. It can be turned off.
- **Voice and brand:** plain and restrained, no help text by default (`docs/design/COPY.md`). The same plain-language standard applies to `CHANGELOG.md`, release notes, `README.md`, and GitHub replies — describe what a person sees, hears or does, never internal keys, USB IDs, packet names or protocol jargon (those stay in `FINDINGS.md`, headset trackers and commits).

## The standard

- **Conventions.** Microsoft C#/.NET and Avalonia practice. Analyzers at
  latest-recommended, warnings as errors, `dotnet format` clean. No dead code,
  no duplicated logic, nothing clever where plain will do.
- **Simplicity first.** Choose the simplest implementation that correctly
  solves the problem. No abstractions, helpers, design patterns or extra
  configuration unless strictly necessary. Use a built-in feature or library
  before writing custom logic.
- **Decisions live in Core.** Anything with a rule in it (connection state,
  routing, what a screen shows for a state, curve or dial maths) goes in
  `Neap.Core` with xUnit tests. The app's screens only draw what Core
  decides. `StatusLook`, `RoutingCheck`, `TransmitterList` and `LinkTracker`
  are the pattern.
- **Every write goes through the registry.** `src/Neap.Core/Settings/Registry.cs`
  is the list of confirmed settings; the client refuses anything else. Never
  write a transmitter slot's base address.
- **A control the headset reports is a control Neap offers.** When a change
  starts reading a new key so a button or switch on the headset shows in
  Neap, test the write for Neap's own control on the headset in the same
  change and ship them together. It becomes writable only once that test
  passes. Say how sure the write is (seen, proven, or only read from firmware
  or Swarm II) and propose the test in the same reply.
- **On screen means in a window.** Work that finishes after a wait (opening
  a microphone or a tone, reading the headset) checks `InWindow()` before it
  uses the result, never `IsLoaded`, which can read false for a moment as a
  page opens while the control is showing.
- **Text lives in the resource file.** All interface text is in
  `src/Neap.Desktop/Strings/en-US/Resources.resw`, through `loc:Uid.Value` in
  AXAML and `Strings` in code. Whole sentences, never fragments joined in
  code. Use `tools/resw.py` (`add-batch`, `set`, `remove`, `rename`, `check`)
  rather than reading the XML directly.
- **Comments.** `<summary>`: one or two sentences on what. `<remarks>`: why,
  in the present tense. No history ("used to", "the first version"), no `<b>`
  tags, nothing that restates the code.
- **Accessibility as built.** Every control has a name for UI Automation,
  everything works from the keyboard, text meets 4.5:1, and light, dark and
  high contrast themes all work, including a theme change while a page is
  open.
- **Every headset has a tracker.** Support for each headset is tracked in
  `docs/headsets/`, one file per model, in the format its `README.md` sets
  out. Update it in the same commit as any recording, tester reply, finding or
  test build for that headset.
- **Nothing fails silently.** A refused write, a missing resource or an
  unavailable device either leaves a line in the app log or says so on
  screen. Treat anything unparsed as a failure. A read that can come back with
  nothing (no answer, silent slot, unparsed reply) logs it and notes it in
  any active recording from the change that adds the read, with a test.
- **Look before building or investigating.** Query `FINDINGS.md`, `DECISIONS.md`,
  `BACKLOG.md`, and headset trackers with `python3 tools/docs.py` (`toc`,
  `section`, `search`) or `rg -n` plus targeted line ranges (or a read-only
  `flash` `research` subagent) instead of opening whole large files. Bugs and
  things for later go in `BACKLOG.md` when reported; remove the line in the
  commit that fixes it.
- **Never round-trip source through `Get-Content` and `Set-Content`.**
  Windows PowerShell re-encodes it and silently mangles non-ASCII text.

## Verifying

- **Test the build that ships.** Build in Release, run the tests, publish,
  relaunch the published copy.
- **Check by running, not by reading.** Follow `.agents/skills/screen-checks/SKILL.md`
  (UI Automation on Windows via `tools/pretend-quiet.ps1`, cross-platform
  snapshots via `python3 tools/ui/snap.py --pages <csv>`, and inspect
  multi-image runs through `tools/ui/contact-sheet.py` first). When reporting,
  say which findings were confirmed by running and which were not.
- **Release & test builds:** follow `.agents/skills/release/SKILL.md` and
  `.agents/skills/test-build/SKILL.md` (starting with `python3 tools/release-check.py`).
- **Sample, do not snapshot.** One reading after the fact shows where a value
  settled, not whether it moved.
- **The headset is the last word.** Hardware checks follow
  `.agents/skills/headset-checks/SKILL.md`. A transmitter answers from memory
  for a headset it can no longer reach, so prove which device answered.

## Commits

- Small commits, each building and passing its tests, each message saying
  what changed and why. Use `bash tools/check.sh --fast [filter]` (or
  `tools\check.ps1 -Fast`) on intermediate commits, and run one full
  `bash tools/check.sh` (or `tools\check.ps1`) before pushing or handing off.
- Anything a person could notice gets a line in `CHANGELOG.md` under
  Unreleased (plain-language rule above), in the same commit.
- Author `lykosapps <224482331+lykosapps@users.noreply.github.com>`, with
  times in UTC (`TZ=UTC`) and no `Co-Authored-By` trailer. `tools/commit-msg`,
  `tools/pre-commit`, and `tools/pre-push` enforce this once copied into
  `.git/hooks/` (`tools/setup-devbox.sh` installs all three on Linux). Fix a
  refused commit; never skip the hook.
- Never push, and never rewrite history, without being asked.
- Nothing that could identify the owner, anywhere: code, docs, commit
  messages, or screenshots committed to the repo.

## Commands

```
bash tools/check.sh [--fast [filter]]               # Release build, tests, whitespace format
powershell -ExecutionPolicy Bypass -File tools\check.ps1 [-Fast [-Filter <Class>]]
python3 tools/which-checks.py [--since <ref>]       # Cheapest checks for changed files
python3 tools/ui/snap.py --pages <csv|all>          # Cross-platform parallel snapshots + sheet
python3 tools/docs.py toc|section|search ...        # Query docs without loading whole files
python3 tools/resw.py check|add-batch|set|...       # Manage Resources.resw safely
python3 tools/analyse-recording.py <file>           # Recording digest (--grep, --log-tail, --write-tracker)
python3 tools/release-check.py [--test-build X.Y.Z.N] [--no-fetch]
python3 tools/prepare-release.py <X.Y.Z> [--dry-run]
dotnet publish src/Neap.Desktop -c Release -r win-x64 -f net10.0-windows10.0.19041.0 --self-contained
```

## Working notes
Private working notes live outside this repository and load separately where available. Never add them here.
