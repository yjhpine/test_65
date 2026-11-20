"""Game poses: validation against a standing base, front foot, sword grip and two-hand arm solving, rescaling.

Everything is in sprite pixels (x right, y down); the character faces right, so the foot with the larger x is
the front foot. The sword is [[grip], [tip]] in grid cells; its grip always sits on the sword-hand wrist.
"""
import copy
import json
import math
from dataclasses import replace
from pathlib import Path

from .export import validate_name
from .poses import BODY_LIMBS, FOOT, Settings, _pose, load_settings

FRONT_EVEN = 1.0
LENGTH_WARN = 0.25
WRIST_WARN = 1.0
GRIP_SNAP = 0.5
GRIP2_RANGE = (-0.5, 0.8)
TWO_HAND_DEFAULT = -0.15
MIN_SWORD = 2.0


def hands(settings: Settings) -> tuple[str, str]:
    """(first hand prefix, second hand prefix): the sword hand first."""
    if settings.sword_hand == "right":
        return "r", "l"
    if settings.sword_hand == "left":
        return "l", "r"
    raise ValueError(f"settings: sword_hand must be 'right' or 'left', got {settings.sword_hand!r}")


def front_foot(points: dict) -> str:
    dx = points["l_ankle"][0] - points["r_ankle"][0]
    if dx > FRONT_EVEN:
        return "left"
    if dx < -FRONT_EVEN:
        return "right"
    return "even"


def solve_two_bone(root, target, upper, lower, bend):
    """(elbow, wrist, reached). bend = sign of cross(target - root, elbow - root) (y down)."""
    rx, ry = root
    dx, dy = target[0] - rx, target[1] - ry
    d = math.hypot(dx, dy)
    ux, uy = (dx / d, dy / d) if d > 1e-9 else (1.0, 0.0)
    reach = upper + lower
    if d > reach:
        return ((rx + ux * upper, ry + uy * upper), (rx + ux * reach, ry + uy * reach), False)
    a = (upper * upper - lower * lower + d * d) / (2 * d) if d > 1e-9 else upper
    h = math.sqrt(max(0.0, upper * upper - a * a)) * (1 if bend >= 0 else -1)
    elbow = (rx + ux * a - uy * h, ry + uy * a + ux * h)
    return (elbow, (float(target[0]), float(target[1])), True)


def limb_lengths(points: dict) -> dict:
    return {f"{a}-{b}": math.dist(points[a], points[b]) for a, b, _ in BODY_LIMBS if a in points and b in points}


def parse_game_pose(name, d, settings, base=None):
    try:
        validate_name(name)
        if not name.startswith("g_"):
            raise ValueError("must start with g_")
    except ValueError as e:
        raise ValueError(f"pose {name}: bad name ({e})") from None

    def bad(msg):
        return ValueError(f"pose {name}: {msg}")

    pose = _pose(name, d, settings.canvas)
    pts = dict(pose.points)
    warnings = []
    first, second = hands(settings)
    wrist = f"{first}_wrist"

    sword = d.get("sword")
    if sword is not None:
        ok = (isinstance(sword, (list, tuple)) and len(sword) == 2
              and all(isinstance(p, (list, tuple)) and len(p) == 2 for p in sword))
        if not ok:
            raise bad("sword must be [[gx, gy], [tx, ty]]")
        grip_in = (float(sword[0][0]), float(sword[0][1]))
        tip = (float(sword[1][0]), float(sword[1][1]))
        if not all(0 <= c <= settings.canvas for c in tip):
            raise bad(f"sword tip must be inside 0..{settings.canvas}")
        grip = pts[wrist]
        if math.dist(grip, tip) < MIN_SWORD:
            raise bad(f"sword must be at least {MIN_SWORD} cells long")
        if math.dist(grip_in, grip) > GRIP_SNAP:
            warnings.append(f"sword grip moved to {wrist}")
        sword = (grip, tip)

    layer = d.get("sword_layer", "front" if first == settings.near else "back")
    if layer not in ("front", "back"):
        raise bad("sword_layer must be 'front' or 'back'")
    edge_flip = d.get("edge_flip", False)
    if not isinstance(edge_flip, bool):
        raise bad("edge_flip must be true or false")
    grip_mode = d.get("sword_grip", "one")
    if grip_mode not in ("one", "two"):
        raise bad("sword_grip must be 'one' or 'two'")

    grip2 = None
    if grip_mode == "two":
        if sword is None:
            raise bad("two-handed grip needs a sword")
        grip2 = d.get("grip2")
        grip2 = TWO_HAND_DEFAULT if grip2 is None else grip2
        if (isinstance(grip2, bool) or not isinstance(grip2, (int, float))
                or not GRIP2_RANGE[0] <= grip2 <= GRIP2_RANGE[1]):
            raise bad(f"grip2 must be a number in {GRIP2_RANGE[0]}..{GRIP2_RANGE[1]}")
        grip2 = float(grip2)
        (gx, gy), (tx, ty) = sword
        target = (gx + grip2 * (tx - gx), gy + grip2 * (ty - gy))
        ref = base.points if base is not None else pts
        sh, el, wr = f"{second}_shoulder", f"{second}_elbow", f"{second}_wrist"
        upper, lower = math.dist(ref[sh], ref[el]), math.dist(ref[el], ref[wr])
        root = pts[sh]
        cross = (target[0] - root[0]) * (pts[el][1] - root[1]) - (target[1] - root[1]) * (pts[el][0] - root[0])
        old_wrist = pts[wr]
        elbow, new_wrist, reached = solve_two_bone(root, target, upper, lower, 1 if cross >= 0 else -1)
        pts[el], pts[wr] = elbow, new_wrist
        if not reached:
            warnings.append(f"the {second} hand cannot reach the weapon")
        if math.dist(old_wrist, new_wrist) > WRIST_WARN:
            warnings.append(f"{wr} moved onto the weapon")

    if base is not None:
        have = limb_lengths(base.points)
        for key, length in limb_lengths(pts).items():
            if have.get(key):
                ratio = length / have[key]
                if abs(ratio - 1) > LENGTH_WARN:
                    warnings.append(f"{key} is {ratio:.2f}x its standing length")

    return replace(pose, points=pts, sword=sword, sword_layer=layer, edge_flip=edge_flip, sword_grip=grip_mode,
                   grip2=grip2, front_foot=front_foot(pts), settings=settings, warnings=tuple(warnings))


