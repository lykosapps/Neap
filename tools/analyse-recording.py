#!/usr/bin/env python3
"""Emit a compact digest for one or more Neap recording text files."""

from __future__ import annotations

import argparse
import datetime as dt
import re
import sys
from collections import Counter, OrderedDict
from pathlib import Path

VOLATILE_RSSI = {"310", "320", "330", "360"}

MODELS = [
    ("Stealth Pro II", {"2283", "2284", "2285", "2286", "2287", "2288", "2289", "229B", "229C", "229D", "229E", "229F", "22A0"}),
    ("Atlas Air", {"225E", "2260"}),
    ("Stealth 600 Gen 3", {"2232", "2235", "224C", "224E"}),
    ("Stealth 700 Gen 3", {"2262", "2264"}),
]

KEY_GROUPS = [
    ("Identity", ("110", "130", "150", "240", "280")),
    ("Volume", ("2a0", "260")),
    ("Link/BT", ("290", "340")),
    ("Chat Boost", ("270",)),
    ("Prompts", ("2d0", "c00", "c10")),
    ("Lights", ("401", "402", "430")),
    ("Swarm/Mix", ("500", "510", "530", "540")),
    ("Mic/Mon/AI", ("600", "610", "620", "630", "640", "650")),
    ("Noise gate", ("700", "710")),
    ("SHH (SP2)", ("720", "730", "740")),
    ("SHH (Gen3/AA)", ("800", "810", "820", "830")),
    ("ANC", ("750", "760")),
    ("Dial/Mode", ("a20", "b20")),
]

DIAG_LOG_RE = re.compile(
    r"(headset:|error|fail|warn|refus|could not|timeout|exception|connected|disconnected|"
    r"\bband\b|sidetone|\binput\b|\blight\b|\bwrite\b|nvkey|\bmodel\b)",
    re.IGNORECASE,
)
TIMESTAMP_RE = re.compile(r"^\d{4}-\d{2}-\d{2}[ T]\d{2}:\d{2}:\d{2}(?:\.\d+)?\s+")
SHORT_TS_RE = re.compile(r"^(\d{2}:\d{2}:\d{2}\.\d+)\s+(.*)$")
VALUE_LINE_RE = re.compile(r"^0x([0-9a-fA-F]+)\s+(.+?)\s{2,}(.*)$")
VALUE_EMPTY_RE = re.compile(r"^0x([0-9a-fA-F]+)\s+(not yet identified)\s*$")
PID_RE = re.compile(r"\b([0-9A-Fa-f]{4})\b")


def parse_recording(text: str) -> dict:
    header: OrderedDict[str, str] = OrderedDict()
    sections: OrderedDict[str, list[tuple[int, str]]] = OrderedDict(
        [("Header", []), ("At the start", []), ("During", []), ("At the end", []), ("App log", [])]
    )
    current = "Header"
    for idx, raw in enumerate(text.splitlines(), start=1):
        m = re.match(r"^== (.+) ==$", raw)
        if m:
            current = m.group(1).strip()
            sections.setdefault(current, [])
            continue
        sections[current].append((idx, raw))
        if current == "Header":
            hm = re.match(r"^(App|System|Started|Ended):\s*(.+)$", raw)
            if hm:
                header[hm.group(1)] = hm.group(2).strip()
    return {"header": header, "sections": sections}


