#!/usr/bin/env python3
"""Query Neap markdown docs by table of contents, section heading, or regex without loading full files."""

from __future__ import annotations

import argparse
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent

ALIASES: dict[str, Path] = {
    "findings": ROOT / "FINDINGS.md",
    "decisions": ROOT / "DECISIONS.md",
    "backlog": ROOT / "BACKLOG.md",
    "changelog": ROOT / "CHANGELOG.md",
    "architecture": ROOT / "ARCHITECTURE.md",
    "structure": ROOT / "STRUCTURE.md",
    "readme": ROOT / "README.md",
    "contributing": ROOT / "CONTRIBUTING.md",
    "headsets": ROOT / "docs" / "headsets" / "README.md",
    "atlas-air": ROOT / "docs" / "headsets" / "atlas-air.md",
    "stealth-pro-ii": ROOT / "docs" / "headsets" / "stealth-pro-ii.md",
    "stealth-600-gen-3": ROOT / "docs" / "headsets" / "stealth-600-gen-3.md",
    "stealth-700-gen-3": ROOT / "docs" / "headsets" / "stealth-700-gen-3.md",
    "principles": ROOT / "docs" / "design" / "PRINCIPLES.md",
    "copy": ROOT / "docs" / "design" / "COPY.md",
    "headset-checks": ROOT / "docs" / "design" / "HEADSET-CHECKS.md",
}

ARCHIVE_GLOBS = ("docs/archive/*.md", "docs/headsets/history/*.md")
HEADING_RE = re.compile(r"^(#{2,3})\s+(.*)$")


def resolve_doc(name: str) -> Path:
    key = name.lower().removesuffix(".md")
    if key in ALIASES:
        return ALIASES[key]
    candidate = ROOT / name
    if candidate.is_file():
        return candidate
    if not name.endswith(".md"):
        candidate_md = ROOT / f"{name}.md"
        if candidate_md.is_file():
            return candidate_md
    raise FileNotFoundError(f"Unknown doc alias or path: {name}")


def parse_sections(path: Path) -> list[tuple[int, str, int, int]]:
    """Return list of (level, title, start_line, end_line) 1-indexed inclusive."""
    lines = path.read_text(encoding="utf-8", errors="replace").splitlines()
    raw: list[tuple[int, str, int]] = []
    in_fence = False
    for idx, line in enumerate(lines, start=1):
        if line.lstrip().startswith("```"):
            in_fence = not in_fence
            continue
        if in_fence:
            continue
        m = HEADING_RE.match(line)
        if m:
            raw.append((len(m.group(1)), m.group(2).strip(), idx))

    sections: list[tuple[int, str, int, int]] = []
    for i, (lvl, title, start) in enumerate(raw):
        end = len(lines)
        for next_lvl, _, next_start in raw[i + 1 :]:
            if next_lvl <= lvl:
                end = next_start - 1
                break
        sections.append((lvl, title, start, end))
    return sections


def display_path(path: Path) -> str:
    try:
        return str(path.resolve().relative_to(ROOT.resolve()))
    except ValueError:
        return str(path)


def cmd_toc(args: argparse.Namespace) -> int:
    if not args.doc:
        print(f"{'alias':<20} {'lines':>6} {'bytes':>8} {'h2/h3':>6}  path")
        for alias, path in ALIASES.items():
            if not path.is_file():
                continue
            lines = path.read_text(encoding="utf-8", errors="replace").splitlines()
            secs = parse_sections(path)
            print(f"{alias:<20} {len(lines):>6} {path.stat().st_size:>8} {len(secs):>6}  {display_path(path)}")
        archived = sorted(p for g in ARCHIVE_GLOBS for p in ROOT.glob(g) if p.is_file())
        if archived:
            print("\narchived (pass path to toc/section, or --all to search):")
            for path in archived:
                lines = path.read_text(encoding="utf-8", errors="replace").splitlines()
                print(f"  {len(lines):>5} L  {path.stat().st_size:>7} B  {display_path(path)}")
        return 0

    try:
        path = resolve_doc(args.doc)
    except FileNotFoundError as exc:
        print(f"error: {exc}", file=sys.stderr)
        return 1

    secs = parse_sections(path)
    print(f"== {display_path(path)} ({len(secs)} sections) ==")
    for lvl, title, start, end in secs:
        indent = "  " if lvl == 3 else ""
        span = f"L{start}-L{end}"
        print(f"  {span:<11} ({end - start + 1:>3}L) {indent}{'#' * lvl} {title}")
    return 0


