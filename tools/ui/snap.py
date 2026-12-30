#!/usr/bin/env python3
"""Capture Neap pretend-mode page screenshots across themes in parallel and stitch a contact sheet."""

from __future__ import annotations

import argparse
import concurrent.futures
import os
import shlex
import shutil
import subprocess
import sys
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent.parent
CONTACT_SHEET = Path(__file__).resolve().parent / "contact-sheet.py"

ALL_PAGES = ["home", "audio", "equaliser", "parametric", "controls", "profiles", "device", "settings"]
THEME_FLAGS = {
    "dark": ["--dark"],
    "light": ["--light"],
    "contrast": ["--dark", "--highcontrast"],
}


def resolve_exe(explicit: str | None) -> Path:
    if explicit:
        path = Path(explicit)
        if not path.is_file():
            raise FileNotFoundError(f"Executable not found: {path}")
        return path
    if sys.platform.startswith("win"):
        candidates = [
            ROOT / "src" / "Neap.Desktop" / "bin" / "Release" / "net10.0-windows10.0.19041.0" / "win-x64" / "publish" / "Neap.Desktop.exe",
        ]
    else:
        candidates = [
            ROOT / "src" / "Neap.Desktop" / "bin" / "Release" / "net10.0" / "Neap.Desktop",
            ROOT / "src" / "Neap.Desktop" / "bin" / "Release" / "net10.0" / "linux-x64" / "publish" / "Neap.Desktop",
        ]
    for candidate in candidates:
        if candidate.is_file():
            return candidate
    searched = ", ".join(str(c) for c in candidates)
    raise FileNotFoundError(f"Built Neap.Desktop executable not found. Build or publish first. Checked: {searched}")


def parse_csv(raw: str, valid: list[str] | None, label: str, allow_all: bool = False) -> list[str]:
    text = raw.strip()
    if allow_all and text.lower() == "all":
        return list(ALL_PAGES)
    items = [part.strip().lower() for part in text.split(",") if part.strip()]
    if not items:
        raise ValueError(f"--{label} must contain at least one value")
    if valid is not None:
        bad = [item for item in items if item not in valid]
        if bad:
            raise ValueError(f"Unknown {label}: {', '.join(bad)} (valid: {', '.join(valid)})")
    # Preserve order while deduplicating.
    return list(dict.fromkeys(items))


def page_args(page: str) -> list[str]:
    if page == "parametric":
        return ["--page", "equaliser", "--parametric", "--wired"]
    return ["--page", page]


def capture_one(
    exe: Path,
    page: str,
    theme: str,
    out_file: Path,
    wait_seconds: int,
    more_flags: list[str],
    folder_prefix: str,
    xvfb: str | None,
) -> tuple[str, str, bool, Path, float, str]:
    out_file.unlink(missing_ok=True)
    env = dict(os.environ)
    # Pretend.Separate accepts only a plain folder name, never a path.
    folder_name = f"{folder_prefix}-{page}-{theme}"
    env["NEAP_PRETEND_FOLDER"] = folder_name
    linux_pretend_dir: Path | None = None
    if not sys.platform.startswith("win"):
        xdg_data = os.environ.get("XDG_DATA_HOME")
        data_root = Path(xdg_data) if xdg_data else (Path.home() / ".local" / "share")
        linux_pretend_dir = data_root / "Neap" / folder_name

    cmd = []
    if xvfb is not None:
        cmd.extend([xvfb, "-a"])
    cmd.extend([str(exe), "--pretend", "--behind"])
    cmd.extend(page_args(page))
    cmd.extend(THEME_FLAGS[theme])
    cmd.extend(more_flags)
    cmd.extend(["--wait", str(wait_seconds), "--snapshot", str(out_file)])

    started = time.monotonic()
    try:
        try:
            proc = subprocess.run(
                cmd,
                cwd=ROOT,
                env=env,
                capture_output=True,
                text=True,
                timeout=max(90, wait_seconds + 60),
                check=False,
            )
        except subprocess.TimeoutExpired:
            elapsed = time.monotonic() - started
            return (page, theme, False, out_file, elapsed, "timed out")

        elapsed = time.monotonic() - started
        if out_file.is_file() and out_file.stat().st_size > 0:
            return (page, theme, True, out_file, elapsed, "")
        detail = (proc.stderr or proc.stdout).strip().splitlines()
        msg = detail[-1] if detail else f"exit {proc.returncode}, no picture written"
        return (page, theme, False, out_file, elapsed, msg)
    finally:
        if linux_pretend_dir is not None and linux_pretend_dir.exists():
            shutil.rmtree(linux_pretend_dir, ignore_errors=True)


