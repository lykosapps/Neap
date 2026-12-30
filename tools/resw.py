#!/usr/bin/env python3
"""Search, inspect, append, and validate Neap's Resources.resw file."""

from __future__ import annotations

import argparse
import os
import re
import sys
import xml.etree.ElementTree as ET
from collections import Counter
from pathlib import Path
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parent.parent
DEFAULT_RESW = ROOT / "src" / "Neap.Desktop" / "Strings" / "en-US" / "Resources.resw"
SOURCE_DIRS = [
    ROOT / "src" / "Neap.Desktop",
    ROOT / "src" / "Neap.Services",
    ROOT / "src" / "Neap.WinRt",
]

# Matches tests/Neap.Core.Tests/Resources/AppStringsTests.cs
KEY_LITERAL_RE = re.compile(r'"(?!PART_)([A-Z][A-Za-z]*_[A-Za-z]+)"')
AVALONIA_UID_RE = re.compile(r'Uid\.Value="([^"]+)"')
CODE_UID_RE = re.compile(r'Uid\.SetValue\([^,]+, "([^"]+)"\)')


def load_entries(path: Path) -> list[tuple[str, str, str | None]]:
    tree = ET.parse(path)
    root = tree.getroot()
    entries: list[tuple[str, str, str | None]] = []
    for elem in root.findall("data"):
        name = elem.attrib.get("name", "")
        val_elem = elem.find("value")
        cmt_elem = elem.find("comment")
        value = "" if val_elem is None or val_elem.text is None else val_elem.text
        comment = None if cmt_elem is None else (cmt_elem.text or "")
        entries.append((name, value, comment))
    return entries


def iter_sources(pattern: str) -> list[str]:
    texts: list[str] = []
    for folder in SOURCE_DIRS:
        if not folder.is_dir():
            continue
        for dirpath, dirnames, filenames in os.walk(folder):
            dirnames[:] = [d for d in dirnames if d not in ("obj", "bin")]
            for fname in filenames:
                if fname.endswith(pattern):
                    texts.append((Path(dirpath) / fname).read_text(encoding="utf-8", errors="replace"))
    return texts


def cmd_search(args: argparse.Namespace) -> int:
    try:
        rx = re.compile(args.pattern, re.IGNORECASE)
    except re.error as exc:
        print(f"error: invalid regex: {exc}", file=sys.stderr)
        return 2
    hits = 0
    for name, value, comment in load_entries(args.file):
        if rx.search(name) or rx.search(value) or (comment and rx.search(comment)):
            suffix = f"  // {comment}" if comment else ""
            print(f"{name} = {value}{suffix}")
            hits += 1
    if hits == 0:
        print(f"No matches for {args.pattern!r}.")
    return 0


def cmd_get(args: argparse.Namespace) -> int:
    for name, value, comment in load_entries(args.file):
        if name == args.key:
            print(value)
            if comment:
                print(f"comment: {comment}")
            return 0
    print(f"error: key not found: {args.key}", file=sys.stderr)
    return 1


def cmd_add(args: argparse.Namespace) -> int:
    raw_bytes = args.file.read_bytes()
    has_bom = raw_bytes.startswith(b"\xef\xbb\xbf")
    text = raw_bytes[3:].decode("utf-8") if has_bom else raw_bytes.decode("utf-8")
    existing = {name for name, _, _ in load_entries(args.file)}
    if args.key in existing:
        print(f"error: key already exists: {args.key}", file=sys.stderr)
        return 1

    nl = "\r\n" if "\r\n" in text else "\n"
    escaped_name = escape(args.key, {'"': "&quot;"})
    escaped_val = escape(args.value)
    block = [
        f'  <data name="{escaped_name}" xml:space="preserve">',
        f"    <value>{escaped_val}</value>",
    ]
    if args.comment is not None:
        block.append(f"    <comment>{escape(args.comment)}</comment>")
    block.append("  </data>")
    insert = nl.join(block) + nl

    close_idx = text.rfind("</root>")
    if close_idx < 0:
        print(f"error: missing </root> in {args.file}", file=sys.stderr)
        return 1
    prefix = text[:close_idx]
    if prefix and not prefix.endswith(("\n", "\r")):
        prefix += nl
    updated = prefix + insert + text[close_idx:]

    # Validate XML before touching disk.
    ET.fromstring(updated)

    out_bytes = (b"\xef\xbb\xbf" if has_bom else b"") + updated.encode("utf-8")
    args.file.write_bytes(out_bytes)
    print(f"Added {args.key} to {args.file}")
    return 0


def cmd_check(args: argparse.Namespace) -> int:
    entries = load_entries(args.file)
    counts = Counter(name for name, _, _ in entries)
    duplicates = sorted(name for name, count in counts.items() if count > 1)
    names = set(counts)

    cs_texts = iter_sources(".cs")
    axaml_texts = iter_sources(".axaml")

    code_keys = sorted({
        m.group(1)
        for text in cs_texts
        for m in KEY_LITERAL_RE.finditer(CODE_UID_RE.sub("", text))
    })
    uids = sorted(
        {m.group(1) for text in axaml_texts for m in AVALONIA_UID_RE.finditer(text)}
        | {m.group(1) for text in cs_texts for m in CODE_UID_RE.finditer(text)}
    )

    missing_keys = [k for k in code_keys if k not in names]
    missing_uids = [u for u in uids if not any(n.startswith(u + ".") for n in names)]
    used_prefixes = set(code_keys) | set(uids)
    unused = sorted(n for n in names if n.split(".", 1)[0] not in used_prefixes)

    ok = True
    for label, items in (
        ("Duplicate keys", duplicates),
        ("Missing code keys", missing_keys),
        ("Missing UIDs", missing_uids),
        ("Unused entries", unused),
    ):
        if items:
            ok = False
            print(f"{label} ({len(items)}):")
            for item in items:
                print(f"  {item}")

    if ok:
        print(f"ok    {len(entries)} entries checked: 0 duplicates, 0 missing, 0 unused")
        return 0
    return 1


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--file", type=Path, default=DEFAULT_RESW, help="Path to Resources.resw")
    sub = parser.add_subparsers(dest="command", required=True)

    p_search = sub.add_parser("search", help="Search keys, values, and comments by regex")
    p_search.add_argument("pattern")
    p_search.set_defaults(func=cmd_search)

    p_get = sub.add_parser("get", help="Print a single entry value and comment")
    p_get.add_argument("key")
    p_get.set_defaults(func=cmd_get)

    p_add = sub.add_parser("add", help="Append a new entry while preserving XML formatting")
    p_add.add_argument("key")
    p_add.add_argument("value")
    p_add.add_argument("--comment", default=None)
    p_add.set_defaults(func=cmd_add)

    p_check = sub.add_parser("check", help="Validate duplicates, missing keys/UIDs, and unused entries")
    p_check.set_defaults(func=cmd_check)

    args = parser.parse_args()
    if not args.file.is_file():
        print(f"error: file not found: {args.file}", file=sys.stderr)
        return 1
    return args.func(args)


if __name__ == "__main__":
    raise SystemExit(main())
