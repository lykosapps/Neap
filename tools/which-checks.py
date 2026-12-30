#!/usr/bin/env python3
"""Map changed files to the cheapest Neap checks for Linux or Windows."""

from __future__ import annotations

import argparse
import re
import subprocess
import sys
from collections import OrderedDict
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent

# Each rule: (compiled regex, needs dict). First match wins.
# Keys: check (bool), test (optional class filter), snap (list[str]),
#       walk (list[str]), ui (list[str]), resw (bool), note (str).
RAW_RULES: list[tuple[str, dict]] = [
    (r"^CHANGELOG\.md$", {"check": True, "ui": ["notes"]}),
    (r"^assets/", {}),
    (r"^(docs/|BACKLOG|DECISIONS|FINDINGS|README|CONTRIBUTING|CLAUDE|AGENTS|LICENSE|THIRD-PARTY|packaging/|\.tenon)|\.md$", {}),
    (r"^(\.editorconfig|global\.json)$", {"check": True}),
    (r"^tests/Neap\.Core\.Tests/(?:.+/)?(?P<cls>\w+Tests)\.cs$", {"check": True, "test": "<cls>"}),
    (r"^tests/", {"check": True}),

    # Rules and the wiring under every setting.
    (r"^src/Neap\.Core/Settings/Registry\.cs$", {"check": True, "walk": ["Settings", "Home", "NoiseControl"]}),
    (r"^src/Neap\.Core/(Settings|Protocol|Pretend)/|^src/Neap\.Core/HeadsetClient(\.[^.]+)?\.cs$|^src/Neap\.Services/(HeadsetService(\.[^.]+)?|Pretend)\.cs$", {"check": True, "walk": ["Whole"]}),
    (r"^src/Neap\.Core/(Firmware/|Hid/Silent)", {"check": True, "ui": ["firmware"]}),
    (r"^src/Neap\.Core/(Audio/Pulse/|Hid/(Hidraw|Udev|AccessPrompt)|Input/)", {"check": True, "note": "Linux only: unit tests cover it, and the pretend walk cannot"}),
    (r"^src/Neap\.Core/Connection/AudioAutoSwitch\.cs$|^src/Neap\.Services/AudioAutoSwitchService\.cs$", {"check": True, "test": "AudioAutoSwitchTests", "snap": ["settings"], "ui": ["settings"]}),
    (r"^src/Neap\.Core/(Hid|Connection)/", {"check": True, "walk": ["Headset"], "note": "Changes hardware link behaviour: review headset-checks skill too"}),
    (r"^src/Neap\.Core/Presets/Parametric", {"check": True, "walk": ["Equaliser"], "ui": ["parametric-on", "parametric-presets"]}),
    (r"^src/Neap\.Core/Presets/|^src/Neap\.Services/(PresetService|GameEqBackups)\.cs$", {"check": True, "walk": ["Equaliser"]}),
    (r"^src/Neap\.Services/Parametric(Service|Setup)\.cs$", {"check": True, "ui": ["parametric-on", "parametric-presets"]}),
    (r"^src/Neap\.Core/Profiles/|^src/Neap\.Services/(ProfileService|AutoSwitchService)\.cs$", {"check": True, "walk": ["Profiles"], "ui": ["profiles"]}),
    (r"^src/Neap\.Core/Mix/|^src/Neap\.Services/(MixService|MixHotkeys|HotkeyService|X11Hotkeys)\.cs$", {"check": True, "walk": ["ChatWheel"], "ui": ["overlay"]}),
    (r"^src/Neap\.Core/Audio/LoudnessBoost", {"check": True, "ui": ["loudness"]}),
    (r"^src/Neap\.Core/Mini", {"check": True, "ui": ["mini"]}),
    (r"^src/Neap\.Core/Audio/|^src/Neap\.Services/(AudioFormats|AudioRoute|SoundVolume)\.cs$", {"check": True, "walk": ["Windows"]}),
    (r"^src/Neap\.Services/NoiseService\.cs$", {"check": True, "walk": ["NoiseControl"]}),
    (r"^src/Neap\.Core/Updates/|^src/Neap\.Services/Update", {"check": True, "ui": ["banner"]}),
    (r"^src/Neap\.Services/(Firmware|BootRomPort)", {"check": True, "ui": ["firmware"]}),
    (r"^src/Neap\.(Core|Services|WinRt|Probe)/", {"check": True}),

    # Screens: snapshots always; walk where the screen holds setting controls.
    (r"^src/Neap\.Desktop/Views/(?P<page>Audio|Controls|Device)Page", {"check": True, "snap": ["<page>"], "walk": ["Settings"]}),
    (r"^src/Neap\.Desktop/Controls/(ChoiceList|PresetChoice|PresetListItems|ProfileBar)\.", {"check": True, "ui": ["lists"]}),
    (r"^src/Neap\.Desktop/Controls/(SettingRow|SettingChoice|SettingLink|SettingsCard|ChoiceList|ModeButtonChoice|SliderLine|LoudnessBoostRow|FormatRow|SystemVolumeRow|OptionNames)\.", {"check": True, "snap": ["audio", "controls", "device"], "walk": ["Settings"]}),
    (r"^src/Neap\.Desktop/Controls/Parametric", {"check": True, "snap": ["equaliser"], "ui": ["parametric-screen"]}),
    (r"^src/Neap\.Desktop/(Views/EqualiserPage|Controls/(EqualiserPanel(\.[^.]+)?|Equaliser|Band|Curve|DecibelBox|FrequencyText|PresetChoice|PresetListItems|PresetNames|CompareHold|FilterImportDialog))", {"check": True, "snap": ["equaliser"], "walk": ["Equaliser"]}),
    (r"^src/Neap\.Desktop/(Views/HomePage|Controls/(Quick|MicTile|SpatialTile|NoiseControlPanel|NoiseModes|BatteryMeter))", {"check": True, "snap": ["home"], "walk": ["Home"]}),
    (r"^src/Neap\.Desktop/(Views/ProfilesPage|Controls/(Profile|ProfilesSettings))", {"check": True, "snap": ["profiles"], "ui": ["profiles"]}),
    (r"^src/Neap\.Desktop/Views/SettingsPage", {"check": True, "snap": ["settings"], "ui": ["settings"]}),
    (r"^src/Neap\.Desktop/(Views/FirmwarePage|Controls/Firmware)", {"check": True, "ui": ["firmware"]}),
    (r"^src/Neap\.Desktop/(MiniPanelWindow|Controls/Mini)", {"check": True, "ui": ["mini"]}),
    (r"^src/Neap\.Desktop/(MixOverlayWindow|Controls/(Mix|GameChatDial|LevelBars))", {"check": True, "ui": ["overlay"], "walk": ["ChatWheel"]}),
    (r"^src/Neap\.Desktop/Controls/(Headset(StatusStrip|Title|Notice|Section)|RoutingNotice|MicMeter|SignalMeter|TransmittersPanel|ToneStrip|Tones|Takeover|NameNote)", {"check": True, "snap": ["home", "device"], "note": "Shared panel: snapshot any other page that displays it"}),
    (r"^src/Neap\.Desktop/(UpdateNotice|Controls/(Update|Notice))", {"check": True, "ui": ["banner"]}),
    (r"^src/Neap\.Desktop/Strings/", {"check": True, "resw": True, "note": "Wording changed: snapshot the page that shows it, and search tools/ for the old sentence"}),
    (r"^src/Neap\.Desktop/Controls/RecordingDialogs(\.[^.]+)?\.cs$", {"check": True, "snap": ["settings"], "note": "Recording dialog changed: check guided/report flow on screen"}),
    # Shared across every screen.
    (r"^src/Neap\.Desktop/(App\.|MainWindow|Program\.cs|Themes/|Controls/(NavItem|PageView|Neap\.|NeapControls))", {"check": True, "ui": ["all", "access"]}),
    (r"^src/Neap\.Desktop/(Assets/|Controls/(Space|Keys|OnScreen|NeapDialog|DialAutomationPeer|EntranceTransition)|Localization/|Pretend|Motion|OneCopy|Window|Tray|HighContrast|DesktopPlatform|FluentKeys|Views/NotYet)", {"check": True, "note": "Desktop file with no dedicated page rule: snapshot the page that uses it"}),
    (r"^(Directory\.Build\.props|Neap\.sln|Neap\.Linux\.slnf|.*\.csproj)$", {"check": True}),

    # The checks and helpers themselves.
    (r"^tools/ui/(Ui|run)\.ps1$", {"ui": ["all"]}),
    (r"^tools/ui/(snap|looks|prepare-headset-check|headset-sequence|hardware)\.ps1$|^tools/ui/(snap|contact-sheet)\.py$", {"note": "UI helper changed: run a quick smoke check via snap.py or its owning skill"}),
    (r"^tools/ui/(?P<check>[a-z-]+)\.ps1$", {"ui": ["<check>"]}),
    (r"^tools/pretend\.ps1$", {"note": "Pretend walk changed: run the changed sections with -Only"}),
    (r"^tools/(resw|docs|which-checks|release-check|prepare-release|ship-test-build|analyse-recording)\.py$", {}),
    (r"^(tools/|\.agents/|\.claude/|\.github/|\.git|TestResults/)", {}),
]

