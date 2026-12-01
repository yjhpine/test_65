import numpy as np
import pytest

from spriteforge.canvas import auto_grid, frame_size, place_keyframe, plan_canvas


def test_frame_size():
    assert frame_size(64, 64, 1) == (64, 64)
    assert frame_size(512, 512, 8) == (64, 64)
    with pytest.raises(ValueError):
        frame_size(50, 37, 2)


def test_auto_grid():
    assert auto_grid(64, 64) == 8 and auto_grid(50, 37) == 13 and auto_grid(480, 480) == 1


def test_plan_canvas_pads_to_16():
    p = plan_canvas(50, 37)
    assert (p.grid, p.canvas_w, p.canvas_h, p.warnings) == (13, 656, 496, ())


def test_plan_canvas_warnings():
    assert plan_canvas(64, 64, grid=4).warnings      # short side 256
    assert plan_canvas(64, 64, grid=24).warnings     # long side 1536
    assert plan_canvas(64, 64, grid=8).warnings == ()


def test_place_keyframe_nearest_upscale_and_padding():
    rgba = np.array([[(255, 0, 0, 255), (0, 0, 0, 0)]], np.uint8)          # 2x1
    c = place_keyframe(rgba, 1, plan_canvas(2, 1, grid=3), (0, 255, 0))
    assert c.shape == (16, 16, 3)
    assert (c[0:3, 0:3] == (255, 0, 0)).all()
    assert (c[0:3, 3:] == (0, 255, 0)).all() and (c[3:] == (0, 255, 0)).all()


def test_place_keyframe_binarizes_alpha():
    rgba = np.array([[(9, 9, 9, 127), (9, 9, 9, 128)]], np.uint8)
    c = place_keyframe(rgba, 1, plan_canvas(2, 1, grid=1), (255, 0, 255))
    assert tuple(int(v) for v in c[0, 0]) == (255, 0, 255)
    assert tuple(int(v) for v in c[0, 1]) == (9, 9, 9)


def test_place_keyframe_input_cell_down_and_up():
    logical = np.array([[(255, 0, 0, 255), (0, 0, 255, 255)]], np.uint8)
    big = np.repeat(np.repeat(logical, 4, 0), 4, 1)                  # input_cell 4
    c = place_keyframe(big, 4, plan_canvas(2, 1, grid=2), (0, 255, 0))
    assert (c[0:2, 0:2] == (255, 0, 0)).all() and (c[0:2, 2:4] == (0, 0, 255)).all()
    mid = np.repeat(np.repeat(logical, 2, 0), 2, 1)                  # input_cell 2 -> grid 4
    c = place_keyframe(mid, 2, plan_canvas(2, 1, grid=4), (0, 255, 0))
    assert (c[0:4, 0:4] == (255, 0, 0)).all() and (c[0:4, 4:8] == (0, 0, 255)).all()
