"""Weapon reading: find the views, lay the weapon flat (handle left), find grip, guard and blade colours."""
from dataclasses import dataclass
from typing import Sequence

import numpy as np
from PIL import Image
from scipy import ndimage

from .color import oklab
from .keyart import _view_mask
from .palette import extract_palette
from .turnaround import background_color, crop, find_views

TIP_BAND = (0.6, 0.95)   # of the length: where the blade colours are taken
BLADE_MATCH = 0.08       # OKLab distance that counts as a blade colour
BLADE_COLUMN = 0.6       # share of a column that must be blade-coloured
NO_GUARD = 0.05          # a blade starting before this share of the length means there is no guard

_GRIP_DIR = {"bottom": (0.0, 1.0), "top": (0.0, -1.0), "left": (-1.0, 0.0), "right": (1.0, 0.0)}


@dataclass(frozen=True, eq=False)
class Weapon:
    side: np.ndarray                              # RGBA, handle left, axis horizontal, cropped to the weapon
    grip: tuple[float, float]                     # px (x, y) inside side
    guard: "tuple[float, float] | None"           # where the blade starts; None without a distinct handle
    blade_colors: np.ndarray                      # (k, 3) uint8, k <= 4

    @property
    def length(self) -> int:
        return self.side.shape[1]


def orient(view_rgb: np.ndarray, mask: np.ndarray, grip_side: str) -> np.ndarray:
    """RGBA of the weapon with its main axis horizontal and the grip end on the left."""
    if grip_side not in _GRIP_DIR:
        raise ValueError(f"grip_side must be one of {sorted(_GRIP_DIR)}")
    rgb = np.asarray(view_rgb, np.uint8)[..., :3]
    mask = np.asarray(mask, bool)
    ys, xs = np.nonzero(mask)
    pts = np.stack([xs, ys], 1).astype(np.float64)
    centered = pts - pts.mean(0)
    v = np.linalg.eigh(np.cov(centered.T))[1][:, -1] if len(pts) > 1 else np.array([1.0, 0.0])
    if v @ np.array(_GRIP_DIR[grip_side]) < 0:
        v = -v                                        # v points to the grip end
    # colours outside the mask would bleed into the edge while rotating: take the nearest weapon colour
    idx = ndimage.distance_transform_edt(~mask, return_distances=False, return_indices=True)
    filled = rgb[idx[0], idx[1]]
    rgba = np.concatenate([filled, (mask * 255).astype(np.uint8)[..., None]], axis=-1)
    angle = np.degrees(np.arctan2(v[1], v[0])) - 180  # PIL turns counter-clockwise; v must end up as (-1, 0)
    img = Image.fromarray(rgba, "RGBA").rotate(angle, resample=Image.BICUBIC, expand=True, fillcolor=(0, 0, 0, 0))
    out = np.asarray(img).copy()
    out[..., 3] = np.where(out[..., 3] >= 128, 255, 0)
    out[out[..., 3] == 0] = 0
    oy, ox = np.nonzero(out[..., 3])
    return out[oy.min():oy.max() + 1, ox.min():ox.max() + 1]


INTERIOR = 4             # px eroded from the silhouette so outlines and edge blends drop out
HANDLE_BAND = (0.05, 0.2)  # of the length: where the handle colours are taken
GUARD_GAP = 0.03         # of the length: blade-coloured run may be interrupted this long


def _interior(side: np.ndarray) -> np.ndarray:
    alpha = side[..., 3] >= 128
    for n in range(INTERIOR, 0, -1):
        inner = ndimage.binary_erosion(alpha, iterations=n)
        if inner.any():
            return inner
    return alpha


def _band_palette(side: np.ndarray, inner: np.ndarray, band, max_colors: int) -> np.ndarray:
    length = side.shape[1]
    x0 = int(band[0] * length)
    x1 = max(x0 + 1, int(band[1] * length))
    sel = np.zeros_like(inner)
    sel[:, x0:x1] = inner[:, x0:x1]
    if not sel.any():
        sel = inner
    px = np.concatenate([side[sel][:, :3], np.full((int(sel.sum()), 1), 255, np.uint8)], axis=1)
    return extract_palette([px], max_colors=max_colors)


