"""Write one finished run: output folder, manifest, .aseprite, optional Aseprite launch."""
from dataclasses import asdict, is_dataclass
from datetime import datetime
from pathlib import Path
from typing import Callable

import numpy as np

from . import aseprite
from .export import make_output_dir, validate_name, write_outputs
from .pipeline import Prepared


def _hex(color) -> str:
    return "%02x%02x%02x" % tuple(int(v) for v in color)


def export_result(prepared: Prepared, frames: list[np.ndarray], picked: list[np.ndarray],
                  stitched: np.ndarray | None, picks: list, diagnostics: list, motion: dict, *,
                  name: str, fps: int, out_base: Path, exe: Path, open_after: bool,
                  launcher: Callable[[Path, Path], None] = aseprite.open_in_aseprite,
                  prompt: dict | None = None, comfy_version: str | None = None,
                  models: list[str] | None = None) -> tuple[Path, dict]:
    validate_name(name)
    out_dir = make_output_dir(Path(out_base), name)
    p = prepared.plan
    manifest = {
        "version": 1, "name": name, "created": datetime.now().isoformat(timespec="seconds"),
        "comfyui_version": comfy_version, "keyframe_sha256": prepared.keyframe_sha256,
        "settings": {"frame": [p.frame_w, p.frame_h], "grid": p.grid, "canvas": [p.canvas_w, p.canvas_h],
                     "output_frame": [int(frames[0].shape[1]), int(frames[0].shape[0])] if frames else None,
                     "input_cell": prepared.input_cell, "loop": prepared.loop,
                     "max_colors_used": int(len(prepared.palette)), "frames": len(frames), "fps": fps},
        "motion": motion,
        "palette": [_hex(c) for c in prepared.palette],
        "background": _hex(prepared.background),
        "picks": [asdict(x) if is_dataclass(x) else x for x in picks],
        "diagnostics": diagnostics, "warnings": prepared.warnings,
        "models": models or [], "prompt": prompt,
    }
    written = write_outputs(out_dir, name, frames, picked, stitched, manifest)
    sprite = aseprite.build_aseprite(exe, written["frame_files"], out_dir / f"{name}.aseprite", fps, name,
                                     prepared.palette, prepared.loop)
    if open_after:
        launcher(exe, sprite)
    return out_dir, written