def cmd_section(args: argparse.Namespace) -> int:
    try:
        path = resolve_doc(args.doc)
        rx = re.compile(args.query, re.IGNORECASE)
    except FileNotFoundError as exc:
        print(f"error: {exc}", file=sys.stderr)
        return 1
    except re.error as exc:
        print(f"error: invalid regex: {exc}", file=sys.stderr)
        return 2

    lines = path.read_text(encoding="utf-8", errors="replace").splitlines()
    secs = parse_sections(path)
    matches = [s for s in secs if rx.search(s[1])]
    if not matches:
        # Retry literal substring if query wasn't intended as regex.
        low = args.query.lower()
        matches = [s for s in secs if low in s[1].lower()]
    if not matches:
        print(f"No section matching {args.query!r} in {display_path(path)}.")
        return 1

    # Prefer deepest non-overlapping matches when an H2 wraps a matched H3? Keep all explicit matches, capped cleanly.
    for idx, (lvl, title, start, end) in enumerate(matches):
        if idx > 0:
            print()
        print(f"=== {display_path(path)} L{start}-L{end}: {'#' * lvl} {title} ===")
        for ln in range(start, end + 1):
            print(f"{ln:>4}: {lines[ln - 1]}")
    return 0


def cmd_search(args: argparse.Namespace) -> int:
    try:
        rx = re.compile(args.pattern, re.IGNORECASE)
    except re.error as exc:
        print(f"error: invalid regex: {exc}", file=sys.stderr)
        return 2

    targets: list[Path] = []
    if args.doc:
        try:
            targets.append(resolve_doc(args.doc))
        except FileNotFoundError as exc:
            print(f"error: {exc}", file=sys.stderr)
            return 1
    else:
        seen: set[Path] = set()
        for path in ALIASES.values():
            if path.is_file() and path.resolve() not in seen:
                seen.add(path.resolve())
                targets.append(path)
        if args.all:
            for g in ARCHIVE_GLOBS:
                for path in sorted(ROOT.glob(g)):
                    if path.is_file() and path.resolve() not in seen:
                        seen.add(path.resolve())
                        targets.append(path)

    total_hits = 0
    ctx = max(0, args.context)
    for path in targets:
        lines = path.read_text(encoding="utf-8", errors="replace").splitlines()
        secs = parse_sections(path)
        # Map each line number to its innermost heading title.
        headings_at: list[str] = ["(top)"] * (len(lines) + 1)
        for _, title, start, end in secs:
            for ln in range(start, min(end, len(lines)) + 1):
                headings_at[ln] = title

        hits = [ln for ln, text in enumerate(lines, start=1) if rx.search(text)]
        if not hits:
            continue
        rel = display_path(path)
        for ln in hits:
            total_hits += 1
            if total_hits > args.limit:
                break
            start = max(1, ln - ctx)
            end = min(len(lines), ln + ctx)
            print(f"{rel} [{headings_at[ln]}] L{ln}: {lines[ln - 1]}")
            for cln in range(start, end + 1):
                if cln != ln:
                    print(f"    L{cln}: {lines[cln - 1]}")
        if total_hits > args.limit:
            print(f"... stopped at --limit {args.limit}")
            break

    if total_hits == 0:
        print(f"No matches for {args.pattern!r}.")
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="command", required=True)

    p_toc = sub.add_parser("toc", help="List indexed docs, or list headings and line ranges in one doc")
    p_toc.add_argument("doc", nargs="?", default=None)
    p_toc.set_defaults(func=cmd_toc)

    p_sec = sub.add_parser("section", help="Print matching ## / ### section(s) from a doc")
    p_sec.add_argument("doc")
    p_sec.add_argument("query")
    p_sec.set_defaults(func=cmd_section)

    p_srch = sub.add_parser("search", help="Regex search across active docs (add --all for archives)")
    p_srch.add_argument("pattern")
    p_srch.add_argument("--doc", default=None)
    p_srch.add_argument("--all", action="store_true", help="Include docs/archive/ and docs/headsets/history/")
    p_srch.add_argument("--context", type=int, default=0, help="Extra surrounding lines per match")
    p_srch.add_argument("--limit", type=int, default=40, help="Maximum matches to print (default: 40)")
    p_srch.set_defaults(func=cmd_search)

    args = parser.parse_args()
    return args.func(args)


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except BrokenPipeError:
        import os

        devnull = os.open(os.devnull, os.O_WRONLY)
        os.dup2(devnull, sys.stdout.fileno())
        raise SystemExit(0)
