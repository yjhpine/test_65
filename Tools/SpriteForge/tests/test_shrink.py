import numpy as np
import pytest

from spriteforge.shrink import finish_downscaled

BG = (0, 0, 255)
GRAY, GRAY2 = (40, 40, 45), (52, 50, 56)       # two close hoodie shades
SKIN, RED = (230, 180, 140), (200, 20, 20)
PAL = np.array([GRAY, GRAY2, SKIN, RED], np.uint8)


def canvas(h=7, w=7, fill=BG):
    return np.tile(np.array(fill, np.uint8), (h, w, 1))


def test_snaps_to_palette_and_keys_background():
    img = canvas(2, 2)
    img[0, 0] = (44, 41, 47)      # near GRAY
    img[0, 1] = (10, 10, 240)     # near the background
    img[1, 0] = (228, 182, 139)   # near SKIN
    out = finish_downscaled([img], PAL, BG, tidy=False)[0]
    assert out.shape == (2, 2, 4) and out.dtype == np.uint8
    assert tuple(out[0, 0]) == GRAY + (255,)
    assert tuple(out[1, 0]) == SKIN + (255,)
    assert out[0, 1, 3] == 0 and out[1, 1, 3] == 0
    assert (out[out[..., 3] == 0][:, :3] == 0).all()


def test_lone_off_shade_pixel_joins_its_neighbours():
    img = canvas(fill=GRAY)
    img[3, 3] = GRAY2
    out = finish_downscaled([img], PAL, BG)[0]
    assert tuple(out[3, 3, :3]) == GRAY


def test_lone_distinct_pixel_is_kept():
    img = canvas(fill=SKIN)
    img[3, 3] = RED               # an eye
    out = finish_downscaled([img], PAL, BG)[0]
    assert tuple(out[3, 3, :3]) == RED


def test_lone_speck_is_removed():
    img = canvas()
    img[3, 3] = SKIN
    out = finish_downscaled([img], PAL, BG)[0]
    assert out[3, 3, 3] == 0


def test_pinhole_is_filled():
    img = canvas(fill=SKIN)
    img[3, 3] = BG
    out = finish_downscaled([img], PAL, BG)[0]
    assert tuple(out[3, 3]) == SKIN + (255,)


def test_tidy_reads_the_input_not_its_own_edits():
    # two adjacent off-shade pixels support each other, so neither is lone
    img = canvas(fill=GRAY)
    img[3, 3] = img[3, 4] = GRAY2
    out = finish_downscaled([img], PAL, BG)[0]
    assert tuple(out[3, 3, :3]) == GRAY2 and tuple(out[3, 4, :3]) == GRAY2


def test_accepts_rgba_input_and_rejects_empty_palette():
    img = np.dstack([canvas(fill=SKIN), np.full((7, 7), 255, np.uint8)])
    assert finish_downscaled([img], PAL, BG)[0][..., 3].min() == 255
    with pytest.raises(ValueError):
        finish_downscaled([canvas()], np.zeros((0, 3), np.uint8), BG)
