"""Turn a generated keyframe picture into a sprite-ready one, and build the character palette.

Pictures are generated on a solid green background at canvas * scale (the pose guide's size). Here the
green is keyed out, green spill is removed, the figure is checked against the pose guide and moved so the
soles sit on the ground row (or, in the air, so the figure best covers the guide), and finished 64 px
frames are snapped to the character palette.
"""
import numpy as np
from PIL import Image
from scipy import ndimage, signal

from .clean import validate_frame
from .color import oklab
from .palette import extract_palette
from .poses import Pose, Settings, guide_bottom, head_top, limb_samples, sword_samples
from .shrink import finish_downscaled
from .turnaround import FG_DIST, background_color

BG = (0, 255, 0)
GREEN_T = 60          # g - max(r, b) above this is background (the character has no green)
MIN_AREA = 64         # px; smaller detached bits are noise
COVER_RADIUS = 0.75   # cells: a limb sample counts as covered within this distance of the figure
MOVE_WARN = 2         # cells
SEARCH_CELLS = 16     # largest move tried, in cells
COVER_WARN = 0.75
SIZE_WARN = 0.12
WIDE_CELLS = 3        # precision band around the guide
SNAP_CELLS = 2        # grounded: snap soles to the ground only if that is this close to the best guide match
FEET_MARGIN = 3       # cells around the ankles that the soles may spread over
FILL_WARN = 0.5
PRECISION_WARN = 0.85
MIN_SCORE = 0.6       # below this a candidate counts as failed
FLOOR_CELLS = 2       # height of the band searched for a floor shadow
SHADOW_LUMA = 70      # darker than this can be shadow


def _greenness(rgb: np.ndarray) -> np.ndarray:
    rgb = np.asarray(rgb, np.int16)
    return rgb[..., 1] - np.maximum(rgb[..., 0], rgb[..., 2])


def key_out(rgb: np.ndarray, bg=BG) -> np.ndarray:
    """Foreground mask of a picture drawn on a green background (gradients and shadows included)."""
    fg = _greenness(np.asarray(rgb)[..., :3]) <= GREEN_T
    labels, n = ndimage.label(fg, structure=np.ones((3, 3), bool))
    if n == 0:
        return fg
    areas = ndimage.sum(fg, labels, index=np.arange(1, n + 1))
    keep = np.zeros(n + 1, bool)
    keep[1:] = areas >= MIN_AREA
    return keep[labels]


def despill(rgb: np.ndarray) -> np.ndarray:
    rgb = np.asarray(rgb, np.uint8)[..., :3].copy()
    rgb[..., 1] = np.minimum(rgb[..., 1], np.maximum(rgb[..., 0], rgb[..., 2]))
    return rgb


def drop_floor_shadow(rgb: np.ndarray, mask: np.ndarray, settings: Settings):
    """Remove a dark floor shadow from the bottom FLOOR_CELLS of a standing figure.

    In that band, dark pixels below the lowest light pixel of their column (under a sole) and dark pixels in
    columns where the figure has nothing above the band (the shadow's wings) go. Returns (mask, removed px).
    """
    mask = np.asarray(mask, bool)
    rows = np.nonzero(mask.any(1))[0]
    if len(rows) == 0:
        return mask, 0
    bottom = int(rows[-1])
    top = max(0, bottom - FLOOR_CELLS * settings.scale)
    band = mask[top:bottom + 1]
    luma = np.asarray(rgb, np.float32)[top:bottom + 1, :, :3] @ np.array([0.299, 0.587, 0.114], np.float32)
    dark = band & (luma < SHADOW_LUMA)
    light = band & ~dark
    has_light = light.any(0)
    lowest_light = np.where(has_light, len(band) - 1 - np.argmax(light[::-1], 0), -1)
    above = mask[max(0, top - FLOOR_CELLS * settings.scale):top].any(0)  # legs right above, not the hoodie
    r = np.arange(len(band))[:, None]
    shadow = dark & (((r > lowest_light[None]) & has_light[None]) | (~has_light & ~above)[None])
    out = mask.copy()
    out[top:bottom + 1][shadow] = False
    return out, int(shadow.sum())


def _ground_row(settings: Settings) -> int:
    return settings.ground_y * settings.scale + settings.scale - 1


