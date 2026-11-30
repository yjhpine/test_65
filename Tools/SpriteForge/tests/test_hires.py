from dataclasses import replace
import numpy as np
import pytest
from game_fixtures import GAME, armed, base
from spriteforge.gamepose import parse_game_pose
from spriteforge.hires import finish_hires
from spriteforge.keyart import BG, _greenness
from spriteforge.poses import guide_bottom, head_top

S = GAME.scale

def figure(pose, k=1.0, sword=False, dy=0):
    """A solid figure as tall as the guide times k, soles on the ground row, plus an optional raised sword."""
    rgb = np.zeros((1024, 1024, 3), np.uint8) + np.array(BG, np.uint8)
    top, bottom = head_top(pose) * S, guide_bottom(pose) * S
    h = (bottom - top) * k
    y1 = int(GAME.ground_y * S + S - 1) + dy
    rgb[int(y1 - h) + 1:y1 + 1, int(29 * S):int(36 * S)] = (30, 30, 35)
    if sword:
        rgb[int(y1 - h) - 120:int(y1 - h), int(34 * S):int(34 * S) + 8] = (200, 205, 215)
    return rgb

def ground_row(R):
    return (GAME.ground_y + 1) * R // 64 - 1

def opaque_rows(rgba):
    return np.nonzero(rgba[..., 3].any(1))[0]

@pytest.mark.parametrize("R", [512, 640, 704])
def test_output_is_binary_alpha_without_green_on_the_ground(R):
    p = base()
    out, info = finish_hires(figure(p, 0.9), p, GAME, R)
    assert out.shape == (R, R, 4) and out.dtype == np.uint8
    assert set(np.unique(out[..., 3])) <= {0, 255}
    assert (_greenness(out[..., :3][out[..., 3] > 0]) <= 0).all()
    assert opaque_rows(out)[-1] == ground_row(R)

def test_a_small_figure_is_scaled_to_the_guide_height():
    p = base()
    out, info = finish_hires(figure(p, 0.9), p, GAME, 640)
    rows = opaque_rows(out)
    want = (guide_bottom(p) - head_top(p)) * 640 / 64
    assert rows[-1] - rows[0] + 1 == pytest.approx(want, abs=2) and info["warnings"] == []

def test_a_much_too_big_figure_is_clamped_and_warned():
    p = base()
    _, info = finish_hires(figure(p, 1.3), p, GAME, 640)
    assert info["scale"] == pytest.approx(0.8) and any("±20%" in w for w in info["warnings"])

def test_a_raised_sword_does_not_change_the_size():
    p = parse_game_pose("g_x", armed(sword=[[33.5, 50.0], [34.0, 20.0]]), GAME, base())
    _, a = finish_hires(figure(p, 0.9), p, GAME, 640)
    _, b = finish_hires(figure(p, 0.9, sword=True), p, GAME, 640)
    assert b["scale"] == pytest.approx(a["scale"], rel=0.01)

def test_airborne_pose_keeps_its_centre():
    p = replace(base(), grounded=False)
    rgb = figure(p, 0.9, dy=-160)
    ys, xs = np.nonzero((rgb != np.array(BG, np.uint8)).any(-1))
    out, _ = finish_hires(rgb, p, GAME, 640)
    oy, ox = np.nonzero(out[..., 3])
    assert (oy.min() + oy.max()) / 2 == pytest.approx((ys.min() + ys.max()) / 2 * 640 / 1024, abs=2)
    assert (ox.min() + ox.max()) / 2 == pytest.approx((xs.min() + xs.max()) / 2 * 640 / 1024, abs=2)

def test_bad_resolution_is_rejected():
    with pytest.raises(ValueError):
        finish_hires(figure(base()), base(), GAME, 600)
