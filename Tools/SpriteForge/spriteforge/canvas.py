"""Video canvas sizing and keyframe placement on the pixel grid."""
from dataclasses import dataclass
import math

import numpy as np
from PIL import Image

MIN_SHORT_SIDE = 480
MAX_LONG_SIDE = 1280
ALIGN = 16


@dataclass(frozen=True)
class CanvasPlan:
    frame_w: int
    frame_h: int
    grid: int
    canvas_w: int
    canvas_h: int
    warnings: tuple[str, ...]


def frame_size(width: int, height: int, input_cell: int) -> tuple[int, int]:
    """Logical sprite size of an input image whose dots are input_cell px wide."""
    if input_cell < 1:
        raise ValueError("input_cell must be at least 1")
    if width % input_cell or height % input_cell:
        raise ValueError(f"입력 크기 {width}x{height}가 input_cell {input_cell}로 나누어떨어지지 않습니다")
    return width // input_cell, height // input_cell


def auto_grid(frame_w: int, frame_h: int, min_short: int = MIN_SHORT_SIDE) -> int:
    """Smallest integer grid whose scaled short side reaches min_short."""
    return max(1, math.ceil(min_short / min(frame_w, frame_h)))


def _align(v: int) -> int:
    return -(-v // ALIGN) * ALIGN


def plan_canvas(frame_w: int, frame_h: int, grid: int = 0) -> CanvasPlan:
    if frame_w < 1 or frame_h < 1:
        raise ValueError("Frame size must be positive")
    if grid < 0:
        raise ValueError("grid must be 0 (auto) or positive")
    g = grid or auto_grid(frame_w, frame_h)
    short, long = min(frame_w, frame_h) * g, max(frame_w, frame_h) * g
    warnings = []
    if short < MIN_SHORT_SIDE or long > MAX_LONG_SIDE:
        recommended = auto_grid(frame_w, frame_h)
        side = (f"짧은 변 {short}px < {MIN_SHORT_SIDE}" if short < MIN_SHORT_SIDE
                else f"긴 변 {long}px > {MAX_LONG_SIDE}")
        warnings.append(f"영상 캔버스가 권장 범위를 벗어났습니다({side}). 추천 grid: {recommended}")
    return CanvasPlan(frame_w, frame_h, g, _align(frame_w * g), _align(frame_h * g), tuple(warnings))


def place_keyframe(rgba: np.ndarray, input_cell: int, plan: CanvasPlan,
                   background: tuple[int, int, int]) -> np.ndarray:
    """Scale a keyframe so each dot spans plan.grid px, at the canvas origin, on background."""
    rgba = np.asarray(rgba, np.uint8)
    if rgba.ndim != 3 or rgba.shape[2] != 4:
        raise ValueError("Keyframe must be HxWx4 RGBA")
    if (rgba.shape[1], rgba.shape[0]) != (plan.frame_w * input_cell, plan.frame_h * input_cell):
        raise ValueError("Keyframe size does not match the frame size and input_cell")
    tw, th = plan.frame_w * plan.grid, plan.frame_h * plan.grid
    if plan.grid % input_cell == 0:
        k = plan.grid // input_cell
        scaled = np.repeat(np.repeat(rgba, k, axis=0), k, axis=1)
    else:
        scaled = np.asarray(Image.fromarray(rgba, "RGBA").resize((tw, th), Image.BOX))
    canvas = np.empty((plan.canvas_h, plan.canvas_w, 3), np.uint8)
    canvas[:] = background
    opaque = scaled[..., 3] >= 128
    region = canvas[:th, :tw]
    region[opaque] = scaled[..., :3][opaque]
    return canvas
