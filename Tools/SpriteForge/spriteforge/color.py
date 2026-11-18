"""OKLab conversion and nearest-palette lookup (numpy only)."""
import numpy as np

_M1 = np.array([[.4122214708, .2119034982, .0883024619],
                [.5363325363, .6806995451, .2817188376],
                [.0514459929, .1073969566, .6299787005]], np.float32)
_M2 = np.array([[.2104542553, 1.9779984951, .0259040371],
                [.7936177850, -2.4285922050, .7827717662],
                [-.0040720468, .4505937099, -.8086757660]], np.float32)


def oklab(rgb: np.ndarray) -> np.ndarray:
    """sRGB floats in 0..1 with shape (..., 3) -> OKLab with the same shape."""
    x = np.asarray(rgb, np.float32)
    x = np.where(x <= .04045, x / 12.92, ((x + .055) / 1.055) ** 2.4)
    return np.cbrt(x @ _M1) @ _M2


def nearest_index(rgb_u8: np.ndarray, palette_u8: np.ndarray) -> np.ndarray:
    """Index of the perceptually nearest palette color for every pixel (..., 3)."""
    rgb_u8 = np.asarray(rgb_u8, np.uint8)
    palette_u8 = np.asarray(palette_u8, np.uint8).reshape(-1, 3)
    if len(palette_u8) == 0:
        raise ValueError("Palette is empty")
    points = oklab(rgb_u8.reshape(-1, 3).astype(np.float32) / 255)
    plab = oklab(palette_u8.astype(np.float32) / 255)
    ids = np.empty(len(points), np.int32)
    for start in range(0, len(points), 8192):
        chunk = points[start:start + 8192]
        ids[start:start + 8192] = ((chunk[:, None] - plab[None]) ** 2).sum(-1).argmin(-1)
    return ids.reshape(rgb_u8.shape[:-1])
