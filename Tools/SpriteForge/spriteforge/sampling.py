"""Stitch per-segment videos and choose sheet frames that always include keyframes."""
from dataclasses import dataclass
import math

import numpy as np


@dataclass(frozen=True)
class Pick:
    index: int              # index into the stitched frames
    segment: int            # 0-based segment the frame belongs to
    keyframe: int | None    # 0-based keyframe number when this slot is a keyframe


def stitch(segments: list[np.ndarray]) -> np.ndarray:
    """Concatenate segments; each later segment's first frame repeats the previous last frame."""
    if not segments:
        raise ValueError("No segments")
    parts = [segments[0]] + [s[1:] for s in segments[1:]]
    return np.concatenate(parts, axis=0)


def plan_picks(segment_lengths: list[int], frames: int, loop: bool) -> list[Pick]:
    s = len(segment_lengths)
    if s < 1:
        raise ValueError("At least one segment is required")
    if any(n < 2 for n in segment_lengths):
        raise ValueError("Every segment needs at least 2 frames")
    offsets = [0]
    for n in segment_lengths:
        offsets.append(offsets[-1] + n - 1)
    sheet_keyframes = s if loop else s + 1
    if frames < sheet_keyframes:
        raise ValueError(f"frames({frames})는 시트에 들어갈 키프레임 수({sheet_keyframes}) 이상이어야 합니다")
    extra = frames - sheet_keyframes
    picks = [Pick(offsets[k], min(k, s - 1), k) for k in range(sheet_keyframes)]
    for i, n in enumerate(segment_lengths):
        m = extra // s + (1 if i < extra % s else 0)
        if m > n - 2:
            raise ValueError(f"구간 {i + 1}의 프레임({n})이 중간 프레임 {m}장을 넣기에 부족합니다")
        for j in range(1, m + 1):
            picks.append(Pick(offsets[i] + math.floor((n - 1) * j / (m + 1) + 0.5), i, None))
    return sorted(picks, key=lambda p: p.index)