def blade_palette(side_rgba: np.ndarray) -> np.ndarray:
    """Up to 4 blade colours from the interior (outline-free) opaque pixels of TIP_BAND."""
    side = np.asarray(side_rgba, np.uint8)
    return _band_palette(side, _interior(side), TIP_BAND, 4)


def _opaque_center(side: np.ndarray, x: int):
    ys = np.nonzero(side[:, x, 3] >= 128)[0]
    return float((ys.min() + ys.max()) / 2) if len(ys) else side.shape[0] / 2


def _nearest(lab: np.ndarray, ref_lab: np.ndarray) -> float:
    return float(np.linalg.norm(lab[None] - ref_lab, axis=-1).min())


def find_guard(side_rgba: np.ndarray, colors: np.ndarray) -> "float | None":
    """x where the blade starts, or None when the handle reads like the blade (colors = blade colours)."""
    side = np.asarray(side_rgba, np.uint8)
    length = side.shape[1]
    inner = _interior(side)
    blade_lab = oklab(np.asarray(colors, np.float32).reshape(-1, 3) / 255)
    handle_lab = oklab(_band_palette(side, inner, HANDLE_BAND, 4).astype(np.float32) / 255)
    if all(_nearest(h, blade_lab) < BLADE_MATCH for h in handle_lab):
        return None                                   # the handle is drawn in blade colours
    gap = max(1, int(GUARD_GAP * length))
    start, misses = None, 0
    for x in range(length - 1, -1, -1):
        px = side[:, x][inner[:, x]][:, :3]
        if len(px) == 0:
            kind = None
        else:
            lab = oklab(np.median(px, axis=0).astype(np.float32) / 255)
            db, dh = _nearest(lab, blade_lab), _nearest(lab, handle_lab)
            kind = db < BLADE_MATCH and db < dh
        if kind:
            start, misses = x, 0
        elif start is not None:
            misses += 1
            if misses > gap:
                break
    if start is None or start < NO_GUARD * length:
        return None
    return float(start)


def _whiten(view: np.ndarray, mask: np.ndarray) -> np.ndarray:
    out = np.array(view[..., :3], np.uint8)
    out[~mask] = 255
    return out


def read_weapon(rgb: np.ndarray, names: Sequence[str], side: str, grip_side: str = "bottom",
                grip_at: float = 0.12):
    """(Weapon, weapon_ref). weapon_ref: every view in its own orientation on white, side by side."""
    rgb = np.asarray(rgb, np.uint8)[..., :3]
    names = list(names)
    if side not in names:
        raise ValueError(f"side view {side!r} is not among the view names {names}")
    if len(names) == 1:
        boxes = {names[0]: (0, 0, rgb.shape[1], rgb.shape[0])}
    else:
        boxes = find_views(rgb, names)
    bg = background_color(rgb)
    views, tiles, masks = {}, [], {}
    for name in names:
        v = crop(rgb, boxes[name])
        m = _view_mask(v, bg)
        views[name], masks[name] = v, m
        tiles.append(_whiten(v, m))
    height = max(t.shape[0] for t in tiles)
    ref = np.full((height, sum(t.shape[1] for t in tiles), 3), 255, np.uint8)
    x = 0
    for t in tiles:
        ref[:t.shape[0], x:x + t.shape[1]] = t
        x += t.shape[1]

    flat = orient(views[side], masks[side], grip_side)
    length = flat.shape[1]
    colors = blade_palette(flat)
    gx = min(length - 1, max(0, int(round(grip_at * length))))
    grip = (float(grip_at * length), _opaque_center(flat, gx))
    gd = find_guard(flat, colors)
    guard = None if gd is None else (gd, _opaque_center(flat, min(length - 1, int(round(gd)))))
    return Weapon(side=flat, grip=grip, guard=guard, blade_colors=colors), ref
