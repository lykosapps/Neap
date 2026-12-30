#!/usr/bin/env python3
"""Prepare docs for a four-number test build or ship a tagged test build end to end."""

from __future__ import annotations

import argparse
import datetime as dt
import json
import re
import subprocess
import sys
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
RELEASE_CHECK = ROOT / "tools" / "release-check.py"


def validate_test_version(version: str) -> str:
    m = re.match(r"^(\d+)\.(\d+)\.(\d+)\.(\d+)$", version)
    if not m or int(m.group(4)) <= 0:
        raise ValueError(f"Expected four-number test-build version with revision > 0, got {version!r}")
    return version


def format_utc_date() -> str:
    now = dt.datetime.now(dt.timezone.utc)
    return f"{now.day} {now.strftime('%B %Y')}"


def normalize_slug(raw: str) -> str:
    slug = raw.strip().replace("\\", "/")
    if slug.startswith("docs/headsets/"):
        slug = slug[len("docs/headsets/") :]
    if slug.endswith(".md"):
        slug = slug[: -len(".md")]
    return slug.strip("/")


def update_tracker(path: Path, version: str, published_date: str) -> str:
    text = path.read_text(encoding="utf-8")
    title_match = re.search(r"^#\s+(.+)$", text, flags=re.MULTILINE)
    title = title_match.group(1).strip() if title_match else path.stem

    line_re = re.compile(
        r"^(- \*\*Latest test build:\*\*\s+)(?:`[^`]+`, published \d{1,2} [A-Za-z]+ \d{4}|[^(\n.]+)",
        flags=re.MULTILINE,
    )
    if not line_re.search(text):
        raise RuntimeError(f"No '- **Latest test build:**' line found in {path}")
    updated = line_re.sub(
        rf"\1`{version}`, published {published_date}",
        text,
        count=1,
    )
    path.write_text(updated, encoding="utf-8")
    return title


def update_readme(version: str, targets: list[tuple[str, str]]) -> None:
    readme_path = ROOT / "README.md"
    lines = readme_path.read_text(encoding="utf-8").splitlines(keepends=True)

    for slug, title in targets:
        doc_ref = f"docs/headsets/{slug}.md"
        matched_idx = None
        for idx, line in enumerate(lines):
            if not line.lstrip().startswith("|"):
                continue
            if doc_ref in line:
                matched_idx = idx
                break
        if matched_idx is None:
            for idx, line in enumerate(lines):
                if line.lstrip().startswith("|") and title.lower() in line.split("|", 2)[1].lower():
                    matched_idx = idx
                    break
        if matched_idx is None:
            print(f"warning: no README.md row found for {slug} ({title})", file=sys.stderr)
            continue

        row = lines[matched_idx]
        new_row = re.sub(r"releases/tag/v\d+\.\d+\.\d+\.\d+", f"releases/tag/v{version}", row)
        new_row = re.sub(r"\[test build \d+\.\d+\.\d+\.\d+\]", f"[test build {version}]", new_row)
        new_row = re.sub(r"\(`\d+\.\d+\.\d+\.\d+`\)", f"(`{version}`)", new_row)
        if new_row == row:
            print(f"warning: README.md row for {slug} had no matching test-build version link to update", file=sys.stderr)
        else:
            lines[matched_idx] = new_row
            print(f"ok    updated README.md row for {slug} -> {version}")

    readme_path.write_text("".join(lines), encoding="utf-8")


def run(cmd: list[str], *, check: bool = True) -> subprocess.CompletedProcess[str]:
    return subprocess.run(cmd, cwd=ROOT, check=check)


def cmd_prepare(version: str, headsets_csv: str) -> int:
    slugs = [normalize_slug(s) for s in headsets_csv.split(",") if s.strip()]
    if not slugs:
        print("error: --headsets must specify at least one headset tracker slug", file=sys.stderr)
        return 2

    published_date = format_utc_date()
    targets: list[tuple[str, str]] = []
    for slug in slugs:
        tracker = ROOT / "docs" / "headsets" / f"{slug}.md"
        if not tracker.is_file():
            print(f"error: headset tracker not found: {tracker}", file=sys.stderr)
            return 1
        title = update_tracker(tracker, version, published_date)
        targets.append((slug, title))
        print(f"ok    updated {tracker.relative_to(ROOT)} -> {version} ({published_date})")

    update_readme(version, targets)

    res = run([sys.executable, str(RELEASE_CHECK), "--test-build", version, "--allow-dirty"], check=False)
    return res.returncode


