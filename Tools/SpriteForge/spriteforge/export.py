"""Output folder layout: horizontal sheet, numbered frames, raw frames, manifest."""
from datetime import datetime
import json
from pathlib import Path
import re

import numpy as np
from PIL import Image

_NAME = re.compile(r"[A-Za-z0-9_-]{1,80}", re.ASCII)


def validate_name(name: str) -> str:
    if not isinstance(name, str) or not _NAME.fullmatch(name):
        raise ValueError("name은 ASCII 영숫자, _, - 로 1~80자여야 합니다")
    return name


def make_output_dir(base: Path, name: str, now: datetime | None = None) -> Path:
    """base/SpriteForge/<name>_<YYYYMMDD_HHMMSS>[_N]; never reuses an existing folder."""
    validate_name(name)
    stem = f"{name}_{(now or datetime.now()):%Y%m%d_%H%M%S}"
    root = Path(base) / "SpriteForge"
    path, n = root / stem, 2
    while path.exists():
        path, n = root / f"{stem}_{n}", n + 1
    path.mkdir(parents=True)
    return path


def write_outputs(out_dir: Path, name: str, frames: list[np.ndarray], raw: list[np.ndarray],
                  stitched: np.ndarray | None, manifest: dict) -> dict:
    validate_name(name)
    out_dir = Path(out_dir)
    if not frames:
        raise ValueError("No frames to write")
    digits = 2 if len(frames) < 100 else 3
    frames_dir, raw_dir = out_dir / "frames", out_dir / "raw"
    frames_dir.mkdir(parents=True, exist_ok=True)
    raw_dir.mkdir(parents=True, exist_ok=True)
    sheet = out_dir / f"{name}_sheet.png"
    Image.fromarray(np.concatenate([np.asarray(f, np.uint8) for f in frames], axis=1), "RGBA").save(sheet)
    frame_files = []
    for i, f in enumerate(frames):
        p = frames_dir / f"{name}-{i:0{digits}d}.png"
        Image.fromarray(np.asarray(f, np.uint8), "RGBA").save(p)
        frame_files.append(p)
    for i, r in enumerate(raw):
        Image.fromarray(np.asarray(r, np.uint8)).save(raw_dir / f"{name}-raw-{i:0{digits}d}.png")
    if stitched is not None and len(stitched):
        images = [Image.fromarray(np.asarray(f, np.uint8)) for f in stitched]
        images[0].save(raw_dir / f"{name}_stitched.webp", save_all=True, append_images=images[1:],
                       duration=62, loop=0, lossless=True)
    manifest_path = out_dir / "manifest.json"
    manifest_path.write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8")
    return {"sheet": sheet, "frames_dir": frames_dir, "raw_dir": raw_dir,
            "manifest": manifest_path, "frame_files": frame_files}