def parse_snapshot(lines: list[tuple[int, str]]) -> dict:
    status = ""
    plugged: list[str] = []
    slots: list[str] = []
    values: OrderedDict[str, tuple[str, str]] = OrderedDict()
    values_note = ""
    changed_values: list[str] = []
    sound_defaults: list[str] = []
    sound_formats: list[str] = []
    sound_devices: list[str] = []
    unread: list[str] = []
    sub = ""

    for _, raw in lines:
        if raw.startswith("Headset:"):
            status = raw.split(":", 1)[1].strip()
            sub = ""
            continue
        if raw.startswith("Plugged in:"):
            sub = "plugged"
            continue
        if raw.startswith("Transmitter slots:"):
            sub = "slots"
            continue
        if raw.startswith("Headset values"):
            values_note = raw.strip()
            sub = "changed" if "changed since the start" in raw else "values"
            continue
        if raw.startswith("Sound:"):
            sub = "sound"
            continue
        if raw.startswith("Could not read:"):
            sub = "unread"
            continue
        if not raw.strip():
            continue
        item = raw.strip()
        if sub == "plugged":
            plugged.append(item)
        elif sub == "slots":
            slots.append(item)
        elif sub == "values":
            m = VALUE_LINE_RE.match(item)
            if m:
                values[m.group(1).lower()] = (m.group(2).strip(), m.group(3).strip())
            else:
                me = VALUE_EMPTY_RE.match(item)
                if me:
                    values[me.group(1).lower()] = (me.group(2).strip(), "")
        elif sub == "changed":
            changed_values.append(item)
        elif sub == "sound":
            if item.startswith(("output ", "input ")) and "  " in item and "%" not in item.split("  ")[0]:
                if re.match(r"^(output|input)\s+(console|multimedia|communications)\b", item):
                    sound_defaults.append(item)
                else:
                    sound_devices.append(item)
            elif item.startswith("headset ") and "format:" in item:
                sound_formats.append(item)
            else:
                sound_devices.append(item)
        elif sub == "unread":
            unread.append(item)

    return {
        "status": status,
        "plugged": plugged,
        "slots": slots,
        "values": values,
        "values_note": values_note,
        "changed_values": changed_values,
        "sound_defaults": sound_defaults,
        "sound_formats": sound_formats,
        "sound_devices": sound_devices,
        "unread": unread,
    }


def detect_models(plugged: list[str]) -> list[str]:
    pids = set()
    for line in plugged:
        for m in PID_RE.finditer(line):
            pids.add(m.group(1).upper())
    found = [name for name, model_pids in MODELS if pids & model_pids]
    return found


def trim(text: str, limit: int = 120) -> str:
    return text if len(text) <= limit else text[: limit - 3] + "..."


