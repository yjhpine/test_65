"""Pose data (OpenPose body points in sprite pixels) and the pose guide picture given to the image model.

Coordinates are continuous sprite pixels on the frame canvas (x right, y down). A guide is drawn at
canvas * scale, so the generated picture is the sprite frame blown up by `scale` and needs no placement.
The character faces right. `Settings.near` names the side drawn on top (the near side, towards the viewer).
The 6.5-head set wrote `l_*` as the near side (anatomically that is the opposite); it keeps the default
near="l". The game set uses near="r".
A pose may carry a sword: ((grip_x, grip_y), (tip_x, tip_y)) in grid cells, drawn as a light line.
"""
from dataclasses import dataclass
import json
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

KEYPOINTS = ("nose", "neck", "r_shoulder", "r_elbow", "r_wrist", "l_shoulder", "l_elbow", "l_wrist",
             "r_hip", "r_knee", "r_ankle", "l_hip", "l_knee", "l_ankle", "r_eye", "l_eye", "r_ear", "l_ear")
REQUIRED = KEYPOINTS[:14]
_COLORS = ((255, 0, 0), (255, 85, 0), (255, 170, 0), (255, 255, 0), (170, 255, 0), (85, 255, 0), (0, 255, 0),
           (0, 255, 85), (0, 255, 170), (0, 255, 255), (0, 170, 255), (0, 85, 255), (0, 0, 255), (85, 0, 255),
           (170, 0, 255), (255, 0, 255), (255, 0, 170), (255, 0, 85))
_PAIRS = (("neck", "r_shoulder"), ("neck", "l_shoulder"), ("r_shoulder", "r_elbow"), ("r_elbow", "r_wrist"),
          ("l_shoulder", "l_elbow"), ("l_elbow", "l_wrist"), ("neck", "r_hip"), ("r_hip", "r_knee"),
          ("r_knee", "r_ankle"), ("neck", "l_hip"), ("l_hip", "l_knee"), ("l_knee", "l_ankle"), ("neck", "nose"),
          ("nose", "r_eye"), ("r_eye", "r_ear"), ("nose", "l_eye"), ("l_eye", "l_ear"))
LIMBS = tuple((a, b, _COLORS[i]) for i, (a, b) in enumerate(_PAIRS))  # OpenPose limb colours
BODY_LIMBS = tuple(l for l in LIMBS if "eye" not in l[0] + l[1] and "ear" not in l[0] + l[1] and "nose" not in l[1])
FOOT = 1.5         # sprite px from ankle point to sole
LIMB_WIDTH = 0.6   # sprite px
JOINT_RADIUS = 0.4
HEAD_OUTLINE = (200, 200, 200)
SWORD_COLOR = (235, 235, 235)
SWORD_WIDTH = 0.5  # cells
POMMEL = 0.15      # fraction of the grip-to-tip length the sword extends behind the grip


@dataclass(frozen=True)
class Settings:
    canvas: int
    scale: int
    height_px: int
    ground_y: int
    center_x: float
    near: str = "l"
    sword_hand: str = "right"
    sword_desc: str = ""
    body_rules: str = ""


def load_settings(d: dict) -> Settings:
    near = d.get("near", "l")
    if near not in ("l", "r"):
        raise ValueError(f"settings: near must be 'l' or 'r', got {near!r}")
    return Settings(int(d["canvas"]), int(d["scale"]), int(d["height_px"]), int(d["ground_y"]),
                    float(d["center_x"]), near, str(d.get("sword_hand", "right")),
                    str(d.get("sword_desc", "")), str(d.get("body_rules", "")))


@dataclass(frozen=True)
class Pose:
    name: str
    points: dict
    head: tuple
    grounded: bool
    text: str
    sword: tuple | None = None
    sword_layer: str = "front"
    edge_flip: bool = False
    sword_grip: str = "one"
    grip2: float | None = None
    front_foot: str | None = None
    settings: Settings | None = None
    warnings: tuple = ()


def _pose(name: str, d: dict, canvas: int) -> Pose:
    def bad(msg):
        return ValueError(f"pose {name}: {msg}")
    pts = d.get("points")
    if not isinstance(pts, dict):
        raise bad("points missing")
    for k in pts:
        if k not in KEYPOINTS:
            raise bad(f"unknown point {k}")
    for k in REQUIRED:
        if k not in pts:
            raise bad(f"point {k} missing")
    points = {}
    for k, v in pts.items():
        if not (isinstance(v, (list, tuple)) and len(v) == 2 and all(0 <= float(c) <= canvas for c in v)):
            raise bad(f"point {k} must be [x, y] inside 0..{canvas}")
        points[k] = (float(v[0]), float(v[1]))
    head = d.get("head")
    if not (isinstance(head, (list, tuple)) and len(head) == 4 and head[2] > 0 and head[3] > 0):
        raise bad("head must be [cx, cy, rx, ry] with positive radii")
    text = d.get("text")
    if not isinstance(text, str) or not text.strip():
        raise bad("text must describe the pose")
    grounded = d.get("grounded")
    if not isinstance(grounded, bool):
        raise bad("grounded must be true or false")
    return Pose(name, points, tuple(float(v) for v in head), grounded, text.strip())