def _coverage(dist: np.ndarray, samples: np.ndarray, d, radius: float) -> float:
    h, w = dist.shape
    p = np.rint(samples - np.asarray(d, float)).astype(int)
    p[:, 0] = np.clip(p[:, 0], 0, h - 1)
    p[:, 1] = np.clip(p[:, 1], 0, w - 1)
    return float((dist[p[:, 0], p[:, 1]] <= radius).mean())


def _guide_bands(pose: Pose, settings: Settings, widen: float = 0.0):
    """(narrow, wide): body limbs and the sword line widened by COVER_RADIUS (and by `widen` more cells) plus the head ellipse."""
    size, s = settings.canvas * settings.scale, settings.scale
    pts = np.rint(np.concatenate([limb_samples(pose, settings, step_px=2),
                                  sword_samples(pose, settings, step_px=2)])).astype(int)
    seed = np.ones((size, size), bool)
    seed[pts[:, 0], pts[:, 1]] = False
    d = ndimage.distance_transform_edt(seed)
    cx, cy, rx, ry = (v * s for v in pose.head)
    yy, xx = np.ogrid[:size, :size]
    narrow = (d <= COVER_RADIUS * s) | (((xx - cx) / rx) ** 2 + ((yy - cy) / ry) ** 2 <= 1)
    w = widen * s
    wide = (d <= (COVER_RADIUS + widen) * s) | (((xx - cx) / (rx + w)) ** 2 + ((yy - cy) / (ry + w)) ** 2 <= 1)
    return narrow, wide


def guide_mask(pose: Pose, settings: Settings) -> np.ndarray:
    """Where the figure should be: body limbs widened by COVER_RADIUS plus the head ellipse."""
    return _guide_bands(pose, settings)[0]


def _edges(mask: np.ndarray) -> int:
    return int(mask[0].any()) + int(mask[-1].any()) + int(mask[:, 0].any()) + int(mask[:, -1].any())


def fit(mask: np.ndarray, pose: Pose, settings: Settings) -> dict:
    """coverage: guide limbs reached by the figure; fill: guide band the figure fills (a thin stick figure
    fills little); precision: figure inside the guide band widened by WIDE_CELLS (leftover background or
    extra shapes fall outside); edges: canvas edges the figure touches."""
    mask = np.asarray(mask, bool)
    rows = np.nonzero(mask.any(1))[0]
    if len(rows) == 0:
        return {"coverage": 0.0, "fill": 0.0, "precision": 0.0, "edges": 0, "height_ratio": 0.0,
                "top": -1, "bottom": -1}
    dist = ndimage.distance_transform_edt(~mask)
    cover = _coverage(dist, limb_samples(pose, settings), (0, 0), COVER_RADIUS * settings.scale)
    narrow, wide = _guide_bands(pose, settings, WIDE_CELLS)
    guide_h = (guide_bottom(pose) - head_top(pose)) * settings.scale
    return {"coverage": round(cover, 4), "fill": round(float((mask & narrow).sum() / narrow.sum()), 4),
            "precision": round(float((mask & wide).sum() / mask.sum()), 4), "edges": _edges(mask),
            "height_ratio": round((rows[-1] - rows[0] + 1) / guide_h, 4),
            "top": int(rows[0]), "bottom": int(rows[-1])}


def score(f: dict) -> float:
    s = min(float(f["coverage"]), float(f.get("fill", 1)), float(f.get("precision", 1)))
    s -= abs(1 - float(f["height_ratio"]))
    return s - (1.0 if f.get("edges", 0) >= 3 else 0.0)


def _overlap(mask: np.ndarray, guide: np.ndarray, span: int) -> np.ndarray:
    """overlap[dy + span, dx + span] = pixels of the figure moved by (dy, dx) that land on the guide."""
    h, w = mask.shape
    corr = signal.fftconvolve(guide.astype(np.float32), mask[::-1, ::-1].astype(np.float32), mode="full")
    return corr[h - 1 - span:h + span, w - 1 - span:w + span]