def digest_during(lines: list[tuple[int, str]]) -> list[str]:
    out: list[str] = []
    rssi_counts: Counter[str] = Counter()
    statuses: list[str] = []
    writes: list[str] = []
    refused_count = 0
    failed: Counter[str] = Counter()
    defaults: list[str] = []
    sound_changes = 0
    sound_gone: list[str] = []
    cap_notice = ""
    steps: OrderedDict[str, dict] = OrderedDict()
    current_step = "(before first step)"

    def ensure_step(name: str) -> dict:
        if name not in steps:
            steps[name] = {"skipped": [], "diffs": [], "moves": OrderedDict()}
        return steps[name]

    for _, raw in lines:
        if not raw.strip() or raw.strip() == "Nothing happened.":
            continue
        m = SHORT_TS_RE.match(raw)
        if not m:
            if "later lines were not kept" in raw:
                cap_notice = raw.strip()
            continue
        ts, body = m.group(1), m.group(2)
        if body.startswith("later lines were not kept"):
            cap_notice = f"{ts} {body}"
            continue
        km = re.match(r"^(\S+)\s+(.*)$", body)
        if not km:
            continue
        kind, payload = km.group(1), km.group(2).strip()
        if kind == "status":
            statuses.append(f"{ts} {payload}")
        elif kind == "write":
            if "not sent:" in payload:
                refused_count += 1
                writes.append(f"! {ts} {payload}")
            else:
                writes.append(f"  {ts} {payload}")
        elif kind == "failed":
            failed[payload] += 1
        elif kind == "default":
            defaults.append(f"{ts} {payload}")
        elif kind == "sound":
            sound_changes += 1
            if "no longer active" in payload:
                sound_gone.append(f"{ts} {payload}")
        elif kind == "step":
            current_step = payload
            ensure_step(current_step)
        elif kind == "skipped":
            ensure_step(current_step)["skipped"].append(payload)
        elif kind == "diff":
            ensure_step(current_step)["diffs"].append(payload)
        elif kind == "headset":
            hm = re.match(r"^\S+\s+(0x([0-9a-fA-F]+)\s+(?:.+?\s{2,})?(.*))$", payload)
            if hm:
                key_hex = hm.group(2).lower()
                if key_hex in VOLATILE_RSSI:
                    rssi_counts[key_hex] += 1
                else:
                    vm = VALUE_LINE_RE.match(hm.group(1))
                    val = vm.group(3).strip() if vm else hm.group(3).strip()
                    label = f"0x{key_hex}"
                    if vm and vm.group(2).strip() != "not yet identified":
                        label = f"0x{key_hex}({vm.group(2).strip()})"
                    moves = ensure_step(current_step)["moves"]
                    moves.setdefault(label, []).append(val)
            else:
                ensure_step(current_step)["moves"].setdefault("raw", []).append(payload)

    if cap_notice:
        out.append(f"  CAP: {cap_notice}")
    if rssi_counts:
        summary = ", ".join(f"0x{k} x{rssi_counts[k]}" for k in sorted(rssi_counts))
        out.append(f"  RSSI collapsed: {summary}")
    if statuses:
        out.append(f"  Status ({len(statuses)}):")
        for s in statuses[:10]:
            out.append(f"    {trim(s)}")
        if len(statuses) > 10:
            out.append(f"    ... +{len(statuses) - 10} more")
    if writes:
        tag = f", {refused_count} not sent" if refused_count else ""
        out.append(f"  Writes ({len(writes)}{tag}):")
        for w in writes[:14]:
            out.append(f"  {trim(w)}")
        if len(writes) > 14:
            out.append(f"    ... +{len(writes) - 14} more")
    if failed:
        out.append(f"  Failed ({sum(failed.values())}):")
        for msg, cnt in failed.most_common(6):
            suffix = f" (x{cnt})" if cnt > 1 else ""
            out.append(f"    {trim(msg)}{suffix}")
    if defaults:
        out.append(f"  Defaults ({len(defaults)}): {'; '.join(trim(d, 70) for d in defaults[:4])}")
    if sound_changes:
        out.append(f"  Sound events: {sound_changes}" + (f" ({len(sound_gone)} gone)" if sound_gone else ""))
    if steps:
        out.append("  Steps / headset moves:")
        for step_name, info in steps.items():
            if step_name == "(before first step)" and not info["moves"] and not info["diffs"] and not info["skipped"]:
                continue
            parts = []
            if info["skipped"]:
                parts.append(f"skipped={', '.join(info['skipped'])}")
            if info["diffs"]:
                parts.append(f"diff={len(info['diffs'])}")
            move_parts = []
            for label, vals in info["moves"].items():
                uniq = list(OrderedDict.fromkeys(vals))
                if len(vals) == 1:
                    move_parts.append(f"{label}={trim(vals[0], 24)}")
                elif len(uniq) <= 3:
                    move_parts.append(f"{label}={'->'.join(trim(v, 16) for v in uniq)} ({len(vals)}x)")
                else:
                    move_parts.append(f"{label}={trim(vals[0], 16)}..{trim(vals[-1], 16)} ({len(vals)}x, {len(uniq)}u)")
            header = f"    [{step_name}]" + (f" ({'; '.join(parts)})" if parts else "")
            out.append(header)
            if move_parts:
                line = "      " + ", ".join(move_parts[:8])
                if len(move_parts) > 8:
                    line += f", +{len(move_parts) - 8} more"
                out.append(line)
            for d in info["diffs"][:4]:
                out.append(f"      diff: {trim(d, 96)}")
            if len(info["diffs"]) > 4:
                out.append(f"      ... +{len(info['diffs']) - 4} more diffs")
    if not out:
        out.append("  (none)")
    return out