def load_poses(path) -> tuple[Settings, dict]:
    doc = json.loads(Path(path).read_text(encoding="utf-8"))
    settings = load_settings(doc["settings"])
    return settings, {name: _pose(name, d, settings.canvas) for name, d in doc["poses"].items()}


def head_top(pose: Pose) -> float:
    return pose.head[1] - pose.head[3]


def guide_bottom(pose: Pose) -> float:
    return max(pose.points["l_ankle"][1], pose.points["r_ankle"][1]) + FOOT


def torso_rows(pose: Pose) -> tuple[float, float]:
    hip = (pose.points["l_hip"][1] + pose.points["r_hip"][1]) / 2
    return pose.points["neck"][1], hip


def torso_x(pose: Pose) -> float:
    hip = (pose.points["l_hip"][0] + pose.points["r_hip"][0]) / 2
    return (pose.points["neck"][0] + hip) / 2


def _draw_order(near: str = "l"):
    far_prefix = "r_" if near == "l" else "l_"
    far = [l for l in LIMBS if l[0].startswith(far_prefix) or l[1].startswith(far_prefix)]
    nearer = [l for l in LIMBS if l not in far]
    return far + nearer


def _sword_t0(pose: Pose) -> float:
    return min(0.0, pose.grip2) if pose.sword_grip == "two" and pose.grip2 is not None else 0.0


def _draw_sword(dr, pose: Pose, s: int):
    (gx, gy), (tx, ty) = pose.sword
    t0 = _sword_t0(pose)
    dr.line((s * (gx + (tx - gx) * t0), s * (gy + (ty - gy) * t0), s * tx, s * ty),
            fill=SWORD_COLOR, width=max(2, round(SWORD_WIDTH * s)))


def draw_guide(pose: Pose, settings: Settings) -> np.ndarray:
    s, size = settings.scale, settings.canvas * settings.scale
    img = Image.new("RGB", (size, size), (0, 0, 0))
    dr = ImageDraw.Draw(img)
    cx, cy, rx, ry = (v * s for v in pose.head)
    dr.ellipse((cx - rx, cy - ry, cx + rx, cy + ry), outline=HEAD_OUTLINE, width=max(2, s // 3))
    if pose.sword and pose.sword_layer == "back":
        _draw_sword(dr, pose, s)
    for a, b, colour in _draw_order(settings.near):
        if a in pose.points and b in pose.points:
            (x0, y0), (x1, y1) = pose.points[a], pose.points[b]
            dr.line((x0 * s, y0 * s, x1 * s, y1 * s), fill=colour, width=max(2, round(LIMB_WIDTH * s)))
    if pose.sword and pose.sword_layer != "back":
        _draw_sword(dr, pose, s)
    r = JOINT_RADIUS * s
    far_prefix = "r_" if settings.near == "l" else "l_"
    for want_far in (True, False):
        for i, k in enumerate(KEYPOINTS):
            if k in pose.points and k.startswith(far_prefix) == want_far:
                x, y = pose.points[k]
                dr.ellipse((x * s - r, y * s - r, x * s + r, y * s + r), fill=_COLORS[i])
    return np.asarray(img)


def sword_samples(pose: Pose, settings: Settings, step_px: float = 4) -> np.ndarray:
    """Points (y, x) in canvas pixels along the sword axis (pommel end to tip), about step_px apart."""
    if not pose.sword:
        return np.zeros((0, 2))
    s, size = settings.scale, settings.canvas * settings.scale
    g = np.array(pose.sword[0][::-1], dtype=float) * s
    t = np.array(pose.sword[1][::-1], dtype=float) * s
    t0 = min(-POMMEL, pose.grip2) if pose.sword_grip == "two" and pose.grip2 is not None else -POMMEL
    p0 = g + (t - g) * t0
    n = max(2, int(np.hypot(*(t - p0)) / step_px) + 1)
    return np.clip(p0 + (t - p0) * np.linspace(0, 1, n)[:, None], 0, size - 1)


def limb_samples(pose: Pose, settings: Settings, step_px: float = 4) -> np.ndarray:
    """Points (y, x) in canvas pixels along every body limb, about step_px apart."""
    s, size = settings.scale, settings.canvas * settings.scale
    out = []
    for a, b, _ in BODY_LIMBS:
        p0 = np.array(pose.points[a][::-1]) * s
        p1 = np.array(pose.points[b][::-1]) * s
        n = max(2, int(np.hypot(*(p1 - p0)) / step_px) + 1)
        out.append(p0 + (p1 - p0) * np.linspace(0, 1, n)[:, None])
    return np.clip(np.concatenate(out), 0, size - 1)
