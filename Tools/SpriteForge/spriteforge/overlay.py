"""Weapon overlay: find the blade Qwen drew, erase it, paste the real weapon side view and order the layers."""
import numpy as np
from PIL import Image

from .color import oklab
from .gamepose import hands
from .keyart import BG, key_out
from .weapon import BLADE_MATCH, Weapon

SECTOR_DEG = 45
REACH = 1.2
HAND_CELLS = 2
ANGLE_WARN = 20
MIN_BLADE_CELLS = 2
FLANK_PAD = 3   # px added to one blade width when looking for body pixels on both flanks


def _angle_diff(a: float, b: float) -> float:
    return abs((a - b + 180) % 360 - 180)


def find_blade(rgb, mask, pose, settings, colors):
    """Blade-coloured pixels inside a sector around the pose sword, fitted with a line (PCA)."""
    if not pose.sword:
        return None
    s = settings.scale
    g = np.array(pose.sword[0], float) * s
    t = np.array(pose.sword[1], float) * s
    d = t - g
    length = float(np.hypot(*d))
    if length == 0:
        return None
    d /= length
    h, w = mask.shape
    ys, xs = np.mgrid[0:h, 0:w]
    vx, vy = xs - g[0], ys - g[1]
    dist = np.hypot(vx, vy)
    cos = (vx * d[0] + vy * d[1]) / np.maximum(dist, 1e-9)
    sector = (dist > 0) & (dist <= REACH * length) & (cos >= np.cos(np.radians(SECTOR_DEG)))
    cols = np.asarray(colors, np.float32).reshape(-1, 3)
    lab = oklab(np.asarray(rgb, np.uint8)[..., :3].astype(np.float32) / 255)
    near_color = np.zeros((h, w), bool)
    cand = sector & mask
    clab = oklab(cols / 255)
    for c in clab:
        near_color |= cand & (np.sqrt(((lab - c) ** 2).sum(-1)) < BLADE_MATCH)
    pys, pxs = np.nonzero(near_color)
    if len(pxs) < 2:
        return None
    pts = np.stack([pxs, pys], 1).astype(float)
    mean = pts.mean(0)
    v = np.linalg.eigh(np.cov((pts - mean).T))[1][:, -1]
    if v @ d < 0:
        v = -v
    proj = (pts - mean) @ v
    if proj.max() - proj.min() < MIN_BLADE_CELLS * s:
        return None
    near, far = mean + v * proj.min(), mean + v * proj.max()
    return {"near": (float(near[0]), float(near[1])), "far": (float(far[0]), float(far[1])),
            "angle": float(np.degrees(np.arctan2(v[1], v[0]))), "pixels": near_color}


def erase_blade(rgb, mask, pixels, settings):
    """Paint the found blade pixels over with the background, except those lying over the body.

    A blade pixel is over the body when character pixels that are not blade lie on both sides of it
    along the blade's normal, within half the measured blade width plus a few pixels.
    """
    rgb = np.asarray(rgb, np.uint8).copy()
    mask = np.asarray(mask, bool)
    pixels = np.asarray(pixels, bool)
    ys, xs = np.nonzero(pixels)
    if len(xs) < 2:
        return rgb, mask
    pts = np.stack([xs, ys], 1).astype(float)
    mean = pts.mean(0)
    v = np.linalg.eigh(np.cov((pts - mean).T))[1][:, -1]
    proj = (pts - mean) @ v
    width = len(xs) / max(float(proj.max() - proj.min()), 1.0)
    reach = width + FLANK_PAD   # an edge pixel sees the far flank a full blade width away
    n = np.array([-v[1], v[0]])
    other = mask & ~pixels
    h, w = mask.shape

    def flank(sign):
        hit = np.zeros(len(xs), bool)
        for k in np.arange(2.0, reach + 1.0, 2.0):
            fx = np.clip(np.rint(xs + sign * n[0] * k).astype(int), 0, w - 1)
            fy = np.clip(np.rint(ys + sign * n[1] * k).astype(int), 0, h - 1)
            hit |= other[fy, fx]
        return hit

    over_body = flank(1) & flank(-1)
    gone = np.zeros_like(pixels)
    gone[ys[~over_body], xs[~over_body]] = True
    rgb[gone] = BG
    return rgb, mask & ~gone


