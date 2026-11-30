"""Palette extraction from keyframes and chroma background selection."""
import numpy as np

from .color import oklab

BACKGROUND_CANDIDATES = ((255, 0, 255), (0, 255, 0), (0, 0, 255))
BG_WARN_DISTANCE = 0.15


def extract_palette(images_rgba: list[np.ndarray], max_colors: int = 64,
                    alpha_threshold: int = 128) -> np.ndarray:
    """Exact opaque colors of all images, reduced in OKLab when above max_colors."""
    if not 1 <= max_colors <= 256:
        raise ValueError("max_colors must be 1..256")
    chunks = [np.asarray(im, np.uint8).reshape(-1, 4) for im in images_rgba]
    pixels = np.concatenate(chunks) if chunks else np.zeros((0, 4), np.uint8)
    pixels = pixels[pixels[:, 3] >= alpha_threshold][:, :3]
    if len(pixels) == 0:
        return np.zeros((0, 3), np.uint8)
    unique = np.unique(pixels, axis=0)
    if len(unique) <= max_colors:
        return unique
    return _cluster(pixels, max_colors)


def _cluster(pixels: np.ndarray, count: int) -> np.ndarray:
    """Deterministic weighted k-means in OKLab with coverage-first seeding.

    Adapted from the local comfyui_pixel_structure node: rare but distinct
    colors (eyes, highlights) can seed their own cluster.
    """
    bins = pixels // 4
    keys, inverse, weights = np.unique(bins, axis=0, return_inverse=True, return_counts=True)
    inverse = inverse.reshape(-1)
    points = np.stack([np.bincount(inverse, weights=pixels[:, c], minlength=len(keys)) / weights
                       for c in range(3)], axis=1).astype(np.float32) / 255
    lab = oklab(points)
    seeds = [int(lab[:, 0].argmin()), int(lab[:, 0].argmax())]
    d2 = ((lab[:, None] - lab[seeds][None]) ** 2).sum(-1).min(-1)
    for _ in range(min(count, len(points)) - 2):
        idx = int((d2 * np.log2(weights + 2) ** .25).argmax())
        seeds.append(idx)
        d2 = np.minimum(d2, ((lab - lab[idx]) ** 2).sum(-1))
    centroids = points[seeds].copy()
    for _ in range(16):
        clab = oklab(centroids)
        ids = ((lab[:, None] - clab[None]) ** 2).sum(-1).argmin(-1)
        updated = centroids.copy()
        for i in range(len(centroids)):
            selected = ids == i
            if selected.any():
                updated[i] = np.average(points[selected], weights=weights[selected], axis=0)
        converged = np.max(np.abs(updated - centroids)) < 1 / 1024
        centroids = updated
        if converged:
            break
    return np.unique(np.rint(centroids * 255).astype(np.uint8), axis=0)


def pick_background(palette: np.ndarray) -> tuple[tuple[int, int, int], float]:
    """Candidate farthest (min OKLab distance) from every palette color."""
    palette = np.asarray(palette, np.uint8).reshape(-1, 3)
    if len(palette) == 0:
        return BACKGROUND_CANDIDATES[0], float("inf")
    plab = oklab(palette.astype(np.float32) / 255)
    best, best_d = BACKGROUND_CANDIDATES[0], -1.0
    for cand in BACKGROUND_CANDIDATES:
        clab = oklab(np.array(cand, np.float32) / 255)
        d = float(np.sqrt(((plab - clab) ** 2).sum(-1)).min())
        if d > best_d:
            best, best_d = cand, d
    return best, best_d
