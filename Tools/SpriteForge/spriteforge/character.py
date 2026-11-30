"""Animation definitions for a character made from a turnaround, and the batch run that makes them."""
from dataclasses import dataclass
import json
from pathlib import Path

from .export import validate_name

MAX_KEYFRAMES = 5


@dataclass(frozen=True)
class Anim:
    name: str
    project_dir: str
    frames: int
    loop: bool
    keys: tuple
    segment_frames: int
    motion: str


def _anim(d: dict, poses: dict) -> Anim:
    name = d.get("name")
    try:
        validate_name(name)
    except ValueError as e:
        raise ValueError(f"anim name {name!r}: {e}") from None

    def bad(msg):
        return ValueError(f"anim {name}: {msg}")
    keys = tuple(d.get("keys") or ())
    for k in keys:
        if k not in poses:
            raise bad(f"unknown pose {k}")
    loop = bool(d.get("loop"))
    total = len(keys) + (1 if loop else 0)
    if len(keys) < 2 or total > MAX_KEYFRAMES:
        raise bad(f"keys: need 2..{MAX_KEYFRAMES} keyframes counting the closing key of a loop")
    frames = int(d.get("frames", 0))
    if frames < len(keys):
        raise bad(f"frames {frames} is fewer than the {len(keys)} keyframes on the sheet")
    seg = int(d.get("segment_frames", 0))
    if seg < 5 or seg % 4 != 1:
        raise bad("segment_frames must be 4n+1 and at least 5")
    motion = d.get("motion")
    if not isinstance(motion, str) or not motion.strip():
        raise bad("motion must describe the movement")
    return Anim(name, str(d.get("project_dir", "")), frames, loop, keys, seg, motion.strip())


def load_anims(path, poses: dict) -> list[Anim]:
    doc = json.loads(Path(path).read_text(encoding="utf-8"))
    return [_anim(d, poses) for d in doc["anims"]]


def needed_poses(anims) -> list[str]:
    seen = []
    for a in anims:
        for k in a.keys:
            if k not in seen:
                seen.append(k)
    return seen
