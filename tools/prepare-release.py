#!/usr/bin/env python3
"""Bump Directory.Build.props version and roll CHANGELOG.md Unreleased for a regular X.Y.Z release."""

from __future__ import annotations

import argparse
import datetime as dt
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
PROPS_PATH = ROOT / "Directory.Build.props"
CHANGELOG_PATH = ROOT / "CHANGELOG.md"
RELEASE_CHECK = ROOT / "tools" / "release-check.py"


def validate_version(raw: str) -> str:
    if not re.match(r"^\d+\.\d+\.\d+$", raw):
        raise ValueError(f"Expected three-number release version X.Y.Z, got {raw!r}")
    return raw


def validate_date(raw: str) -> str:
    try:
        dt.date.fromisoformat(raw)
    except ValueError as exc:
        raise ValueError(f"Expected YYYY-MM-DD date, got {raw!r}") from exc
    return raw


def detect_separator(changelog_text: str) -> str:
    m = re.search(r"^## \d+\.\d+\.\d+(\s+\S+\s+)\d{4}-\d{2}-\d{2}", changelog_text, flags=re.MULTILINE)
    return m.group(1) if m else " — "


def plan_changelog(text: str, version: str, release_date: str) -> str:
    if re.search(rf"^## {re.escape(version)}\b", text, flags=re.MULTILINE):
        raise ValueError(f"CHANGELOG.md already has a heading for {version}")
    unrel_match = re.search(r"^## Unreleased[ \t]*\r?\n", text, flags=re.MULTILINE)
    if unrel_match is None:
        raise ValueError("CHANGELOG.md has no '## Unreleased' heading")

    nl = "\r\n" if "\r\n" in text else "\n"
    after_header = unrel_match.end()
    next_heading = re.search(r"^## ", text[after_header:], flags=re.MULTILINE)
    body_end = after_header + next_heading.start() if next_heading else len(text)
    body = text[after_header:body_end].strip()
    if not body:
        raise ValueError("CHANGELOG.md '## Unreleased' is empty")

    sep = detect_separator(text)
    replacement = f"## Unreleased{nl}{nl}## {version}{sep}{release_date}{nl}{nl}{body}{nl}{nl}"
    return text[: unrel_match.start()] + replacement + text[body_end:]


def plan_props(text: str, version: str) -> tuple[str, str]:
    rx = re.compile(r"(<Version>)([^<]+)(</Version>)")
    m = rx.search(text)
    if m is None:
        raise ValueError("Directory.Build.props has no <Version> element")
    old_version = m.group(2).strip()
    updated = rx.sub(rf"\g<1>{version}\g<3>", text, count=1)
    return old_version, updated


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("version", metavar="X.Y.Z", help="Release version to prepare")
    parser.add_argument(
        "--date",
        default=dt.datetime.now(dt.timezone.utc).strftime("%Y-%m-%d"),
        help="Release date in YYYY-MM-DD (default: UTC today)",
    )
    parser.add_argument("--dry-run", action="store_true", help="Show planned changes without writing files")
    args = parser.parse_args()

    try:
        version = validate_version(args.version)
        release_date = validate_date(args.date)
        props_text = PROPS_PATH.read_text(encoding="utf-8")
        changelog_text = CHANGELOG_PATH.read_text(encoding="utf-8")
        old_version, new_props = plan_props(props_text, version)
        new_changelog = plan_changelog(changelog_text, version, release_date)
    except (OSError, ValueError) as exc:
        print(f"error: {exc}", file=sys.stderr)
        return 1

    sep = detect_separator(changelog_text)
    if args.dry_run:
        print(f"dry-run: Directory.Build.props <Version> {old_version} -> {version}")
        print(f"dry-run: CHANGELOG.md '## Unreleased' -> '## {version}{sep}{release_date}' (keeping empty '## Unreleased')")
        return 0

    PROPS_PATH.write_text(new_props, encoding="utf-8")
    CHANGELOG_PATH.write_text(new_changelog, encoding="utf-8")
    print(f"ok    Directory.Build.props <Version> {old_version} -> {version}")
    print(f"ok    CHANGELOG.md rolled Unreleased into ## {version}{sep}{release_date}")

    res = subprocess.run(
        [sys.executable, str(RELEASE_CHECK), "--allow-dirty", "--no-fetch"],
        cwd=ROOT,
        check=False,
    )
    return res.returncode


if __name__ == "__main__":
    raise SystemExit(main())