RULES = [(re.compile(pattern), needs) for pattern, needs in RAW_RULES]


def git_lines(*args: str) -> list[str]:
    proc = subprocess.run(
        ["git", "-C", str(ROOT), *args],
        capture_output=True,
        text=True,
        check=False,
    )
    if proc.returncode != 0:
        return []
    return [line.strip().replace("\\", "/") for line in proc.stdout.splitlines() if line.strip()]


def changed_files(since: str | None) -> list[str]:
    if since:
        files = (
            git_lines("diff", "--name-only", f"{since}...HEAD")
            + git_lines("diff", "--name-only", "HEAD")
            + git_lines("ls-files", "--others", "--exclude-standard")
        )
    else:
        files = git_lines("diff", "--name-only", "HEAD") + git_lines("ls-files", "--others", "--exclude-standard")
        if not files:
            files = git_lines("diff", "--name-only", "HEAD~1", "HEAD")
    return sorted(set(files))


def print_cmd(command: str, reasons: list[str]) -> None:
    print(command)
    uniq = sorted(set(reasons))
    print(f"    for {', '.join(uniq)}")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--since", default="", help="Compare against this ref (e.g. main or HEAD~3)")
    parser.add_argument(
        "--platform",
        choices=("auto", "linux", "windows"),
        default="auto",
        help="Target platform commands to emit (default: auto)",
    )
    args = parser.parse_args()

    platform = args.platform
    if platform == "auto":
        platform = "windows" if sys.platform.startswith("win") else "linux"

    files = changed_files(args.since or None)
    if not files:
        print("nothing changed")
        return 0

    check_files: list[str] = []
    resw_files: list[str] = []
    tests: OrderedDict[str, list[str]] = OrderedDict()
    snaps: OrderedDict[str, list[str]] = OrderedDict()
    walks: OrderedDict[str, list[str]] = OrderedDict()
    uis: OrderedDict[str, list[str]] = OrderedDict()
    notes: OrderedDict[str, None] = OrderedDict()
    unmapped: list[str] = []

    for rel in files:
        matched = False
        for rx, needs in RULES:
            m = rx.search(rel)
            if not m:
                continue
            matched = True
            if needs.get("check"):
                check_files.append(rel)
            if needs.get("resw"):
                resw_files.append(rel)
            if "test" in needs:
                t = needs["test"]
                if t == "<cls>":
                    t = m.group("cls")
                tests.setdefault(t, []).append(rel)
            for page in needs.get("snap", []):
                if page == "<page>":
                    page = m.group("page").lower()
                snaps.setdefault(page, []).append(rel)
            for section in needs.get("walk", []):
                walks.setdefault(section, []).append(rel)
            for name in needs.get("ui", []):
                if name == "<check>":
                    if not (ROOT / rel).exists():
                        continue
                    name = m.group("check")
                uis.setdefault(name, []).append(rel)
            if "note" in needs:
                notes.setdefault(needs["note"], None)
            break
        if not matched:
            unmapped.append(rel)

    if "Whole" in walks:
        whole_files = walks["Whole"]
        walks = OrderedDict([("Whole", whole_files)])
    if "all" in uis:
        uis = OrderedDict((k, v) for k, v in uis.items() if k in ("all", "access"))

    emitted = False
    if resw_files:
        py = "python" if platform == "windows" else "python3"
        print_cmd(f"{py} tools/resw.py check", resw_files)
        emitted = True

    if check_files:
        # Use a focused test filter only when every matched check file has one unambiguous test class.
        test_filter = next(iter(tests)) if len(tests) == 1 and len(tests[next(iter(tests))]) == len(check_files) else ""
        if platform == "linux":
            cmd = f"bash tools/check.sh --fast {test_filter}" if test_filter else "bash tools/check.sh --fast"
        else:
            if uis or walks or snaps:
                cmd = r"powershell -ExecutionPolicy Bypass -File tools\check.ps1"
            elif test_filter:
                cmd = rf"powershell -ExecutionPolicy Bypass -File tools\check.ps1 -Fast -Filter {test_filter}"
            else:
                cmd = r"powershell -ExecutionPolicy Bypass -File tools\check.ps1 -Fast"
        print_cmd(cmd, check_files)
        emitted = True

    if snaps:
        pages = ",".join(snaps.keys())
        reasons = [f for flist in snaps.values() for f in flist]
        py = "python" if platform == "windows" else "python3"
        print_cmd(f"{py} tools/ui/snap.py --pages {pages}", reasons)
        emitted = True

    if platform == "windows":
        for name, reasons in uis.items():
            print_cmd(
                rf"powershell -ExecutionPolicy Bypass -File tools\pretend-quiet.ps1 -Run 'tools\ui\run.ps1 {name} -Inside'",
                reasons,
            )
            emitted = True
        if walks:
            only = "" if "Whole" in walks else f" -Only {','.join(walks.keys())}"
            reasons = [f for flist in walks.values() for f in flist]
            print_cmd(
                rf"powershell -ExecutionPolicy Bypass -File tools\pretend-quiet.ps1 -Run 'tools\pretend.ps1 -Unattended{only}'",
                reasons,
            )
            emitted = True
    else:
        win_only: list[str] = []
        if uis:
            win_only.append(f"UI checks: {', '.join(uis.keys())}")
        if walks:
            label = "whole pretend walk" if "Whole" in walks else f"pretend walk ({', '.join(walks.keys())})"
            win_only.append(label)
        if win_only:
            print(f"note  Windows-only checks (run on Windows host): {'; '.join(win_only)}")

    for note in notes:
        print(f"note  {note}")
    for rel in unmapped:
        print(f"note  no rule for {rel}; choose its checks by hand and add a rule in tools/which-checks.py")

    if not emitted:
        print("no checks needed beyond reading it over")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
