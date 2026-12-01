"""Prepare keyframes -> pick sheet frames from segment videos -> clean to the palette."""
from dataclasses import dataclass, field
import hashlib
from typing import Iterable

import numpy as np

from .canvas import CanvasPlan, frame_size, place_keyframe, plan_canvas
from .clean import clean_frame, validate_frame
from .palette import BG_WARN_DISTANCE, extract_palette, pick_background
from .sampling import Pick, plan_picks, stitch

MAX_KEYFRAMES = 5


@dataclass
class Prepared:
    plan: CanvasPlan
    input_cell: int
    loop: bool
    palette: np.ndarray
    background: tuple[int, int, int]
    keyframes: list[np.ndarray]
    keyframe_sha256: list[str]
    warnings: list[str] = field(default_factory=list)

    @property
    def segment_count(self) -> int:
        return len(self.keyframes) - 1


def prepare(keyframes_rgba: list[np.ndarray], input_cell: int = 1, grid: int = 0,
            loop: bool = False, max_colors: int = 64) -> Prepared:
    user = [np.asarray(k, np.uint8) for k in keyframes_rgba]
    total = len(user) + (1 if loop else 0)
    if len(user) < 2 or total > MAX_KEYFRAMES:
        raise ValueError(f"키프레임은 2장 이상, 닫는 키프레임 포함 {MAX_KEYFRAMES}장 이하여야 합니다 (현재 {total}장)")
    for n, k in enumerate(user, 1):
        if k.ndim != 3 or k.shape[2] != 4:
            raise ValueError(f"키프레임 {n}: RGBA 이미지여야 합니다")
        if k.shape != user[0].shape:
            raise ValueError(f"키프레임 {n}: 크기 {k.shape[1]}x{k.shape[0]}가 키프레임 1과 다릅니다")
        if not (k[..., 3] < 128).any():
            raise ValueError(f"키프레임 {n}: 투명 배경 PNG가 필요합니다 (투명 픽셀이 없음)")
        if not (k[..., 3] >= 128).any():
            raise ValueError(f"키프레임 {n}: 불투명 픽셀이 없습니다")
    fw, fh = frame_size(user[0].shape[1], user[0].shape[0], input_cell)
    palette = extract_palette(user, max_colors)
    background, distance = pick_background(palette)
    warnings = []
    if distance < BG_WARN_DISTANCE:
        warnings.append("배경색 #%02x%02x%02x이 캐릭터 색과 가깝습니다(OKLab 거리 %.3f). "
                        "배경 분리가 부정확할 수 있습니다" % (*background, distance))
    plan = plan_canvas(fw, fh, grid)
    warnings.extend(plan.warnings)
    canvases = [place_keyframe(k, input_cell, plan, background) for k in user]
    if loop:
        canvases.append(canvases[0].copy())
    hashes = [hashlib.sha256(np.ascontiguousarray(k).tobytes()).hexdigest() for k in user]
    return Prepared(plan, input_cell, loop, palette, background, canvases, hashes, warnings)


def pick_frames(prepared: Prepared, segments: list[np.ndarray], frames: int,
                use_source_keyframes: bool = True) -> tuple[list[np.ndarray], np.ndarray, list[Pick]]:
    if len(segments) != prepared.segment_count:
        raise ValueError(f"구간 영상 {len(segments)}개를 받았지만 {prepared.segment_count}개가 필요합니다")
    want = (prepared.plan.canvas_h, prepared.plan.canvas_w, 3)
    for i, s in enumerate(segments, 1):
        s = np.asarray(s)
        if s.ndim != 4 or s.shape[1:] != want:
            raise ValueError(f"구간 {i} 영상 크기 {s.shape[1:]}가 캔버스 {want}와 다릅니다")
    stitched = stitch([np.asarray(s, np.uint8) for s in segments])
    picks = plan_picks([len(s) for s in segments], frames, prepared.loop)
    picked = [prepared.keyframes[p.keyframe].copy() if use_source_keyframes and p.keyframe is not None
              else stitched[p.index].copy() for p in picks]
    return picked, stitched, picks


def clean_frames(prepared: Prepared, picked: list[np.ndarray], despeckle: float = 0.035,
                 exact: Iterable[int] = ()) -> list[np.ndarray]:
    """Clean every picked canvas. Indices in `exact` are source keyframes: no despeckle,
    so the user's own pixels come back unchanged."""
    exact = set(exact)
    out = []
    for i, canvas in enumerate(picked):
        strength = 0.0 if i in exact else despeckle
        frame = clean_frame(canvas, prepared.plan, prepared.palette, prepared.background, strength)
        validate_frame(frame, prepared.palette)
        out.append(frame)
    return out
