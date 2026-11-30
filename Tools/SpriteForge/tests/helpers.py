"""Synthetic sprites for SpriteForge tests."""
import numpy as np

COLORS = {
    "K": (20, 20, 30),      # outline
    "S": (230, 180, 140),   # skin
    "R": (200, 40, 40),     # red
    "B": (40, 80, 200),     # blue
    "W": (250, 250, 250),   # white
}

SPRITE_A = [
    "................",
    "......KKKK......",
    ".....KSSSSK.....",
    ".....KSWSWK.....",
    ".....KSSSSK.....",
    "......KKKK......",
    "....KRRRRRRK....",
    "...KSRRRRRRSK...",
    "...KSRRWRRRSK...",
    "....KRRRRRRK....",
    ".....KBBBBK.....",
    ".....KBKKBK.....",
    ".....KBK.BK.....",
    ".....KBK.KBK....",
    "....KKK..KKK....",
    "................",
]

SPRITE_B = SPRITE_A[:7] + [
    "...KRRRRRRRSSK..",
    "...KRRRRRRRKK...",
] + SPRITE_A[9:13] + [
    ".....KBK..KBK...",
    "....KKK...KKK...",
    "................",
]


def _render(rows: list[str]) -> np.ndarray:
    out = np.zeros((len(rows), len(rows[0]), 4), np.uint8)
    for y, row in enumerate(rows):
        assert len(row) == 16
        for x, ch in enumerate(row):
            if ch != ".":
                out[y, x] = (*COLORS[ch], 255)
    return out


def make_sprite() -> np.ndarray:
    """16x16 RGBA, five distinct colors, isolated white pixels, 2-column side margins."""
    return _render(SPRITE_A)


def make_sprite_b() -> np.ndarray:
    """Same colors, different arm and leg pose."""
    return _render(SPRITE_B)


def fake_segment(a: np.ndarray, b: np.ndarray, length: int, noise: float = 0.0, seed: int = 0) -> np.ndarray:
    """Stand-in for a decoded video: linear blend a -> b plus optional Gaussian noise."""
    t = np.linspace(0, 1, length, dtype=np.float32)[:, None, None, None]
    frames = a.astype(np.float32)[None] * (1 - t) + b.astype(np.float32)[None] * t
    if noise > 0:
        frames += np.random.default_rng(seed).normal(0, noise, frames.shape)
    return np.clip(np.rint(frames), 0, 255).astype(np.uint8)
