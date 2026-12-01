import numpy as np
import pytest

from helpers import fake_segment, make_sprite, make_sprite_b
from spriteforge.palette import extract_palette
from spriteforge.pipeline import clean_frames, pick_frames, prepare

A, B = make_sprite(), make_sprite_b()


def test_prepare_two_keyframes():
    p = prepare([A, B])
    assert p.segment_count == 1 and (p.plan.grid, p.plan.canvas_w) == (30, 480)
    assert len(p.palette) == len(extract_palette([A, B]))


def test_prepare_loop_appends_first():
    p = prepare([A, B], loop=True)
    assert p.segment_count == 2 and np.array_equal(p.keyframes[2], p.keyframes[0])


@pytest.mark.parametrize("kfs,loop", [([A], False), ([A] * 6, False), ([A] * 5, True), ([A, A[:8]], False)])
def test_prepare_rejects(kfs, loop):
    with pytest.raises(ValueError):
        prepare(kfs, loop=loop)


def test_prepare_rejects_keyframe_without_transparency():
    opaque = A.copy()
    opaque[..., 3] = 255
    with pytest.raises(ValueError, match="투명"):
        prepare([opaque, B])


def test_prepare_warns_when_background_close():
    s = A.copy()
    s[0, 0] = (255, 0, 255, 255)
    s[0, 1] = (0, 255, 0, 255)
    s[0, 2] = (0, 0, 255, 255)
    assert any("배경" in w for w in prepare([s, B]).warnings)


def segs(p, n=33, noise=4.0):
    return [fake_segment(p.keyframes[i], p.keyframes[i + 1], n, noise, i) for i in range(p.segment_count)]


def test_pick_frames_source_keyframes():
    p = prepare([A, B])
    s = segs(p)
    on, _, _ = pick_frames(p, s, 4, True)
    off, _, _ = pick_frames(p, s, 4, False)
    assert np.array_equal(on[0], p.keyframes[0]) and not np.array_equal(off[0], p.keyframes[0])


def test_pick_frames_rejects_mismatch():
    p = prepare([A, B], loop=True)
    with pytest.raises(ValueError):
        pick_frames(p, segs(p)[:1], 8)
    with pytest.raises(ValueError):
        pick_frames(p, [np.zeros((33, 16, 16, 3), np.uint8)] * 2, 8)


def test_keyframe_slots_keep_exact_source_pixels():
    a = make_sprite()
    a[7, 6] = (210, 40, 40, 255)          # hand-placed shade 0.02 OKLab from the surrounding red
    p = prepare([a, B])
    picked, _, picks = pick_frames(p, segs(p), 4, True)
    exact = [i for i, pk in enumerate(picks) if pk.keyframe is not None]
    out = clean_frames(p, picked, 0.035, exact=exact)
    assert np.array_equal(out[0], a)


def test_end_to_end_fake_video():
    p = prepare([A, B], loop=True)
    picked, stitched, picks = pick_frames(p, segs(p), 8)
    out = clean_frames(p, picked)
    assert len(out) == 8 and stitched.shape[0] == 65 and all(f.shape == (16, 16, 4) for f in out)
    assert np.array_equal(out[0], A) and np.array_equal(out[4], B)
