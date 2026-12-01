import numpy as np
import pytest
from PIL import Image, ImageFilter

from helpers import make_sprite
from spriteforge.canvas import place_keyframe, plan_canvas
from spriteforge.clean import clean_frame, diagnose, validate_frame
from spriteforge.palette import extract_palette

BG = (255, 0, 255)


def degrade(c):
    img = Image.fromarray(c).filter(ImageFilter.GaussianBlur(1.5))
    a = np.asarray(img).astype(np.float32) + np.random.default_rng(0).normal(0, 8, c.shape)
    a[..., 0] += 6
    return np.clip(a, 0, 255).astype(np.uint8)


@pytest.mark.parametrize("despeckle", [0.0, 0.035])
def test_clean_recovers_degraded_sprite(despeckle):
    s = make_sprite()
    plan = plan_canvas(16, 16, grid=8)
    pal = extract_palette([s])
    out = clean_frame(degrade(place_keyframe(s, 1, plan, BG)), plan, pal, BG, despeckle)
    assert np.array_equal(out, s)          # tolerance 0: synthetic degradation keeps cell centers
    validate_frame(out, pal)


@pytest.mark.parametrize("bg_pixels,opaque", [(25, True), (32, True), (39, False)])
def test_fringe_majority_rule(bg_pixels, opaque):
    plan = plan_canvas(1, 1, grid=8)
    c = np.zeros((16, 16, 3), np.uint8)
    c[:] = BG
    cell = np.full((64, 3), (200, 40, 40), np.uint8)
    cell[:bg_pixels] = BG
    c[:8, :8] = cell.reshape(8, 8, 3)
    out = clean_frame(c, plan, np.array([(200, 40, 40)], np.uint8), BG, 0.0)
    assert (out[0, 0, 3] == 255) == opaque


def test_clean_crops_padding():
    plan = plan_canvas(50, 37, grid=13)
    out = clean_frame(np.full((496, 656, 3), BG, np.uint8), plan, np.array([(1, 2, 3)], np.uint8), BG)
    assert out.shape == (37, 50, 4) and (out == 0).all()


def test_validate_frame_rejects():
    pal = np.array([(1, 2, 3)], np.uint8)
    with pytest.raises(ValueError):
        validate_frame(np.array([[(1, 2, 3, 128)]], np.uint8), pal)
    with pytest.raises(ValueError):
        validate_frame(np.array([[(9, 9, 9, 255)]], np.uint8), pal)


def test_diagnose_reports_shift_and_empty():
    s = make_sprite()
    shifted = np.roll(s, 2, axis=1)
    empty = np.zeros_like(s)
    d = diagnose([s, shifted, empty], keyframe_slots=[0])
    assert d[1]["d_centroid"][0] == pytest.approx(2.0) and d[1]["d_bottom"] == 0
    assert d[2]["bbox"] is None
