"""Qwen-Image-Edit takes at most 3 reference pictures; fold side+front into one when a weapon picture is added."""
import numpy as np
from PIL import Image


def _fit_height(a: np.ndarray, height: int) -> np.ndarray:
    h, w = a.shape[:2]
    if h == height:
        return a
    new_w = max(1, round(w * height / h))
    return np.asarray(Image.fromarray(a).resize((new_w, height), Image.LANCZOS))


def side_by_side(left: np.ndarray, right: np.ndarray, gap: int = 32, bg=(255, 255, 255)) -> np.ndarray:
    height = max(left.shape[0], right.shape[0])
    left, right = _fit_height(left, height), _fit_height(right, height)
    out = np.empty((height + 2 * gap, gap * 3 + left.shape[1] + right.shape[1], 3), np.uint8)
    out[:] = bg
    out[gap:gap + height, gap:gap + left.shape[1]] = left
    x = gap * 2 + left.shape[1]
    out[gap:gap + height, x:x + right.shape[1]] = right
    return out


def references(side, front, guide, weapon_ref=None):
    if weapon_ref is None:
        return side, front, guide
    return side_by_side(side, front), weapon_ref, guide