def wait_for_release_run(tag: str, head_sha: str, timeout_s: int = 60) -> int | None:
    deadline = time.monotonic() + timeout_s
    while time.monotonic() < deadline:
        proc = subprocess.run(
            [
                "gh",
                "run",
                "list",
                "--workflow",
                "release.yml",
                "--event",
                "push",
                "--limit",
                "10",
                "--json",
                "databaseId,headBranch,headSha,status",
            ],
            cwd=ROOT,
            capture_output=True,
            text=True,
        )
        if proc.returncode == 0 and proc.stdout.strip():
            runs = json.loads(proc.stdout)
            for item in runs:
                if item.get("headBranch") == tag or item.get("headSha") == head_sha:
                    return int(item["databaseId"])
        time.sleep(3)
    return None


def cmd_ship(version: str, issue: int | None, comment_file: Path | None) -> int:
    if (issue is None) != (comment_file is None):
        print("error: --issue and --comment-file must be provided together", file=sys.stderr)
        return 2
    if comment_file is not None and not comment_file.is_file():
        print(f"error: comment file not found: {comment_file}", file=sys.stderr)
        return 1

    check = run([sys.executable, str(RELEASE_CHECK), "--test-build", version], check=False)
    if check.returncode != 0:
        print("FAIL  release-check.py failed; refusing to push or tag.", file=sys.stderr)
        return check.returncode

    tag = f"v{version}"
    head_sha = subprocess.check_output(["git", "-C", str(ROOT), "rev-parse", "HEAD"], text=True).strip()

    chain = f"git push origin main && git tag {tag} && git push origin {tag}"
    push_res = subprocess.run(["sh", "-c", chain], cwd=ROOT)
    if push_res.returncode != 0:
        print("FAIL  push/tag step failed.", file=sys.stderr)
        return push_res.returncode

    run_id = wait_for_release_run(tag, head_sha)
    if run_id is None:
        print(f"FAIL  Release workflow run for {tag} did not appear within 60s.", file=sys.stderr)
        return 1

    watch = run(["gh", "run", "watch", str(run_id), "--exit-status"], check=False)
    if watch.returncode != 0:
        print(f"FAIL  Release workflow run {run_id} failed.", file=sys.stderr)
        return watch.returncode

    if issue is not None and comment_file is not None:
        comment = run(["gh", "issue", "comment", str(issue), "--body-file", str(comment_file)], check=False)
        if comment.returncode != 0:
            print(f"FAIL  posting comment to issue #{issue} failed.", file=sys.stderr)
            return comment.returncode

    print(f"ok    shipped {tag} (workflow run {run_id})")
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--prepare", metavar="X.Y.Z.N", help="Update README.md and headset trackers, then run release-check")
    mode.add_argument("--ship", metavar="X.Y.Z.N", help="Run release-check, push main, tag, watch Release workflow, and comment")
    parser.add_argument("--headsets", metavar="CSV", help="Comma-separated docs/headsets slugs for --prepare")
    parser.add_argument("--issue", type=int, metavar="N", help="Optional GitHub issue number to comment on after --ship")
    parser.add_argument("--comment-file", type=Path, metavar="PATH", help="Optional markdown file for the issue comment")
    args = parser.parse_args()

    try:
        version = validate_test_version(args.prepare or args.ship)
    except ValueError as exc:
        print(f"error: {exc}", file=sys.stderr)
        return 2

    if args.prepare:
        if not args.headsets:
            print("error: --prepare requires --headsets <csv>", file=sys.stderr)
            return 2
        return cmd_prepare(version, args.headsets)

    return cmd_ship(version, args.issue, args.comment_file)


if __name__ == "__main__":
    raise SystemExit(main())
