#!/usr/bin/env python3
"""Read-only check confirming whether main is ready to tag a release or test build."""

from __future__ import annotations

import argparse
import datetime as dt
import re
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
EXPECTED_IDENTITY = "lykosapps <224482331+lykosapps@users.noreply.github.com>"
GENERIC_PATTERNS = [
    r"C:\\Users\\",
    r"[A-Z]:\\Dev\\",
    r"[A-Z]:/Dev/",
    r"/home/\w+",
    r"\b(?:[0-9A-F]{2}:){5}[0-9A-F]{2}\b",
]
PLAIN_LANG_PATTERNS = [
    ("hex key", re.compile(r"\b0x[0-9a-fA-F]+\b")),
    ("USB ID", re.compile(r"\b(?:VID|PID)[:_\s]*[0-9a-fA-F]{4}\b|\b22[0-9A-Fa-f]{2}\b")),
    (
        "protocol jargon",
        re.compile(r"\b(?:NVKey|CoAP|HID|usage page|report ID|AppkeyCode|endpoint|payload|opcode)\b", re.IGNORECASE),
    ),
]


class Reporter:
    def __init__(self) -> None:
        self.todo_count = 0

    def ok(self, msg: str) -> None:
        print(f"  ok    {msg}")

    def todo(self, msg: str) -> None:
        self.todo_count += 1
        print(f"  todo  {msg}")

    def note(self, msg: str) -> None:
        print(f"  note  {msg}")


def run_git(*args: str) -> subprocess.CompletedProcess[str]:
    return subprocess.run(
        ["git", "-C", str(ROOT), *args],
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
    )


def extract_unreleased(changelog_text: str) -> str | None:
    lines = changelog_text.splitlines()
    try:
        start = lines.index("## Unreleased")
    except ValueError:
        return None
    end = len(lines)
    for idx in range(start + 1, len(lines)):
        if lines[idx].startswith("## "):
            end = idx
            break
    return "\n".join(lines[start + 1 : end])


def check_tag_absent(rep: Reporter, tag: str) -> None:
    local = run_git("tag", "-l", tag).stdout.strip()
    if local:
        rep.todo(f"the tag {tag} already exists locally")
        return
    remote = run_git("ls-remote", "--tags", "origin", f"refs/tags/{tag}")
    if remote.returncode == 0 and remote.stdout.strip():
        rep.todo(f"the tag {tag} already exists on origin")
        return
    rep.ok(f"no tag {tag} yet")


