#!/usr/bin/env python3
"""Search, inspect, append, and validate Neap's Resources.resw file."""

from __future__ import annotations

import argparse
import json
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


def read_raw(path: Path) -> tuple[bool, str, str]:
    raw_bytes = path.read_bytes()
    has_bom = raw_bytes.startswith(b"\xef\xbb\xbf")
    text = raw_bytes[3:].decode("utf-8") if has_bom else raw_bytes.decode("utf-8")
    nl = "\r\n" if "\r\n" in text else "\n"
    return has_bom, text, nl


def write_raw(path: Path, has_bom: bool, text: str) -> None:
    ET.fromstring(text)
    out_bytes = (b"\xef\xbb\xbf" if has_bom else b"") + text.encode("utf-8")
    path.write_bytes(out_bytes)


def format_entry(key: str, value: str, comment: str | None, nl: str) -> str:
    escaped_name = escape(key, {'"': "&quot;"})
    escaped_val = escape(value)
    block = [
        f'  <data name="{escaped_name}" xml:space="preserve">',
        f"    <value>{escaped_val}</value>",
    ]
    if comment is not None:
        block.append(f"    <comment>{escape(comment)}</comment>")
    block.append("  </data>")
    return nl.join(block) + nl


def find_data_span(text: str, key: str) -> re.Match[str] | None:
    escaped_name = escape(key, {'"': "&quot;"})
    pattern = re.compile(
        rf'^[ \t]*<data\b[^>]*\bname="{re.escape(escaped_name)}"[^>]*>.*?</data>[ \t]*(?:\r?\n)?',
        re.MULTILINE | re.DOTALL,
    )
    return pattern.search(text)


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


def insert_entries(path: Path, items: list[tuple[str, str, str | None]]) -> int:
    has_bom, text, nl = read_raw(path)
    existing = {name for name, _, _ in load_entries(path)}
    seen_batch: set[str] = set()
    for key, _, _ in items:
        if key in existing:
            print(f"error: key already exists: {key}", file=sys.stderr)
            return 1
        if key in seen_batch:
            print(f"error: duplicate key in batch: {key}", file=sys.stderr)
            return 1
        seen_batch.add(key)

    insert = "".join(format_entry(k, v, c, nl) for k, v, c in items)
    close_idx = text.rfind("</root>")
    if close_idx < 0:
        print(f"error: missing </root> in {path}", file=sys.stderr)
        return 1
    prefix = text[:close_idx]
    if prefix and not prefix.endswith(("\n", "\r")):
        prefix += nl
    updated = prefix + insert + text[close_idx:]
    write_raw(path, has_bom, updated)
    return 0


def cmd_add(args: argparse.Namespace) -> int:
    rc = insert_entries(args.file, [(args.key, args.value, args.comment)])
    if rc == 0:
        print(f"Added {args.key} to {args.file}")
    return rc


def parse_batch_json(source: str) -> list[tuple[str, str, str | None]]:
    raw = sys.stdin.read() if source == "-" else Path(source).read_text(encoding="utf-8")
    data = json.loads(raw)
    items: list[tuple[str, str, str | None]] = []
    if isinstance(data, dict):
        for k, v in data.items():
            if not isinstance(v, str):
                raise ValueError(f"JSON dict value for {k!r} must be a string")
            items.append((str(k), v, None))
    elif isinstance(data, list):
        for idx, row in enumerate(data):
            if not isinstance(row, dict) or "key" not in row or "value" not in row:
                raise ValueError(f"JSON list item #{idx} must be an object with 'key' and 'value'")
            comment = row.get("comment")
            if comment is not None and not isinstance(comment, str):
                raise ValueError(f"JSON list item #{idx} 'comment' must be a string or null")
            items.append((str(row["key"]), str(row["value"]), comment))
    else:
        raise ValueError("JSON input must be a dict of key->value or a list of {key, value, comment?}")
    return items


def cmd_add_batch(args: argparse.Namespace) -> int:
    items: list[tuple[str, str, str | None]] = []
    if args.json is not None:
        try:
            items.extend(parse_batch_json(args.json))
        except (OSError, json.JSONDecodeError, ValueError) as exc:
            print(f"error: {exc}", file=sys.stderr)
            return 2
    for pair in args.pairs:
        if "=" not in pair:
            print(f"error: expected KEY=VALUE, got {pair!r}", file=sys.stderr)
            return 2
        key, value = pair.split("=", 1)
        if not key:
            print(f"error: empty key in {pair!r}", file=sys.stderr)
            return 2
        items.append((key, value, None))
    if not items:
        print("error: provide --json <path|-> and/or one or more KEY=VALUE arguments", file=sys.stderr)
        return 2
    rc = insert_entries(args.file, items)
    if rc == 0:
        print(f"Added {len(items)} entries to {args.file}")
    return rc


