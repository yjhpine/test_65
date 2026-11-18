"""Finish frames that a ComfyUI downscale node (e.g. 🔧 Pixelize) made smaller.

The downscale node only sees RGB frames on the run's chroma background. Here every pixel snaps back to the
run palette or to the background (which becomes transparent), and a light tidy removes what shrinking leaves
behind: lone specks, pinholes, and lone pixels that are only an off shade of their neighbours. A lone pixel
that differs clearly from every neighbour (an eye, a highlight) is kept.
"""
import numpy as np

from .color import nearest_index, oklab

SHADE_DIST = 0.1  # OKLab distance under which a lone pixel counts as an off shade of a neighbour

_FOUR = ((-1, 0), (1, 0), (0, -1), (0, 1))
_EIGHT = _FOUR + ((-1, -1), (-1, 1), (1, -1), (1, 1))


def finish_downscaled(images: list[np.ndarray], palette: np.ndarray, background, tidy: bool = True
                      ) -> list[np.ndarray]:
    palette = np.asarray(palette, np.uint8).reshape(-1, 3)
    if len(palette) == 0:
        raise ValueError("Palette is empty")
    entries = np.vstack([palette, np.asarray(background, np.uint8).reshape(1, 3)])
    plab = oklab(palette.astype(np.float32) / 255)
    out = []
    for img in images:
        rgb = np.asarray(img, np.uint8)[..., :3]
        labels = nearest_index(rgb, entries).reshape(rgb.shape[:2])
        labels = np.where(labels == len(palette), -1, labels)
        if tidy:
            labels = tidy_labels(labels, plab)
        rgba = np.zeros(labels.shape + (4,), np.uint8)
        solid = labels >= 0
        rgba[solid, :3] = palette[labels[solid]]
        rgba[solid, 3] = 255
        out.append(rgba)
    return out


def _around(labels: np.ndarray, y: int, x: int, steps) -> list[int]:
    h, w = labels.shape
    return [int(labels[y + dy, x + dx]) if 0 <= y + dy < h and 0 <= x + dx < w else -1 for dy, dx in steps]


def tidy_labels(labels: np.ndarray, plab: np.ndarray) -> np.ndarray:
    """labels: palette index per pixel, -1 transparent. Decisions read the input, so fixes do not cascade."""
    out = labels.copy()
    h, w = labels.shape
    for y in range(h):
        for x in range(w):
            v = int(labels[y, x])
            near = _around(labels, y, x, _EIGHT)
            solid = [c for c in near if c >= 0]
            if v < 0:
                four = near[:4]
                if all(c >= 0 for c in four):  # pinhole
                    vals, counts = np.unique(four, return_counts=True)
                    out[y, x] = vals[counts.argmax()]
            elif not solid:  # lone speck
                out[y, x] = -1
            elif v not in near:  # lone colour: merge only when it is just an off shade
                cand = np.unique(solid)
                d = np.sqrt(((plab[cand] - plab[v]) ** 2).sum(-1))
                if d.min() < SHADE_DIST:
                    out[y, x] = cand[d.argmin()]
    return out
