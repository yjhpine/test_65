"""High-resolution finish: scale the aligned 1024 keyframe to the guide height and reduce it to R x R RGBA.

The figure's height is measured without the sword (a raised blade would make a short body look tall). The
result has binary alpha, no green, and for grounded poses the soles exactly on the ground row of the output.
"""
import numpy as np
from PIL import Image
from scipy import ndimage

from .color import oklab
from .keyart import _ground_row, _shift, despill, key_out
from .poses import guide_bottom, head_top, sword_samples, torso_x
from .weapon import BLADE_MATCH

RESOLUTIONS = (512, 576, 640, 704)
SCALE_LIMIT = 0.2
SWORD_BAND = 1.5      # cells around the sword axis where blade-coloured pixels do not count as body
SILVER_CHROMA = 0.04
SILVER_LIGHT = 0.6


def sword_pixels(rgb, mask, pose, settings, colors=None) -> np.ndarray:
    """Mask pixels that are in the sword band and look like the blade (weapon colours, or silver)."""
    mask = np.asarray(mask, bool)
    samples = sword_samples(pose, settings, 4)
    out = np.zeros(mask.shape, bool)
    if len(samples) == 0:
        return out
    seed = np.ones(mask.shape, bool)
    seed[np.round(samples[:, 0]).astype(int), np.round(samples[:, 1]).astype(int)] = False
    band = ndimage.distance_transform_edt(seed) <= SWORD_BAND * settings.scale
    cand = band & mask
    if not cand.any():
        return out
    lab = oklab(np.asarray(rgb, np.uint8)[cand][:, :3].astype(np.float32) / 255)
    if colors is not None and len(colors):
        ref = oklab(np.asarray(colors, np.uint8).reshape(-1, 3).astype(np.float32) / 255)
        d = np.linalg.norm(lab[:, None, :] - ref[None, :, :], axis=-1).min(1)
        ok = d < BLADE_MATCH
    else:
        ok = (np.hypot(lab[:, 1], lab[:, 2]) < SILVER_CHROMA) & (lab[:, 0] > SILVER_LIGHT)
    out[cand] = ok
    return out


def _rows(mask):
    r = np.nonzero(mask.any(1))[0]
    return r[0], r[-1]


def _resize_premul(rgba, size, resample):
    img = Image.fromarray(rgba, "RGBA").convert("RGBa")
    return np.asarray(img.resize((size, size) if np.isscalar(size) else size, resample).convert("RGBA"))


def finish_hires(rgb, pose, settings, resolution, weapon=None):
    if resolution not in RESOLUTIONS:
        raise ValueError(f"resolution must be one of {RESOLUTIONS}, got {resolution}")
    rgb = np.asarray(rgb, np.uint8)[..., :3]
    mask = key_out(rgb)
    if not mask.any():
        raise ValueError("no figure found in the picture")
    rgb = despill(rgb)
    colors = None if weapon is None else weapon.blade_colors
    body = mask & ~sword_pixels(rgb, mask, pose, settings, colors)
    if not body.any():
        body = mask
    top, bottom = _rows(body)
    measured = bottom - top + 1
    target = (guide_bottom(pose) - head_top(pose)) * settings.scale
    want = target / measured
    k = min(max(want, 1 - SCALE_LIMIT), 1 + SCALE_LIMIT)
    warnings = []
    if k != want:
        warnings.append(f"size clamped to ±20% (wanted x{want:.2f})")

    h, w = mask.shape
    rgba = np.zeros((h, w, 4), np.uint8)
    rgba[..., :3] = rgb
    rgba[..., 3] = mask * 255
    rgba[~mask, :3] = 0
    ground = _ground_row(settings)
    if pose.grounded:
        py, px = float(ground), torso_x(pose) * settings.scale
    else:
        ys, xs = np.nonzero(mask)
        py, px = (ys.min() + ys.max()) / 2, (xs.min() + xs.max()) / 2
    n = max(1, int(round(w * k)))
    big = _resize_premul(rgba, n, Image.LANCZOS)
    oy, ox = int(round(py - py * n / h)), int(round(px - px * n / w))
    canvas = np.zeros_like(rgba)
    y0, x0 = max(oy, 0), max(ox, 0)
    y1, x1 = min(oy + n, h), min(ox + n, w)
    if y1 > y0 and x1 > x0:
        canvas[y0:y1, x0:x1] = big[y0 - oy:y1 - oy, x0 - ox:x1 - ox]
    if pose.grounded:
        solid = canvas[..., 3] >= 128
        if solid.any():
            canvas = _shift(canvas, ground - _rows(solid)[1], 0, 0)

    small = _resize_premul(canvas, resolution, Image.LANCZOS)
    opaque = small[..., 3] >= 128
    out = np.zeros((resolution, resolution, 4), np.uint8)
    out[opaque, :3] = small[opaque, :3]
    out[opaque, 3] = 255
    if pose.grounded and opaque.any():
        row = (settings.ground_y + 1) * resolution // settings.canvas - 1
        out = _shift(out, row - _rows(opaque)[1], 0, 0)
    return out, {"resolution": resolution, "scale": float(k), "warnings": warnings}