def digest_log(lines: list[tuple[int, str]]) -> list[str]:
    groups: OrderedDict[str, dict] = OrderedDict()
    total = 0
    for _, raw in lines:
        text = raw.strip()
        if not text:
            continue
        total += 1
        ts_m = TIMESTAMP_RE.match(text)
        ts = ts_m.group(0).strip() if ts_m else ""
        msg = text[ts_m.end():] if ts_m else text
        entry = groups.get(msg)
        if entry is None:
            groups[msg] = {"count": 1, "first": ts, "last": ts, "diag": bool(DIAG_LOG_RE.search(msg))}
        else:
            entry["count"] += 1
            if ts:
                entry["last"] = ts

    if total == 0:
        return ["  (empty)"]

    ranked = sorted(
        groups.items(),
        key=lambda kv: (0 if kv[1]["diag"] else 1, -kv[1]["count"]),
    )
    out = [f"  {total} lines -> {len(groups)} unique"]
    for msg, info in ranked[:12]:
        span = ""
        if info["first"] and info["last"] and info["first"] != info["last"]:
            span = f" [{info['first'].split()[-1]}..{info['last'].split()[-1]}]"
        elif info["first"]:
            span = f" [{info['first'].split()[-1]}]"
        cnt = f" x{info['count']}" if info["count"] > 1 else ""
        out.append(f"  {trim(msg, 100)}{cnt}{span}")
    if len(ranked) > 12:
        out.append(f"  ... +{len(ranked) - 12} more unique lines (use --log-tail or --grep)")
    return out