def _shift(a: np.ndarray, dy: int, dx: int, fill) -> np.ndarray:
    out = np.empty_like(a)
    out[...] = fill
    h, w = a.shape[:2]
    ys, yd = (slice(0, h - dy), slice(dy, h)) if dy >= 0 else (slice(-dy, h), slice(0, h + dy))
    xs, xd = (slice(0, w - dx), slice(dx, w)) if dx >= 0 else (slice(-dx, w), slice(0, w + dx))
    out[yd, xd] = a[ys, xs]
    return out


def align(rgb: np.ndarray, mask: np.ndarray, pose: Pose, settings: Settings):
    """Move the figure onto the guide. Returns (rgb on BG, mask, info with dy, dx, coverage, warnings)."""
    mask = np.asarray(mask, bool)
    s = settings.scale
    span = SEARCH_CELLS * s
    ground = _ground_row(settings)
    warnings = []
    if pose.grounded:
        mask, removed = drop_floor_shadow(rgb, mask, settings)
        if removed:
            warnings.append(f"removed a floor shadow ({removed} px)")
    over = _overlap(mask, guide_mask(pose, settings), span)
    iy, ix = np.unravel_index(int(np.argmax(over)), over.shape)
    dy, dx = int(iy) - span, int(ix) - span
    rows = np.nonzero(mask.any(1))[0]
    if pose.grounded and len(rows):
        snap = ground - int(rows[-1])
        if abs(snap - dy) <= SNAP_CELLS * s and abs(snap) <= span:
            dy = snap
            dx = int(np.argmax(over[dy + span])) - span
        else:
            warnings.append(f"feet do not reach the ground line ({snap - dy:+d} px; shadow, floor or size?)")
    out_mask = _shift(mask, dy, dx, False)
    if out_mask.sum() < mask.sum():
        warnings.append("part of the figure was pushed off the canvas")
    if pose.grounded:
        below = out_mask[ground + s + 1:]
        if below.any():
            warnings.append(f"cut {int(below.sum())} px below the ground (shadow or floor?)")
            out_mask[ground + s + 1:] = False
        bottom = np.nonzero(out_mask.any(1))[0]
        if len(bottom):
            band = np.nonzero(out_mask[max(0, bottom[-1] - s):bottom[-1] + 1].any(0))[0]
            ankles = [pose.points["l_ankle"][0], pose.points["r_ankle"][0]]
            lo, hi = (min(ankles) - FEET_MARGIN) * s, (max(ankles) + FEET_MARGIN + 2) * s
            if band.min() < lo or band.max() > hi:
                warnings.append("wide shape at the feet (shadow or floor?)")
    out_rgb = np.where(out_mask[..., None], _shift(despill(rgb), dy, dx, 0), np.array(BG, np.uint8))
    f = fit(out_mask, pose, settings)
    f["edges"] = max(f["edges"], _edges(mask))  # judged on the picture as keyed, before moving and cutting
    if f["edges"] >= 3:
        warnings.append(f"background was not removed (figure touches {f['edges']} canvas edges)")
    if f["fill"] < FILL_WARN:
        warnings.append(f"figure is too thin for the pose (fill {f['fill']:.2f}; stick figure?)")
    if f["precision"] < PRECISION_WARN:
        warnings.append(f"shapes away from the pose (precision {f['precision']:.2f})")
    if max(abs(dy), abs(dx)) > MOVE_WARN * s:
        warnings.append(f"moved {dx:+d},{dy:+d} px to match the guide")
    if f["coverage"] < COVER_WARN:
        warnings.append(f"pose differs from the guide (coverage {f['coverage']:.2f})")
    if abs(1 - f["height_ratio"]) > SIZE_WARN:
        warnings.append(f"size differs from the guide (height x{f['height_ratio']:.2f})")
    return out_rgb, out_mask, {"dy": int(dy), "dx": int(dx), **f, "warnings": warnings}


def _view_mask(view: np.ndarray, bg) -> np.ndarray:
    lab = oklab(np.asarray(view, np.float32)[..., :3] / 255)
    blab = oklab(np.asarray(bg, np.float32) / 255)
    fg = np.sqrt(((lab - blab) ** 2).sum(-1)) > FG_DIST
    fg = ndimage.binary_opening(fg, structure=np.ones((3, 1), bool))
    fg = ndimage.binary_fill_holes(ndimage.binary_closing(fg, structure=np.ones((3, 3), bool)))
    labels, n = ndimage.label(fg, structure=np.ones((3, 3), bool))
    if n == 0:
        raise ValueError("the turnaround view is empty")
    areas = ndimage.sum(fg, labels, index=np.arange(1, n + 1))
    keep = np.zeros(n + 1, bool)
    keep[1:] = areas >= 0.01 * areas.max()
    return keep[labels]


