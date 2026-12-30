#!/usr/bin/env python3
"""Combine a directory or list of PNG screenshots into one tiled contact sheet."""

from __future__ import annotations

import argparse
from collections import Counter
from pathlib import Path
import sys

BG_COLOUR = (0x1E, 0x1E, 0x22)
BORDER_COLOUR = (0x3A, 0x3A, 0x42)
LABEL_COLOUR = (0xF2, 0xF2, 0xF4)
PADDING = 16
LABEL_HEIGHT = 28


def fail(message: str) -> None:
    print(f"error: {message}", file=sys.stderr)
    sys.exit(1)


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description="Stitch PNG screenshots into a single tiled contact-sheet PNG."
    )
    parser.add_argument(
        "inputs",
        nargs="+",
        help="One or more directories containing PNGs or explicit PNG file paths.",
    )
    parser.add_argument(
        "--out",
        default=None,
        help="Output PNG path (defaults to <dir>/contact-sheet.png for one directory, else contact-sheet.png).",
    )
    parser.add_argument(
        "--cols",
        type=int,
        default=3,
        help="Number of columns in the grid (default: 3).",
    )
    parser.add_argument(
        "--thumb-width",
        type=int,
        default=640,
        help="Width of each tile in pixels (default: 640).",
    )
    return parser.parse_args()


def resolve_output_path(args: argparse.Namespace) -> Path:
    if args.out is not None:
        return Path(args.out)
    if len(args.inputs) == 1:
        single = Path(args.inputs[0])
        if single.is_dir():
            return single / "contact-sheet.png"
    return Path("contact-sheet.png")


def collect_pngs(raw_inputs: list[str], out_path: Path) -> list[Path]:
    out_resolved = out_path.resolve()
    seen: set[Path] = set()
    files: list[Path] = []

    for raw in raw_inputs:
        path = Path(raw)
        if not path.exists():
            fail(f"Path not found: {raw}")
        if path.is_dir():
            entries = sorted(
                (p for p in path.iterdir() if p.is_file() and p.suffix.lower() == ".png"),
                key=lambda p: p.name.lower(),
            )
            for entry in entries:
                resolved = entry.resolve()
                if resolved == out_resolved or resolved in seen:
                    continue
                seen.add(resolved)
                files.append(entry)
        elif path.is_file():
            if path.suffix.lower() != ".png":
                fail(f"Not a PNG file: {raw}")
            resolved = path.resolve()
            if resolved not in seen:
                seen.add(resolved)
                files.append(path)
        else:
            fail(f"Unsupported path: {raw}")

    if not files:
        fail("No PNG files found.")
    return files


def build_labels(paths: list[Path]) -> list[str]:
    counts = Counter(p.name for p in paths)
    labels: list[str] = []
    for p in paths:
        if counts[p.name] > 1 and p.parent.name:
            labels.append(f"{p.parent.name}/{p.name}")
        else:
            labels.append(p.name)
    return labels


def truncate_label(draw, text: str, font, max_width: int) -> str:
    if draw.textlength(text, font=font) <= max_width:
        return text
    ellipsis = "..."
    if draw.textlength(ellipsis, font=font) >= max_width:
        return ellipsis
    trimmed = text
    while trimmed and draw.textlength(trimmed + ellipsis, font=font) > max_width:
        trimmed = trimmed[:-1]
    return trimmed + ellipsis


def main() -> None:
    args = parse_args()

    if args.cols < 1:
        fail("--cols must be at least 1.")
    if args.thumb_width < 1:
        fail("--thumb-width must be at least 1.")

    try:
        from PIL import Image, ImageDraw, ImageFont
    except ImportError:
        fail("Pillow is required (install with: python3 -m pip install pillow).")

    out_path = resolve_output_path(args)
    png_paths = collect_pngs(args.inputs, out_path)
    labels = build_labels(png_paths)

    resample = getattr(getattr(Image, "Resampling", Image), "LANCZOS")
    try:
        font = ImageFont.load_default(size=15)
    except TypeError:
        font = ImageFont.load_default()

    tiles = []
    for path, label in zip(png_paths, labels):
        try:
            with Image.open(path) as img:
                img.load()
                if img.width < 1 or img.height < 1:
                    fail(f"Empty image dimensions: {path}")
                if img.mode in ("RGBA", "LA") or (
                    img.mode == "P" and "transparency" in img.info
                ):
                    rgba = img.convert("RGBA")
                    bg = Image.new("RGBA", rgba.size, BG_COLOUR + (255,))
                    rgb = Image.alpha_composite(bg, rgba).convert("RGB")
                elif img.mode != "RGB":
                    rgb = img.convert("RGB")
                else:
                    rgb = img.copy()
        except OSError as exc:
            fail(f"Cannot read image {path}: {exc}")

        scale = args.thumb_width / rgb.width
        thumb_height = max(1, round(rgb.height * scale))
        thumb = rgb.resize((args.thumb_width, thumb_height), resample)
        tiles.append((label, thumb))

    cols = min(args.cols, len(tiles))
    rows = [tiles[i : i + cols] for i in range(0, len(tiles), cols)]
    row_heights = [max(thumb.height for _, thumb in row) for row in rows]

    canvas_width = PADDING + cols * (args.thumb_width + PADDING)
    canvas_height = PADDING + sum(
        LABEL_HEIGHT + height + PADDING for height in row_heights
    )

    sheet = Image.new("RGB", (canvas_width, canvas_height), BG_COLOUR)
    draw = ImageDraw.Draw(sheet)

    y = PADDING
    for row, row_height in zip(rows, row_heights):
        for col_index, (label, thumb) in enumerate(row):
            x = PADDING + col_index * (args.thumb_width + PADDING)
            shown_label = truncate_label(draw, label, font, args.thumb_width)
            draw.text((x, y + 4), shown_label, fill=LABEL_COLOUR, font=font)

            tile_y = y + LABEL_HEIGHT
            sheet.paste(thumb, (x, tile_y))
            draw.rectangle(
                (x, tile_y, x + thumb.width - 1, tile_y + thumb.height - 1),
                outline=BORDER_COLOUR,
            )
        y += LABEL_HEIGHT + row_height + PADDING

    try:
        out_path.parent.mkdir(parents=True, exist_ok=True)
        sheet.save(out_path, format="PNG")
    except OSError as exc:
        fail(f"Cannot write output {out_path}: {exc}")

    print(f"Wrote {out_path} ({len(tiles)} images, {canvas_width}x{canvas_height})")


if __name__ == "__main__":
    main()