def format_digest(path: Path, data: dict) -> str:
    header = data["header"]
    secs = data["sections"]
    start = parse_snapshot(secs.get("At the start", []))
    end = parse_snapshot(secs.get("At the end", []))
    models = detect_models(start["plugged"] + end["plugged"])

    lines: list[str] = []
    lines.append(f"=== {path.name} ===")
    lines.append(f"App: {header.get('App', '?')} | System: {header.get('System', '?')}")
    if "Started" in header or "Ended" in header:
        lines.append(f"Time: {header.get('Started', '?')} -> {header.get('Ended', '(no end snapshot)')}")
    end_status = end["status"] or "(none)"
    lines.append(f"Status: start={start['status'] or '(none)'} | end={end_status}")
    lines.append(
        "Lines: "
        + ", ".join(f"{k}={len(secs.get(k, []))}" for k in ("At the start", "During", "At the end", "App log"))
    )

    lines.append("-- Hardware & sound --")
    model_str = ", ".join(models) if models else "unrecognised"
    lines.append(f"Model: {model_str}")
    if start["plugged"]:
        plugged_uniq = list(OrderedDict.fromkeys(start["plugged"]))
        lines.append("Plugged: " + "; ".join(trim(p, 56) for p in plugged_uniq[:6]))
        if len(plugged_uniq) > 6:
            lines.append(f"  ... +{len(plugged_uniq) - 6} more entries")
    else:
        lines.append("Plugged: (none)")
    if start["slots"] or end["slots"]:
        if start["slots"] == end["slots"]:
            lines.append(f"Slots (unchanged): {len(start['slots'])} lines")
            for s in start["slots"][:4]:
                lines.append(f"  {trim(s, 100)}")
        else:
            lines.append("Slots (changed):")
            for s in start["slots"][:4]:
                lines.append(f"  start: {trim(s, 96)}")
            for s in end["slots"][:4]:
                lines.append(f"  end:   {trim(s, 96)}")
    if start["sound_defaults"]:
        lines.append("Defaults: " + "; ".join(trim(d, 48) for d in start["sound_defaults"][:4]))
    if start["sound_formats"]:
        lines.append("Formats: " + "; ".join(start["sound_formats"]))
    if start["sound_devices"]:
        lines.append(f"Active audio ({len(start['sound_devices'])}): " + "; ".join(trim(d, 48) for d in start["sound_devices"][:3]))

    lines.append("-- Key summary (start) --")
    vals = start["values"]
    for label, keys in KEY_GROUPS:
        present = [f"0x{k}={trim(vals[k][1] or '(empty)', 16)}" for k in keys if k in vals]
        if present:
            lines.append(f"  {label:<13} " + ", ".join(present))
    eq_game = sum(1 for k in vals if len(k) == 4 and k.startswith("12"))
    eq_mic = sum(1 for k in vals if len(k) == 4 and k.startswith("13"))
    if eq_game or eq_mic:
        lines.append(f"  {'EQ keys':<13} game(12xx)={eq_game}, mic(13xx)={eq_mic}")
    unnamed = [(k, v[1]) for k, v in vals.items() if v[0] == "not yet identified"]
    if unnamed:
        sample = ", ".join(f"0x{k}={trim(v or 'empty', 14)}" for k, v in unnamed[:10])
        more = f" (+{len(unnamed) - 10} more)" if len(unnamed) > 10 else ""
        lines.append(f"  Unnamed ({len(unnamed)}): {sample}{more}")
    else:
        lines.append("  Unnamed: 0")

    s_unread = set(start["unread"])
    e_unread = set(end["unread"])
    if s_unread or e_unread:
        lines.append(f"  Could not read (start={len(s_unread)}, end={len(e_unread)}):")
        for u in start["unread"][:6]:
            lines.append(f"    {trim(u, 96)}")
        if len(start["unread"]) > 6:
            lines.append(f"    ... +{len(start['unread']) - 6} more")
        added = sorted(e_unread - s_unread)
        resolved = sorted(s_unread - e_unread)
        if added:
            lines.append("    + end: " + "; ".join(trim(u, 60) for u in added[:4]))
        if resolved:
            lines.append("    - end: " + "; ".join(trim(u, 60) for u in resolved[:4]))

    lines.append("-- During --")
    lines.extend(digest_during(secs.get("During", [])))

    lines.append("-- At the end (deltas) --")
    if not secs.get("At the end"):
        lines.append("  (no end snapshot)")
    else:
        func_deltas = []
        rssi_deltas = []
        for item in end["changed_values"]:
            m = re.match(r"^0x([0-9a-fA-F]+)\s", item)
            if m and m.group(1).lower() in VOLATILE_RSSI:
                rssi_deltas.append(m.group(1).lower())
            else:
                func_deltas.append(item)
        if rssi_deltas:
            lines.append("  RSSI changed: " + ", ".join(f"0x{k}" for k in sorted(set(rssi_deltas))))
        if func_deltas:
            for d in func_deltas[:14]:
                lines.append(f"  {trim(d, 100)}")
            if len(func_deltas) > 14:
                lines.append(f"  ... +{len(func_deltas) - 14} more deltas")
        elif not rssi_deltas:
            lines.append(f"  {end['values_note'] or 'none changed'}")
        if end["plugged"] != start["plugged"]:
            lines.append(f"  Plugged changed: start={len(start['plugged'])}, end={len(end['plugged'])}")
        if end["sound_defaults"] != start["sound_defaults"]:
            lines.append("  End defaults: " + "; ".join(trim(d, 48) for d in end["sound_defaults"][:4]))

    lines.append("-- App log --")
    lines.extend(digest_log(secs.get("App log", [])))
    return "\n".join(lines)