def main() -> int:
    default_wait = 8
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--pages", required=True, help="Comma-separated page names or 'all'")
    parser.add_argument("--themes", default="dark,light,contrast", help="Comma-separated themes: dark,light,contrast")
    parser.add_argument("--out", type=Path, default=ROOT / "TestResults" / "ui" / "snap", help="Output folder")
    parser.add_argument("--wait", type=int, default=default_wait, help=f"Settle seconds before snapshot (default: {default_wait})")
    parser.add_argument("--exe", default=None, help="Explicit path to Neap.Desktop executable")
    parser.add_argument("--jobs", type=int, default=3, help="Maximum concurrent captures (default: 3)")
    parser.add_argument("--sheet", type=Path, default=None, help="Contact-sheet output path (default: <out>/contact-sheet.png)")
    parser.add_argument("--no-sheet", action="store_true", help="Do not generate a contact sheet")
    parser.add_argument("--cols", type=int, default=3, help="Contact-sheet columns (default: 3)")
    parser.add_argument("--thumb-width", type=int, default=640, help="Contact-sheet tile width (default: 640)")
    parser.add_argument("--folder", default="PretendSnap", help="NEAP_PRETEND_FOLDER prefix on Windows")
    parser.add_argument(
        "--more",
        action="append",
        default=[],
        help="Extra app flags, e.g. --more='--scrolled end' (repeatable)",
    )
    args = parser.parse_args()

    try:
        pages = parse_csv(args.pages, None, "pages", allow_all=True)
        themes = parse_csv(args.themes, list(THEME_FLAGS), "themes")
        exe = resolve_exe(args.exe)
    except (ValueError, FileNotFoundError) as exc:
        print(f"error: {exc}", file=sys.stderr)
        return 1

    if args.jobs < 1:
        print("error: --jobs must be at least 1", file=sys.stderr)
        return 2

    xvfb: str | None = None
    if not sys.platform.startswith("win"):
        xvfb = shutil.which("xvfb-run")
        if xvfb is None:
            print("error: xvfb-run is required on Linux for headless snapshots", file=sys.stderr)
            return 1

    more_flags: list[str] = []
    for entry in args.more:
        more_flags.extend(shlex.split(entry))

    out_dir = args.out.resolve()
    out_dir.mkdir(parents=True, exist_ok=True)
    sheet_path = (args.sheet.resolve() if args.sheet else out_dir / "contact-sheet.png")

    tasks = [(page, theme, out_dir / f"{page}-{theme}.png") for page in pages for theme in themes]
    results: list[tuple[str, str, bool, Path, float, str]] = []
    with concurrent.futures.ThreadPoolExecutor(max_workers=min(args.jobs, len(tasks))) as pool:
        future_map = [
            pool.submit(capture_one, exe, page, theme, out_file, args.wait, more_flags, args.folder, xvfb)
            for page, theme, out_file in tasks
        ]
        for fut in future_map:
            results.append(fut.result())

    succeeded: list[Path] = []
    failed = 0
    for page, theme, ok, out_file, elapsed, msg in results:
        if ok:
            succeeded.append(out_file)
            print(f"ok    {page}-{theme} ({elapsed:.1f}s) -> {out_file}")
        else:
            failed += 1
            print(f"FAIL  {page}-{theme} ({elapsed:.1f}s): {msg}", file=sys.stderr)

    if not args.no_sheet and len(succeeded) >= 2:
        cmd = [
            sys.executable,
            str(CONTACT_SHEET),
            *[str(p) for p in succeeded],
            "--out",
            str(sheet_path),
            "--cols",
            str(args.cols),
            "--thumb-width",
            str(args.thumb_width),
        ]
        sheet_proc = subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True, check=False)
        if sheet_proc.returncode == 0:
            print(f"sheet {sheet_path}")
        else:
            print(f"FAIL  contact-sheet: {(sheet_proc.stderr or sheet_proc.stdout).strip()}", file=sys.stderr)
            failed += 1

    return 1 if failed else 0


if __name__ == "__main__":
    raise SystemExit(main())