def editor_pose(name, text, pose_json, settings, base):
    """The pose editor node's pose: the hidden pose_json widget, with the text widget written over its text."""
    try:
        d = json.loads(pose_json)
    except (TypeError, ValueError) as e:
        raise ValueError(f"pose {name}: pose_json is not valid JSON ({e})") from None
    if not isinstance(d, dict):
        raise ValueError(f"pose {name}: pose_json must be a JSON object")
    return parse_game_pose(name, dict(d, text=text), settings, base)


def pose_to_dict(pose) -> dict:
    sword = None if pose.sword is None else [list(pose.sword[0]), list(pose.sword[1])]
    return {"grounded": pose.grounded, "text": pose.text, "head": list(pose.head),
            "points": {k: list(v) for k, v in pose.points.items()}, "sword": sword,
            "sword_layer": pose.sword_layer, "edge_flip": pose.edge_flip, "sword_grip": pose.sword_grip,
            "grip2": pose.grip2}


def load_game_poses(path) -> tuple[Settings, dict]:
    doc = json.loads(Path(path).read_text(encoding="utf-8"))
    settings = load_settings(doc["settings"])
    raw = doc["poses"]
    if "g_stand" not in raw:
        raise ValueError("poses: g_stand is required")
    stand = parse_game_pose("g_stand", raw["g_stand"], settings)
    poses = {"g_stand": stand}
    for name, d in raw.items():
        if name != "g_stand":
            poses[name] = parse_game_pose(name, d, settings, stand)
    return settings, poses


def rescale_doc(doc, height_px, ground_y=None, center_x=None) -> dict:
    out = copy.deepcopy(doc)
    s = out["settings"]
    old_h = s["height_px"]
    ground_y = s["ground_y"] if ground_y is None else ground_y
    center_x = s["center_x"] if center_x is None else center_x
    ox, oy = s["center_x"], s["ground_y"] - FOOT
    nx, ny = center_x, ground_y - FOOT
    k = (height_px - FOOT) / (old_h - FOOT)

    def mv(p):
        return [nx + (p[0] - ox) * k, ny + (p[1] - oy) * k]

    for p in out["poses"].values():
        p["points"] = {key: mv(v) for key, v in p["points"].items()}
        cx, cy = mv(p["head"][:2])
        p["head"] = [cx, cy, p["head"][2] * k, p["head"][3] * k]
        if p.get("sword"):
            p["sword"] = [mv(p["sword"][0]), mv(p["sword"][1])]
    s["height_px"], s["ground_y"], s["center_x"] = height_px, ground_y, center_x
    return out