def reference_canvas(view_rgb: np.ndarray, settings: Settings, view_bg=None) -> np.ndarray:
    """The turnaround view scaled to standing height, soles on the ground row, on the green background."""
    view = np.asarray(view_rgb, np.uint8)[..., :3]
    bg = background_color(view) if view_bg is None else np.asarray(view_bg, np.uint8)
    mask = _view_mask(view, bg)
    ys, xs = np.nonzero(mask)
    y0, y1, x0, x1 = ys.min(), ys.max() + 1, xs.min(), xs.max() + 1
    k = settings.height_px * settings.scale / (y1 - y0)
    w, h = max(1, round((x1 - x0) * k)), settings.height_px * settings.scale
    rgb = np.asarray(Image.fromarray(despill(view[y0:y1, x0:x1])).resize((w, h), Image.NEAREST))
    m = np.asarray(Image.fromarray(mask[y0:y1, x0:x1].astype(np.uint8) * 255).resize((w, h), Image.NEAREST)) > 127
    size = settings.canvas * settings.scale
    out = np.zeros((size, size, 3), np.uint8) + np.array(BG, np.uint8)
    top = _ground_row(settings) - h + 1
    left = int(round(settings.center_x * settings.scale - w / 2))
    ty0, tx0 = max(0, top), max(0, left)
    ty1, tx1 = min(size, top + h), min(size, left + w)
    sub_rgb = rgb[ty0 - top:ty1 - top, tx0 - left:tx1 - left]
    sub_m = m[ty0 - top:ty1 - top, tx0 - left:tx1 - left]
    region = out[ty0:ty1, tx0:tx1]
    region[sub_m] = sub_rgb[sub_m]
    return out


def _settle(rgb64: np.ndarray):
    """Shrunk picture: background pixels become exactly BG, the rest lose any green blend from the edges."""
    rgb = np.asarray(rgb64, np.uint8)[..., :3]
    bg = _greenness(rgb) > GREEN_T
    out = despill(rgb)
    out[bg] = BG
    return out, bg


def character_palette(rgb64: np.ndarray, max_colors: int = 32, bg=BG) -> np.ndarray:
    rgb, back = _settle(rgb64)
    rgba = np.concatenate([rgb, (~back * 255).astype(np.uint8)[..., None]], -1)
    return extract_palette([rgba], max_colors=max_colors)


def finish_keyframe(rgb64: np.ndarray, palette: np.ndarray, bg=BG, tidy: bool = True) -> np.ndarray:
    out = finish_downscaled([_settle(rgb64)[0]], palette, bg, tidy=tidy)[0]
    validate_frame(out, palette)
    return out


def add_outline(rgba: np.ndarray, palette: np.ndarray) -> np.ndarray:
    """A 1 px ring of the palette's darkest colour around the figure (4-neighbours), like a drawn sprite."""
    rgba = np.asarray(rgba, np.uint8)
    palette = np.asarray(palette, np.uint8).reshape(-1, 3)
    ink = palette[int(np.argmin(oklab(palette.astype(np.float32) / 255)[:, 0]))]
    op = rgba[..., 3] > 0
    p = np.pad(op, 1)
    ring = ~op & (p[:-2, 1:-1] | p[2:, 1:-1] | p[1:-1, :-2] | p[1:-1, 2:])
    out = rgba.copy()
    out[ring, :3] = ink
    out[ring, 3] = 255
    return out


def snap_to_ground(rgba: np.ndarray, settings: Settings) -> np.ndarray:
    """Move a finished frame vertically so its lowest opaque row is the ground row."""
    rows = np.nonzero(np.asarray(rgba)[..., 3].any(1))[0]
    if len(rows) == 0:
        return rgba
    return _shift(np.asarray(rgba), settings.ground_y - int(rows[-1]), 0, 0)