def check_privacy(rep: Reporter, ahead: int, test_build: bool) -> None:
    print("== privacy, in the unpushed commits")
    if ahead <= 0:
        rep.ok("nothing to scan")
        return

    rng = "origin/main..main"
    who = sorted({line for line in run_git("log", rng, "--format=%an <%ae>|%cn <%ce>").stdout.splitlines() if line})
    expected = f"{EXPECTED_IDENTITY}|{EXPECTED_IDENTITY}"
    if len(who) == 1 and who[0] == expected:
        rep.ok("every author and committer is the project's")
    else:
        rep.todo(f"authors other than the project's: {'; '.join(who)}")

    non_utc = []
    for line in run_git("log", rng, "--format=%h %ad|%cd", "--date=iso-strict").stdout.splitlines():
        if not re.search(r" [^|]*(?:Z|\+00:00)\|[^|]*(?:Z|\+00:00)$", line):
            non_utc.append(line.split(" ", 1)[0])
    if not non_utc:
        rep.ok("every time is in UTC")
    else:
        rep.todo(f"times not in UTC: {', '.join(non_utc)}")

    trailers = [
        line
        for line in run_git("log", rng, "--format=%h %B").stdout.splitlines()
        if re.search(r"Co-Authored-By|Signed-off-by", line, re.IGNORECASE)
    ]
    if not trailers:
        rep.ok("no trailers")
    else:
        rep.todo(f"trailers in {len(trailers)} commit line(s)")

    common_dir = Path(run_git("rev-parse", "--git-common-dir").stdout.strip())
    if not common_dir.is_absolute():
        common_dir = (ROOT / common_dir).resolve()
    private_file = common_dir / "info" / "private-terms"
    personal: list[str] = []
    if private_file.is_file():
        personal = [
            line.strip()
            for line in private_file.read_text(encoding="utf-8", errors="replace").splitlines()
            if line.strip() and not line.strip().startswith("#")
        ]
    if not personal:
        msg = f"no words to look for that would name the owner: put them in {private_file}, one pattern a line"
        if test_build:
            rep.note(msg + " (scanning generic patterns only)")
        else:
            rep.todo(msg)

    combined = "|".join(f"(?:{p})" for p in (GENERIC_PATTERNS + personal))
    ident_re = re.compile(combined, re.IGNORECASE)
    hits: list[str] = []
    current_sha = ""
    for line in run_git("log", "-p", "-U0", "--format=COMMIT %h", rng).stdout.splitlines():
        if line.startswith("COMMIT "):
            current_sha = line[7:].strip()
            continue
        if line.startswith("+") and not line.startswith("+++") and ident_re.search(line):
            hits.append(f"({current_sha}) {line.strip()[:120]}")
    for line in run_git("log", rng, "--format=%h %B").stdout.splitlines():
        if ident_re.search(line):
            hits.append(line.strip()[:120])

    if not hits:
        rep.ok("nothing identifying in the changes or messages")
    else:
        for hit in hits:
            rep.todo(f"identifying: {hit}")

    pictures = [
        line
        for line in run_git("diff", "--name-only", "--diff-filter=AM", rng).stdout.splitlines()
        if re.search(r"\.(png|jpe?g|gif|webp)$", line, re.IGNORECASE)
    ]
    if pictures:
        rep.note(f"pictures to look at by eye before pushing: {', '.join(pictures)}")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--test-build",
        metavar="X.Y.Z.N",
        help="Validate readiness for a four-number test build tag instead of a regular release",
    )
    parser.add_argument(
        "--allow-dirty",
        action="store_true",
        help="Treat uncommitted working-tree files as a note rather than a todo",
    )
    parser.add_argument(
        "--no-fetch",
        action="store_true",
        help="Skip git fetch and compare against cached origin/main",
    )
    args = parser.parse_args()

    if args.test_build is not None:
        m = re.match(r"^(\d+)\.(\d+)\.(\d+)\.(\d+)$", args.test_build)
        if not m or int(m.group(4)) <= 0:
            print(
                f"error: --test-build expects a four-number version with revision > 0 (got {args.test_build!r})",
                file=sys.stderr,
            )
            return 2

    rep = Reporter()

    print("== the working copy")
    branch = run_git("branch", "--show-current").stdout.strip()
    if branch == "main":
        rep.ok("main is checked out")
    else:
        rep.todo(f"main is not checked out (this is {branch or 'detached HEAD'})")

    dirty = [line for line in run_git("status", "--porcelain").stdout.splitlines() if line.strip()]
    if not dirty:
        rep.ok("nothing uncommitted")
    else:
        names = ", ".join(line[3:] for line in dirty)
        msg = f"{len(dirty)} files uncommitted: {names}"
        if args.allow_dirty:
            rep.note(msg)
        else:
            rep.todo(msg)

    print("== GitHub")
    if args.no_fetch:
        rep.note("skipped git fetch (--no-fetch); using cached origin/main")
    else:
        fetch = run_git("fetch", "-q", "origin")
        if fetch.returncode != 0:
            rep.todo("could not fetch from GitHub; check which GitHub account is signed in")
    ahead_raw = run_git("rev-list", "--count", "origin/main..main").stdout.strip()
    ahead = int(ahead_raw) if ahead_raw.isdigit() else 0
    behind = [line for line in run_git("log", "--format=%h %s", "main..origin/main").stdout.splitlines() if line]
    if not behind:
        rep.ok("main has everything on GitHub")
    else:
        rep.todo(f"GitHub has {len(behind)} commits main has not taken in: {'; '.join(behind)}")
    if ahead == 0:
        rep.ok("nothing unpushed")
    else:
        rep.note(f"commits to push: {ahead}")

    check_privacy(rep, ahead, test_build=args.test_build is not None)

    changelog_text = (ROOT / "CHANGELOG.md").read_text(encoding="utf-8")
    unreleased = extract_unreleased(changelog_text)

    if args.test_build is not None:
        version = args.test_build
        tag = f"v{version}"
        print("== test build")
        check_tag_absent(rep, tag)
        if unreleased is None:
            rep.todo("CHANGELOG.md has no '## Unreleased' section")
        else:
            non_empty = [line for line in unreleased.splitlines() if line.strip()]
            if non_empty:
                rep.ok(f"Unreleased has {len(non_empty)} non-empty line(s)")
            else:
                rep.todo("CHANGELOG.md '## Unreleased' is empty")
            for kind, rx in PLAIN_LANG_PATTERNS:
                matches = sorted(set(rx.findall(unreleased)))
                if matches:
                    rep.note(f"plain-language warning in Unreleased ({kind}): {', '.join(matches[:8])}")
    else:
        print("== the version")
        props = ET.parse(ROOT / "Directory.Build.props").getroot()
        version = ""
        for elem in props.findall("./PropertyGroup/Version"):
            if elem.text and elem.text.strip():
                version = elem.text.strip()
                break
        headings = re.findall(r"^## (.+)$", changelog_text, flags=re.MULTILINE)
        newest = next((h for h in headings if h != "Unreleased"), "")
        today = dt.datetime.now(dt.timezone.utc).strftime("%Y-%m-%d")
        hm = re.match(rf"^{re.escape(version)}\s+\S+\s+(\d{{4}}-\d{{2}}-\d{{2}})", newest)
        if hm:
            rep.ok(f"the changelog's newest version is {version}, as the app's is")
            if hm.group(1) == today:
                rep.ok(f"it is dated today, {today}")
            else:
                rep.todo(f"it is dated {hm.group(1)}; if it is tagged today, make that {today}")
        else:
            rep.todo(f"the app's version is {version} but the changelog's newest is '{newest}'")

        if unreleased is not None:
            left = [line for line in unreleased.splitlines() if line.strip()]
            if not left:
                rep.ok("nothing left under Unreleased")
            else:
                rep.todo(f"{len(left)} lines under Unreleased that this version would leave out")
        else:
            rep.todo("CHANGELOG.md has no '## Unreleased' section")

        tag = f"v{version}"
        check_tag_absent(rep, tag)

        print(f"== the backlog, before {version} is tagged")
        backlog = (ROOT / "BACKLOG.md").read_text(encoding="utf-8")
        pattern = re.compile(rf"^- \*\*Before {re.escape(version)} is tagged: (.+)$", flags=re.MULTILINE)
        waiting = pattern.findall(backlog)
        if not waiting:
            rep.ok("nothing waiting")
        else:
            for item in waiting:
                rep.todo(re.sub(r"\*\*.*$", "", item))

    print()
    if rep.todo_count == 0:
        print(f"Ready to tag v{version}.")
        return 0
    print(f"{rep.todo_count} to do before tagging v{version}.")
    return 1


if __name__ == "__main__":
    raise SystemExit(main())
