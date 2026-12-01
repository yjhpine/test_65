import numpy as np
import pytest

from spriteforge.sampling import plan_picks, stitch


def seg(values):
    return np.stack([np.full((1, 1, 3), v, np.uint8) for v in values])


def idx(picks):
    return [p.index for p in picks]


def kfs(picks):
    return [p.keyframe for p in picks]


def test_stitch_drops_boundary_duplicates():
    out = stitch([seg(range(0, 5)), seg(range(4, 9))])
    assert [int(f[0, 0, 0]) for f in out] == list(range(9))


def test_single_segment():
    p = plan_picks([33], 4, loop=False)
    assert idx(p) == [0, 11, 21, 32] and kfs(p) == [0, None, None, 1]


def test_loop_drops_closing_keyframe():
    p = plan_picks([33, 33], 8, loop=True)
    assert idx(p) == [0, 8, 16, 24, 32, 40, 48, 56]
    assert kfs(p) == [0, None, None, None, 1, None, None, None]


def test_remainder_goes_to_earlier_segments():
    assert idx(plan_picks([33, 33, 33], 8, loop=False)) == [0, 11, 21, 32, 48, 64, 80, 96]


def test_keyframes_only():
    assert idx(plan_picks([33, 33], 2, loop=True)) == [0, 32]


def test_too_few_frames():
    with pytest.raises(ValueError):
        plan_picks([33, 33], 2, loop=False)


def test_too_many_inbetweens_for_segment():
    with pytest.raises(ValueError):
        plan_picks([5], 6, loop=False)