def place_weapon(weapon: Weapon, pose, settings, anchor, use_guard) -> np.ndarray:
    """1024x1024 RGBA with the weapon laid along the pose sword, its guard (or grip) on the anchor."""
    size = settings.canvas * settings.scale
    s = settings.scale
    side = weapon.side
    grip, guard = weapon.grip, weapon.guard
    hgt = side.shape[0]
    if pose.edge_flip:
        side = side[::-1]
        grip = (grip[0], hgt - grip[1])
        guard = None if guard is None else (guard[0], hgt - guard[1])
    (gx, gy), (tx, ty) = pose.sword
    dx, dy = (tx - gx) * s, (ty - gy) * s
    scale = float(np.hypot(dx, dy)) / (weapon.length - weapon.grip[0])
    w2, h2 = max(1, round(side.shape[1] * scale)), max(1, round(hgt * scale))
    img = Image.fromarray(np.ascontiguousarray(side), "RGBA").resize((w2, h2), Image.NEAREST)
    pil_angle = -float(np.degrees(np.arctan2(dy, dx)))   # PIL turns counter-clockwise, image y points down
    img = img.rotate(pil_angle, resample=Image.NEAREST, expand=True, fillcolor=(0, 0, 0, 0))
    ref = guard if (use_guard and guard is not None) else grip
    px, py = ref[0] * w2 / side.shape[1] - w2 / 2, ref[1] * h2 / hgt - h2 / 2
    th = np.radians(pil_angle)
    rx = px * np.cos(th) + py * np.sin(th) + img.width / 2
    ry = -px * np.sin(th) + py * np.cos(th) + img.height / 2
    ox, oy = int(round(anchor[0] - rx)), int(round(anchor[1] - ry))
    arr = np.asarray(img)
    out = np.zeros((size, size, 4), np.uint8)
    x0, y0 = max(ox, 0), max(oy, 0)
    x1, y1 = min(ox + arr.shape[1], size), min(oy + arr.shape[0], size)
    if x1 > x0 and y1 > y0:
        out[y0:y1, x0:x1] = arr[y0 - oy:y1 - oy, x0 - ox:x1 - ox]
    out[..., 3] = np.where(out[..., 3] >= 128, 255, 0)
    return out


def overlay_weapon(rgb, pose, settings, weapon):
    rgb = np.asarray(rgb, np.uint8)[..., :3]
    warnings = []
    if not pose.sword:
        return rgb.copy(), {"blade_found": False, "anchor": None, "angle_diff": None,
                            "warnings": ["pose has no sword"]}
    s = settings.scale
    (gx, gy), (tx, ty) = pose.sword
    wrist = [gx * s, gy * s]
    mask = key_out(rgb)
    blade = find_blade(rgb, mask, pose, settings, weapon.blade_colors)
    angle_diff = None
    if blade is not None:
        pose_angle = float(np.degrees(np.arctan2(ty - gy, tx - gx)))
        angle_diff = _angle_diff(blade["angle"], pose_angle)
        rgb, mask = erase_blade(rgb, mask, blade["pixels"], settings)
        if angle_diff > ANGLE_WARN:
            warnings.append(f"drawn blade is {angle_diff:.0f}° off the pose")
    else:
        warnings.append("blade not found; weapon placed at the wrist")
    use_guard = blade is not None and weapon.guard is not None
    anchor = list(blade["near"]) if use_guard else wrist
    layer = place_weapon(weapon, pose, settings, anchor, use_guard)
    paint = layer[..., 3] > 0
    if pose.sword_layer == "back":
        paint &= ~mask
    else:
        hand = np.zeros_like(mask)
        centres = [wrist]
        if pose.sword_grip == "two":
            sec = hands(settings)[1]
            centres.append([pose.points[f"{sec}_wrist"][0] * s, pose.points[f"{sec}_wrist"][1] * s])
        yy, xx = np.mgrid[0:mask.shape[0], 0:mask.shape[1]]
        for cx, cy in centres:
            hand |= (xx - cx) ** 2 + (yy - cy) ** 2 <= (HAND_CELLS * s) ** 2
        paint &= ~(hand & mask)
    out = rgb.copy()
    out[paint] = layer[..., :3][paint]
    info = {"blade_found": blade is not None, "anchor": [float(anchor[0]), float(anchor[1])],
            "angle_diff": angle_diff, "warnings": warnings}
    return out, info