def write_tracker(data: dict, tracker_path: Path, model_name: str | None) -> None:
    header = data["header"]
    app = header.get("App", "")
    system = header.get("System", "")
    start = parse_snapshot(data["sections"].get("At the start", []))
    plugged = start["plugged"]
    vals = start["values"]
    unread = start["unread"]
    unnamed = [(k, v[1]) for k, v in vals.items() if v[0] == "not yet identified"]

    if not model_name:
        detected = detect_models(plugged)
        if detected:
            model_name = detected[0]
        else:
            named = next((re.search(r'"([^"]+)"', line) for line in plugged if '"' in line), None)
            model_name = named.group(1) if named else "New headset"

    tx_pids: list[str] = []
    for line in plugged:
        vid_pids = [m.group(1).upper() for m in re.finditer(r"\b[0-9A-Fa-f]{4}:([0-9A-Fa-f]{4})\b", line)]
        candidates = vid_pids if vid_pids else [m.group(1).upper() for m in PID_RE.finditer(line) if m.group(1).upper() != "10F5"]
        for pid in candidates:
            if pid not in tx_pids:
                tx_pids.append(pid)
    tx_list = ", ".join(f"`{p}`" for p in tx_pids) if tx_pids else "unknown"
    headset_pid = "unknown"
    firmware = "unknown"
    date_str = dt.datetime.now(dt.timezone.utc).strftime("%Y-%m-%d")

    is_linux = bool(re.search(r"Linux|Debian|Ubuntu|Fedora|Nobara|Arch|CachyOS", system, re.IGNORECASE))
    win_col = "Untried" if is_linux else "Seen"
    lin_col = "Seen" if is_linux else "Untried"

    def row_state(keys: tuple[str, ...], label: str | None = None) -> tuple[str, str, str]:
        present = [k for k in keys if k in vals]
        if not present:
            return ("Untried", "Untried", "—")
        key_text = label if label is not None else ", ".join(f"`0x{k}`" for k in present)
        return (win_col, lin_col, key_text)

    battery = row_state(("240",), "`0x240`")
    volume = row_state(("2a0", "260"))
    shh = row_state(("720", "730", "740", "800", "810", "820"))
    mic = row_state(("600", "610"), "`0x600`, `0x610`")
    eq = row_state(("1210", "1220"), "`0x1210`–`0x12B0`")
    mic_eq = row_state(("1310", "1320"), "`0x1310`–`0x13B0`")
    shutoff = row_state(("280",), "`0x280`")

    lines = [
        f"# {model_name}",
        "",
        f"Draft tracker generated from a recording on {date_str}. In test build only until confirmed.",
        "",
        f"- **Hardware:** transmitter {tx_list}; headset `{headset_pid}`; firmware {firmware}.",
        "- **Turtle Beach's feature list:** <link to the Swarm II article>.",
        f"- **Testers:** <Windows tester, Linux tester ({system})>, on <GitHub issue link>.",
        "- **Latest test build:** none yet.",
        "",
        "## Connection",
        "",
        "| System | Neap connects | How sure | Next |",
        "|---|---|---|---|",
        "| Windows | Unknown | Untried | Needs a Windows recording. |",
        f"| Linux | Unknown | {'Seen' if is_linux else 'Untried'} | Confirm reads and writes in a test build. |",
        "",
        "## Features",
        "",
        "### Audio",
        "",
        "| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |",
        "|---|---|---|---|---|---|---|---|",
        f"| Master volume | Unknown | Yes | Hidden | {volume[0]} | {volume[1]} | {volume[2]} | Confirm which key mirrors system volume. |",
        f"| Superhuman Hearing | Unknown | Unknown | Hidden | {shh[0]} | {shh[1]} | {shh[2]} | Confirm keys and ear test. |",
        "",
        "### Microphone",
        "",
        "| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |",
        "|---|---|---|---|---|---|---|---|",
        f"| Microphone mute and level | Unknown | Yes | Hidden | {mic[0]} | {mic[1]} | {mic[2]} | Confirm mute switch and level. |",
        "",
        "### Equaliser",
        "",
        "| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |",
        "|---|---|---|---|---|---|---|---|",
        f"| Game equaliser | Unknown | Yes | Hidden | {eq[0]} | {eq[1]} | {eq[2]} | Confirm presets and bands. |",
        f"| Mic equaliser | Unknown | Yes | Hidden | {mic_eq[0]} | {mic_eq[1]} | {mic_eq[2]} | Confirm presets and bands. |",
        "",
        "### Additional settings",
        "",
        "| Feature | Turtle Beach | Neap can | Neap | Windows | Linux | Keys | Next |",
        "|---|---|---|---|---|---|---|---|",
        f"| Battery level | Unknown | Yes | Hidden | {battery[0]} | {battery[1]} | {battery[2]} | Confirm battery percentage. |",
        f"| Auto shut-off | Unknown | Yes | Hidden | {shutoff[0]} | {shutoff[1]} | {shutoff[2]} | Confirm values. |",
        "",
        "## Problems",
        "",
        "| Problem | Found in | Status | Next |",
        "|---|---|---|---|",
        "",
        "## Next",
        "",
        f"- [ ] Confirm the Swarm II feature list for {model_name}.",
        f"- [ ] Resolve unnamed keys ({len(unnamed)} seen) and unanswered groups ({len(unread)} listed).",
        "- [ ] Add model behind `TestBuildOnly = true` and publish a four-number test build.",
        "",
        "## Evidence",
        "",
        f"- {date_str} — Recording from {app} on {system}: {len(vals)} values read ({len(unnamed)} unnamed), {len(unread)} unread items.",
    ]

    tracker_path.parent.mkdir(parents=True, exist_ok=True)
    tracker_path.write_text("\n".join(lines) + "\n", encoding="utf-8")
    print(f"\nDraft tracker written to {tracker_path}")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("files", nargs="+", help="One or more Neap recording files")
    parser.add_argument("--grep", metavar="PATTERN", help="Show lines matching regex across sections")
    parser.add_argument("--log-tail", type=int, metavar="N", help="Show the last N lines of == App log ==")
    parser.add_argument("--write-tracker", type=Path, metavar="PATH", help="Write a draft headset tracker markdown file (single input file only)")
    parser.add_argument("--model-name", metavar="NAME", help="Optional model name for --write-tracker")
    args = parser.parse_args()

    if args.write_tracker is not None and len(args.files) != 1:
        print("error: --write-tracker requires exactly one input recording file", file=sys.stderr)
        return 2

    pattern = None
    if args.grep:
        try:
            pattern = re.compile(args.grep, re.IGNORECASE)
        except re.error as exc:
            print(f"error: invalid --grep regex: {exc}", file=sys.stderr)
            return 2

    rc = 0
    for idx, raw_path in enumerate(args.files):
        path = Path(raw_path)
        if not path.is_file():
            print(f"error: file not found: {path}", file=sys.stderr)
            rc = 1
            continue
        text = path.read_text(encoding="utf-8", errors="replace")
        data = parse_recording(text)
        if idx > 0:
            print()
        if pattern is None and args.log_tail is None:
            print(format_digest(path, data))
        else:
            print(f"=== {path.name} ===")
            if pattern is not None:
                hits = 0
                for sec_name, sec_lines in data["sections"].items():
                    for lineno, line in sec_lines:
                        if pattern.search(line):
                            print(f"[{sec_name}:{lineno}] {line}")
                            hits += 1
                print(f"({hits} match(es))")
            if args.log_tail is not None:
                log_lines = [line for _, line in data["sections"].get("App log", []) if line.strip()]
                n = max(0, args.log_tail)
                tail = log_lines[-n:] if n else []
                print(f"-- App log tail ({len(tail)} of {len(log_lines)}) --")
                for line in tail:
                    print(line)
        if args.write_tracker is not None:
            write_tracker(data, args.write_tracker, args.model_name)
    return rc


if __name__ == "__main__":
    raise SystemExit(main())