def cmd_set(args: argparse.Namespace) -> int:
    has_bom, text, nl = read_raw(args.file)
    match = find_data_span(text, args.key)
    if match is None:
        print(f"error: key not found: {args.key}", file=sys.stderr)
        return 1
    current_comment: str | None = None
    if not args.clear_comment:
        if args.comment is not None:
            current_comment = args.comment
        else:
            existing_elem = ET.fromstring(match.group(0))
            cmt = existing_elem.find("comment")
            if cmt is not None:
                current_comment = cmt.text or ""
    replacement = format_entry(args.key, args.value, current_comment, nl)
    updated = text[: match.start()] + replacement + text[match.end() :]
    write_raw(args.file, has_bom, updated)
    print(f"Updated {args.key} in {args.file}")
    return 0


def cmd_remove(args: argparse.Namespace) -> int:
    has_bom, text, _ = read_raw(args.file)
    missing: list[str] = []
    for key in args.keys:
        if find_data_span(text, key) is None:
            missing.append(key)
    if missing:
        print(f"error: key(s) not found: {', '.join(missing)}", file=sys.stderr)
        return 1
    updated = text
    removed = 0
    seen: set[str] = set()
    for key in args.keys:
        if key in seen:
            continue
        seen.add(key)
        match = find_data_span(updated, key)
        if match is not None:
            updated = updated[: match.start()] + updated[match.end() :]
            removed += 1
    write_raw(args.file, has_bom, updated)
    print(f"Removed {removed} entry(ies) from {args.file}")
    return 0


def cmd_rename(args: argparse.Namespace) -> int:
    has_bom, text, _ = read_raw(args.file)
    if args.old_key == args.new_key:
        print("error: old and new key are identical", file=sys.stderr)
        return 2
    if find_data_span(text, args.new_key) is not None:
        print(f"error: destination key already exists: {args.new_key}", file=sys.stderr)
        return 1
    match = find_data_span(text, args.old_key)
    if match is None:
        print(f"error: key not found: {args.old_key}", file=sys.stderr)
        return 1
    old_escaped = escape(args.old_key, {'"': "&quot;"})
    new_escaped = escape(args.new_key, {'"': "&quot;"})
    block = match.group(0)
    new_block = block.replace(f'name="{old_escaped}"', f'name="{new_escaped}"', 1)
    updated = text[: match.start()] + new_block + text[match.end() :]
    write_raw(args.file, has_bom, updated)
    print(f"Renamed {args.old_key} -> {args.new_key} in {args.file}")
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

    p_batch = sub.add_parser("add-batch", help="Append multiple entries in one validated write")
    p_batch.add_argument("--json", metavar="PATH_OR_-", help="JSON file or '-' for stdin (list of {key,value,comment?} or dict)")
    p_batch.add_argument("pairs", nargs="*", metavar="KEY=VALUE", help="Entries as KEY=VALUE arguments")
    p_batch.set_defaults(func=cmd_add_batch)

    p_set = sub.add_parser("set", help="Update an existing entry's value and optional comment in place")
    p_set.add_argument("key")
    p_set.add_argument("value")
    cmt_group = p_set.add_mutually_exclusive_group()
    cmt_group.add_argument("--comment", default=None)
    cmt_group.add_argument("--clear-comment", action="store_true")
    p_set.set_defaults(func=cmd_set)

    p_rm = sub.add_parser("remove", help="Remove one or more entries in place")
    p_rm.add_argument("keys", nargs="+")
    p_rm.set_defaults(func=cmd_remove)

    p_ren = sub.add_parser("rename", help="Rename a key in place")
    p_ren.add_argument("old_key")
    p_ren.add_argument("new_key")
    p_ren.set_defaults(func=cmd_rename)

    p_check = sub.add_parser("check", help="Validate duplicates, missing keys/UIDs, and unused entries")
    p_check.set_defaults(func=cmd_check)

    args = parser.parse_args()
    if not args.file.is_file():
        print(f"error: file not found: {args.file}", file=sys.stderr)
        return 1
    return args.func(args)


if __name__ == "__main__":
    raise SystemExit(main())
