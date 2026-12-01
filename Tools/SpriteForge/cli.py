"""SpriteForge command line: grid/palette cleanup of existing frames or sheets (no ComfyUI).

python Tools/SpriteForge/cli.py clean (--frames DIR | --sheet PNG --count N) --grid G
       --name NAME --out DIR [--palette PNG] [--max-colors 64] [--background RRGGBB]
       [--fps 12] [--despeckle 0.035] [--loop] [--no-aseprite]
"""
import argparse
from pathlib import Path
import sys

import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))

from spriteforge.aseprite import build_aseprite, find_aseprite  # noqa: E402
from spriteforge.canvas import CanvasPlan  # noqa: E402
from spriteforge.clean import clean_frame, diagnose, validate_frame  # noqa: E402
from spriteforge.export import make_output_dir, validate_name, write_outputs  # noqa: E402
from spriteforge.palette import extract_palette, pick_background  # noqa: E402


def _parse_hex(text: str) -> tuple[int, int, int]:
    text = text.lstrip("#")
    if len(text) != 6:
        raise ValueError("--background must be RRGGBB")
    return tuple(int(text[i:i + 2], 16) for i in (0, 2, 4))


def _load_images(args) -> list[Image.Image]:
    if args.frames:
        files = sorted(Path(args.frames).glob("*.png"))
        if not files:
            raise ValueError(f"No PNG frames in {args.frames}")
        return [Image.open(f) for f in files]
    sheet = Image.open(args.sheet)
    if args.count < 1 or sheet.width % args.count:
        raise ValueError(f"Sheet width {sheet.width} is not divisible by --count {args.count}")
    w = sheet.width // args.count
    return [sheet.crop((i * w, 0, (i + 1) * w, sheet.height)) for i in range(args.count)]


def _has_alpha(img: Image.Image) -> bool:
    return img.mode in ("RGBA", "LA", "PA") or (img.mode == "P" and "transparency" in img.info)


def clean_command(args) -> Path:
    name = validate_name(args.name)
    images = _load_images(args)
    size = images[0].size
    if any(im.size != size for im in images):
        raise ValueError("All frames must have the same size")
    w, h = size
    if args.grid < 1 or w % args.grid or h % args.grid:
        raise ValueError(f"Frame size {w}x{h} is not divisible by --grid {args.grid}")
    plan = CanvasPlan(w // args.grid, h // args.grid, args.grid, w, h, ())
    if all(_has_alpha(im) for im in images):
        rgba = [np.asarray(im.convert("RGBA")) for im in images]
        background = None
    else:
        rgb = [np.asarray(im.convert("RGB")) for im in images]
        background = _parse_hex(args.background) if args.background else tuple(int(v) for v in rgb[0][0, 0])
        rgba = [np.dstack([c, np.where((c == background).all(-1), 0, 255).astype(np.uint8)]) for c in rgb]
    source = [np.asarray(Image.open(args.palette).convert("RGBA"))] if args.palette else rgba
    palette = extract_palette(source, args.max_colors)
    if len(palette) == 0:
        raise ValueError("No opaque pixels to build a palette from")
    if background is None:
        background, _ = pick_background(palette)
    canvases = []
    for im in rgba:
        c = np.empty(im.shape[:2] + (3,), np.uint8)
        c[:] = background
        opaque = im[..., 3] >= 128
        c[opaque] = im[..., :3][opaque]
        canvases.append(c)
    frames = [clean_frame(c, plan, palette, background, args.despeckle) for c in canvases]
    for f in frames:
        validate_frame(f, palette)
    out_dir = make_output_dir(Path(args.out), name)
    manifest = {"version": 1, "tool": "cli clean", "name": name,
                "settings": {"grid": args.grid, "frame": [plan.frame_w, plan.frame_h], "fps": args.fps,
                             "max_colors": args.max_colors, "despeckle": args.despeckle, "loop": args.loop},
                "palette": ["%02x%02x%02x" % tuple(int(v) for v in c) for c in palette],
                "background": "%02x%02x%02x" % background,
                "diagnostics": diagnose(frames, [0])}
    written = write_outputs(out_dir, name, frames, canvases, None, manifest)
    if not args.no_aseprite:
        exe = find_aseprite()
        if exe is None:
            raise ValueError("Aseprite를 찾을 수 없습니다 (SPRITEFORGE_ASEPRITE 환경변수로 지정하거나 --no-aseprite)")
        build_aseprite(exe, written["frame_files"], out_dir / f"{name}.aseprite", args.fps, name, palette, args.loop)
    return out_dir


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(prog="spriteforge")
    sub = parser.add_subparsers(dest="command", required=True)
    clean = sub.add_parser("clean", help="grid/palette cleanup of existing frames")
    source = clean.add_mutually_exclusive_group(required=True)
    source.add_argument("--frames", help="folder of same-size PNG frames")
    source.add_argument("--sheet", help="horizontal sheet PNG")
    clean.add_argument("--count", type=int, default=0, help="frames in --sheet")
    clean.add_argument("--grid", type=int, required=True, help="pixels per dot in the input")
    clean.add_argument("--name", required=True)
    clean.add_argument("--out", required=True, help="base folder; output goes to <out>/SpriteForge/<name>_<time>")
    clean.add_argument("--palette", help="image whose opaque colors form the palette")
    clean.add_argument("--max-colors", type=int, default=64)
    clean.add_argument("--background", help="RRGGBB background of RGB input (default: top-left pixel)")
    clean.add_argument("--fps", type=int, default=12)
    clean.add_argument("--despeckle", type=float, default=0.035)
    clean.add_argument("--loop", action="store_true", help="Aseprite tag repeats forever")
    clean.add_argument("--no-aseprite", action="store_true")
    args = parser.parse_args(argv)
    try:
        out_dir = clean_command(args)
    except (ValueError, FileNotFoundError, RuntimeError) as e:
        print(f"error: {e}", file=sys.stderr)
        return 1
    print(out_dir)
    return 0


if __name__ == "__main__":
    sys.exit(main())
