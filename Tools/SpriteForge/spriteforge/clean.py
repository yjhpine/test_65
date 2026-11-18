"""Grid-cell majority cleanup to a locked palette, validation and jitter diagnostics."""
import numpy as np

from .canvas import CanvasPlan
from .color import nearest_index, oklab


def clean_frame(canvas: np.ndarray, plan: CanvasPlan, palette: np.ndarray,
                background: tuple[int, int, int], despeckle: float = 0.035) -> np.ndarray:
    """One palette color (or transparency) per grid cell; returns (frame_h, frame_w, 4)."""
    canvas = np.asarray(canvas, np.uint8)
    palette = np.asarray(palette, np.uint8).reshape(-1, 3)
    g, fw, fh = plan.grid, plan.frame_w, plan.frame_h
    if canvas.shape[0] < fh * g or canvas.shape[1] < fw * g or canvas.shape[2] != 3:
        raise ValueError("Canvas is smaller than frame x grid")
    if not 0 <= despeckle <= 0.2:
        raise ValueError("despeckle must be 0..0.2")
    out = np.zeros((fh, fw, 4), np.uint8)
    p = len(palette)
    if p == 0:
        return out
    crop = canvas[:fh * g, :fw * g]
    labels = nearest_index(crop, np.vstack([palette, np.array(background, np.uint8)]))
    cells = labels.reshape(fh, g, fw, g).transpose(0, 2, 1, 3).reshape(fh, fw, g * g)
    # Transparency: plain majority of background pixels (spec rule).
    opaque = (cells == p).sum(-1) * 2 <= g * g
    # Color: center-weighted votes. Blur/blending at cell borders mixes two palette
    # colors into a third one (white+red -> skin); the cell center is the reliable part.
    weights = _center_weights(g)
    votes = np.stack([((cells == i) * weights).sum(-1) for i in range(p)], axis=-1)
    center = cells[..., (g // 2) * g + g // 2]
    ys, xs = np.nonzero(center < p)
    votes[ys, xs, center[ys, xs]] += 1e-3     # tie-break only
    result = votes.argmax(-1)
    if despeckle > 0:
        result = _despeckle(result, opaque, palette, despeckle)
    out[opaque, :3] = palette[result[opaque]]
    out[opaque, 3] = 255
    return out


def _center_weights(g: int) -> np.ndarray:
    """Flattened g*g Gaussian weights centered on the cell (sigma = g/4)."""
    r = np.arange(g, dtype=np.float32) - (g - 1) / 2
    sigma = max(g / 4, 0.5)
    w = np.exp(-(r[:, None] ** 2 + r[None, :] ** 2) / (2 * sigma * sigma))
    return (w / w.max()).reshape(-1)


def _despeckle(labels: np.ndarray, opaque: np.ndarray, palette: np.ndarray, threshold: float) -> np.ndarray:
    """Merge weak isolated cells into a close color that >=3 of 4 opaque neighbors share.

    Adapted from the local comfyui_pixel_structure clean_labels: two simultaneous
    passes, alpha never changes, strong distinct colors (eyes, lines) stay.
    """
    lab = oklab(palette.astype(np.float32) / 255)
    distance = np.linalg.norm(lab[:, None] - lab[None], axis=-1)
    result = np.where(opaque, labels, -1)
    for _ in range(2):
        padded = np.pad(result, 1, constant_values=-1)
        neighbors = np.stack([padded[:-2, 1:-1], padded[2:, 1:-1], padded[1:-1, :-2], padded[1:-1, 2:]])
        new = result.copy()
        safe = np.maximum(result, 0)
        for candidate in range(len(palette)):
            change = opaque & ((neighbors == candidate).sum(0) >= 3) & (result != candidate)
            change &= distance[safe, candidate] <= threshold
            new[change] = candidate
        result = new
    return np.maximum(result, 0)


def validate_frame(rgba: np.ndarray, palette: np.ndarray) -> None:
    rgba = np.asarray(rgba, np.uint8)
    alpha = rgba[..., 3]
    if not np.isin(alpha, (0, 255)).all():
        raise ValueError("Frame has semi-transparent pixels")
    allowed = {tuple(int(v) for v in c) for c in np.asarray(palette, np.uint8).reshape(-1, 3)}
    used = {tuple(int(v) for v in c) for c in np.unique(rgba[alpha == 255][:, :3], axis=0)}
    outside = used - allowed
    if outside:
        raise ValueError(f"Frame uses {len(outside)} colors outside the palette")


def _stats(frame: np.ndarray):
    ys, xs = np.nonzero(frame[..., 3] > 0)
    if len(xs) == 0:
        return None
    return {"bbox": [int(xs.min()), int(ys.min()), int(xs.max()), int(ys.max())],
            "centroid": [round(float(xs.mean()), 3), round(float(ys.mean()), 3)],
            "bottom": int(ys.max())}


def diagnose(frames: list[np.ndarray], keyframe_slots: list[int]) -> list[dict]:
    """Per-frame bounding box, centroid and lowest opaque row, relative to the first keyframe slot."""
    ref = _stats(frames[keyframe_slots[0]]) if keyframe_slots else None
    report = []
    for i, frame in enumerate(frames):
        s = _stats(frame)
        entry = {"index": i, "bbox": None, "centroid": None, "bottom": None,
                 "d_centroid": None, "d_bottom": None}
        if s is not None:
            entry.update(s)
            if ref is not None:
                entry["d_centroid"] = [round(s["centroid"][0] - ref["centroid"][0], 3),
                                       round(s["centroid"][1] - ref["centroid"][1], 3)]
                entry["d_bottom"] = s["bottom"] - ref["bottom"]
        report.append(entry)
    return report
