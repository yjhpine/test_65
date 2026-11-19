"""Find the views (LEFT, RIGHT, FRONT, BACK ...) on a character turnaround sheet.

A turnaround is several full-body drawings side by side on a plain background, usually with labels under
them and thin guide lines across. Views are the tall foreground blobs grouped by column: thin horizontal
lines are opened away first, short blobs (letters) are ignored, and blobs that share columns form one
view, so parts split by a near-background colour (white socks on a pale sheet) stay together.
"""
from typing import Sequence

import numpy as np
from scipy import ndimage

from .color import oklab

FG_DIST = 0.06        # OKLab distance from the background that counts as drawing
MIN_BLOB_H = 0.03     # of sheet height: shorter blobs are labels or guide-line pieces
COLUMN_GAP = 0.01     # of sheet width: column runs closer than this are one view


def background_color(rgb: np.ndarray) -> np.ndarray:
    rgb = np.asarray(rgb, np.uint8)[..., :3]
    border = np.concatenate([rgb[0], rgb[-1], rgb[:, 0], rgb[:, -1]])
    return np.median(border, axis=0).round().astype(np.uint8)


def _foreground(rgb: np.ndarray) -> np.ndarray:
    bg = oklab(background_color(rgb).astype(np.float32) / 255)
    lab = oklab(np.asarray(rgb, np.float32)[..., :3] / 255)
    fg = np.sqrt(((lab - bg) ** 2).sum(-1)) > FG_DIST
    return ndimage.binary_opening(fg, structure=np.ones((3, 1), bool))  # drop 1-2 px tall lines


def find_views(rgb: np.ndarray, names: Sequence[str]) -> dict:
    """{name: (x0, y0, x1, y1)} left to right, end-exclusive. ValueError unless exactly len(names) views."""
    rgb = np.asarray(rgb, np.uint8)[..., :3]
    h, w = rgb.shape[:2]
    labels, count = ndimage.label(_foreground(rgb), structure=np.ones((3, 3), bool))
    blobs = [s for s in ndimage.find_objects(labels) if s is not None and s[0].stop - s[0].start >= MIN_BLOB_H * h]
    blobs.sort(key=lambda s: s[1].start)
    groups = []
    for s in blobs:
        x0, x1 = s[1].start, s[1].stop
        if groups and x0 <= groups[-1][2] + COLUMN_GAP * w:
            g = groups[-1]
            groups[-1] = [min(g[0], x0), min(g[1], s[0].start), max(g[2], x1), max(g[3], s[0].stop)]
        else:
            groups.append([x0, s[0].start, x1, s[0].stop])
    if len(groups) != len(names):
        raise ValueError(f"found {len(groups)} views on the turnaround, expected {len(names)} ({', '.join(names)})")
    return {name: tuple(int(v) for v in g) for name, g in zip(names, groups)}


def crop(rgb: np.ndarray, box, pad: int = 0) -> np.ndarray:
    h, w = rgb.shape[:2]
    x0, y0, x1, y1 = box
    return rgb[max(0, y0 - pad):min(h, y1 + pad), max(0, x0 - pad):min(w, x1 + pad)]
