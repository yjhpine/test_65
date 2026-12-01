from pathlib import Path

import hashlib
from dataclasses import replace

import numpy as np
from scipy import ndimage

from spriteforge.keyart import (_guide_bands, BG, MIN_SCORE, add_outline, align, character_palette, despill, drop_floor_shadow,
                                finish_keyframe, fit, key_out, reference_canvas, score, snap_to_ground)
from spriteforge.poses import draw_guide, load_poses

_, POSES = load_poses(Path(__file__).resolve().parent.parent / "data" / "poses.json")
SETTINGS, _ = load_poses(Path(__file__).resolve().parent.parent / "data" / "poses.json")
GROUND_ROW = SETTINGS.ground_y * SETTINGS.scale + SETTINGS.scale - 1


def greenish(rgb):
    rgb = rgb.astype(int)
    return rgb[..., 1] - np.maximum(rgb[..., 0], rgb[..., 2])


def silhouette(pose_name):
    g = draw_guide(POSES[pose_name], SETTINGS).any(-1)
    return ndimage.binary_dilation(g, iterations=6)


def shifted(mask, dy, dx):
    return ndimage.shift(mask.astype(np.uint8), (dy, dx), order=0, mode="constant").astype(bool)


def test_green_background_with_a_gradient_and_shadow_is_removed():
    img = np.zeros((128, 128, 3), np.uint8)
    img[..., 1] = np.linspace(225, 255, 128)[None].astype(np.uint8)
    img[..., 2] = 20
    img[100:128, 20:110] = (10, 110, 10)               # dark green floor shadow
    img[30:90, 0:40] = (30, 30, 35)                    # hoodie touching the border
    img[90:128, 10:30] = (240, 190, 40)                # yellow shoe touching the border
    img[40:60, 60:80] = (255, 255, 255)                # white sock
    img[60:61, 60:80] = (30, 140, 30)                  # anti-aliased edge into the background
    mask = key_out(img)
    expected = np.zeros((128, 128), bool)
    expected[30:90, 0:40] = expected[90:128, 10:30] = expected[40:60, 60:80] = True
    assert np.array_equal(mask, expected)


def test_despill_leaves_no_green_cast_and_keeps_yellow_and_white():
    rgb = np.array([[[40, 120, 40], [240, 190, 40], [255, 255, 255], [250, 220, 120]]], np.uint8)
    out = despill(rgb)
    assert (greenish(out) <= 0).all()
    assert np.array_equal(out[0, 1:], rgb[0, 1:])


def test_a_silhouette_drawn_on_the_guide_fits_and_a_moved_one_does_not():
    mask = silhouette("punch")
    assert fit(mask, POSES["punch"], SETTINGS)["coverage"] >= 0.9
    assert fit(shifted(mask, 0, 200), POSES["punch"], SETTINGS)["coverage"] < 0.5


def test_align_snaps_grounded_soles_to_the_ground_row_and_recentres():
    mask = shifted(silhouette("guard"), 20, 40)
    rgb = np.where(mask[..., None], np.uint8(30), np.array(BG, np.uint8))
    out, out_mask, info = align(rgb, mask, POSES["guard"], SETTINGS)
    rows = np.nonzero(out_mask.any(1))[0]
    assert rows.max() == GROUND_ROW
    assert abs(info["dx"] + 40) <= 4
    assert any("moved" in w for w in info["warnings"])          # 40 px is more than 2 cells
    assert (out[~out_mask] == BG).all()


def test_align_places_an_airborne_pose_by_its_shape():
    mask = shifted(silhouette("jump_apex"), 30, -20)
    rgb = np.where(mask[..., None], np.uint8(30), np.array(BG, np.uint8))
    _, out_mask, info = align(rgb, mask, POSES["jump_apex"], SETTINGS)
    assert abs(info["dy"] + 30) <= 4 and abs(info["dx"] - 20) <= 4
    assert fit(out_mask, POSES["jump_apex"], SETTINGS)["coverage"] >= 0.9


def thick(pose_name):
    g = draw_guide(POSES[pose_name], SETTINGS).any(-1)
    return ndimage.binary_dilation(g, iterations=10)


def test_a_drawn_figure_passes_but_a_stick_figure_or_unkeyed_background_does_not():
    good = fit(thick("jump_apex"), POSES["jump_apex"], SETTINGS)
    assert score(good) >= MIN_SCORE
    stick = fit(draw_guide(POSES["jump_apex"], SETTINGS).any(-1), POSES["jump_apex"], SETTINGS)
    assert stick["fill"] < 0.5 and score(stick) < MIN_SCORE
    full = fit(np.ones((1024, 1024), bool), POSES["stand"], SETTINGS)
    assert score(full) < MIN_SCORE


def test_align_warns_when_the_background_was_not_removed():
    mask = np.ones((1024, 1024), bool)
    rgb = np.zeros((1024, 1024, 3), np.uint8) + 240
    _, _, info = align(rgb, mask, POSES["stand"], SETTINGS)
    assert any("background" in w for w in info["warnings"])


def test_a_neutral_shadow_under_the_feet_does_not_lift_the_figure():
    mask = thick("guard")
    sole = int(np.nonzero(mask.any(1))[0].max())
    cols = np.nonzero(mask[sole])[0]
    rgb = np.where(mask[..., None], np.uint8(30), np.array(BG, np.uint8))
    rgb[sole + 1:sole + 45, cols.min() - 120:cols.max() + 120] = (110, 110, 110)   # flat grey floor shadow
    m = key_out(rgb)
    _, out_mask, info = align(rgb, m, POSES["guard"], SETTINGS)
    assert abs(info["dy"]) <= 1.5 * SETTINGS.scale + (GROUND_ROW - sole)
    assert not out_mask[GROUND_ROW + SETTINGS.scale + 1:].any()
    assert any("shadow" in w or "ground" in w for w in info["warnings"])


def test_a_black_floor_shadow_under_light_soles_is_dropped_and_the_shoes_kept():
    rgb = np.zeros((1024, 1024, 3), np.uint8) + np.array(BG, np.uint8)
    rgb[300:500, 400:620] = (30, 30, 35)                     # wide hoodie far above the feet
    rgb[500:900, 480:520] = (30, 30, 35)                     # dark leg
    yy, xx = np.ogrid[:1024, :1024]
    rgb[((xx - 515) / 85.0) ** 2 + ((yy - 933) / 12.0) ** 2 <= 1] = (5, 5, 5)   # floor shadow
    rgb[900:925, 470:560] = (240, 190, 40)                   # shoe
    rgb[925:930, 470:560] = (250, 250, 250)                  # white sole
    mask = key_out(rgb)
    out, removed = drop_floor_shadow(rgb, mask, SETTINGS)
    assert removed > 0
    assert not out[931:].any()                               # nothing below the sole
    assert not out[880:, :470].any() and not out[880:, 561:].any()  # the wings are gone
    shoe = (rgb == (240, 190, 40)).all(-1)
    assert (out & shoe).sum() == shoe.sum()
    assert out[600, 500]


def test_score_prefers_better_coverage_and_size():
    good = {"coverage": 0.95, "fill": 0.9, "precision": 0.98, "height_ratio": 1.02}
    small = {"coverage": 0.95, "fill": 0.9, "precision": 0.98, "height_ratio": 0.8}
    off = {"coverage": 0.6, "fill": 0.9, "precision": 0.98, "height_ratio": 1.0}
    assert score(good) > score(small) and score(good) > score(off)


def view_sheet():
    """A pale turnaround panel: dark body, white socks inside outlines, yellow shoes."""
    img = np.zeros((420, 160, 3), np.uint8) + np.array((235, 248, 251), np.uint8)
    img[20:60, 50:110] = (250, 220, 120)
    img[60:230, 40:120] = (30, 30, 35)
    img[230:360, 62:98] = (255, 255, 255)
    img[230:360, 60:62] = img[230:360, 98:100] = (80, 80, 90)
    img[360:395, 55:115] = (240, 190, 40)
    img[300, :] = (205, 218, 226)                     # guide line
    return img


def test_reference_canvas_puts_the_view_at_standing_height_on_the_ground():
    out = reference_canvas(view_sheet(), SETTINGS)
    size = SETTINGS.canvas * SETTINGS.scale
    assert out.shape == (size, size, 3)
    fg = greenish(out) < 100
    rows = np.nonzero(fg.any(1))[0]
    assert rows.max() == GROUND_ROW
    assert abs((rows.max() - rows.min() + 1) - SETTINGS.height_px * SETTINGS.scale) <= SETTINGS.scale
    assert (out[fg] == (255, 255, 255)).all(-1).sum() > 1000  # socks kept, not keyed away
    assert (greenish(out[fg]) <= 0).all()


def test_character_palette_is_deterministic_small_and_has_no_background():
    rng = np.random.default_rng(3)
    img = np.zeros((64, 64, 3), np.uint8) + np.array(BG, np.uint8)
    img[10:58, 20:44] = rng.integers(0, 255, (48, 24, 3), dtype=np.uint8)
    img[..., 1] = np.where(greenish(img) > 0, np.maximum(img[..., 0], img[..., 2]), img[..., 1])
    img[:5] = BG
    a = character_palette(img, max_colors=32)
    b = character_palette(img, max_colors=32)
    assert np.array_equal(a, b) and 0 < len(a) <= 32
    assert not any(tuple(c) == BG for c in a)


def test_palette_from_a_shrunk_picture_has_no_green_blends():
    img = np.zeros((64, 64, 3), np.uint8) + np.array(BG, np.uint8)
    img[10:50, 20:40] = (30, 30, 35)
    img[10:50, 19] = (20, 70, 25)                       # edge pixel blended with the green
    img[10:50, 40] = (120, 200, 110)
    pal = character_palette(img)
    assert (greenish(pal[None]) <= 0).all()


def test_finished_keyframe_has_no_green_cast_and_background_stays_transparent():
    palette = np.array([(30, 30, 35), (40, 90, 40), (250, 250, 250)], np.uint8)  # a green-ish entry on purpose
    img = np.zeros((64, 64, 3), np.uint8) + np.array(BG, np.uint8)
    img[10:50, 20:40] = (30, 30, 35)
    img[10:50, 19] = (38, 92, 42)                       # blend: should become the dark colour, not green
    out = finish_keyframe(img, palette)
    assert out[0, 0, 3] == 0
    assert (out[20, 19, :3] == (30, 30, 35)).all()


def test_outline_wraps_the_figure_in_the_darkest_palette_colour():
    palette = np.array([(240, 230, 200), (20, 20, 28), (120, 60, 60)], np.uint8)
    key = np.zeros((16, 16, 4), np.uint8)
    key[6:9, 6:9] = (240, 230, 200, 255)
    out = add_outline(key, palette)
    assert (out[..., 3] == 255).sum() == 9 + 12               # 4-neighbour ring, corners left open
    ring = (out[..., 3] == 255) & (key[..., 3] == 0)
    assert (out[ring][:, :3] == (20, 20, 28)).all()
    assert (out[6:9, 6:9] == key[6:9, 6:9]).all()


def test_snap_puts_the_lowest_opaque_row_on_the_ground():
    key = np.zeros((64, 64, 4), np.uint8)
    key[20:56, 30:34] = (10, 10, 10, 255)
    out = snap_to_ground(key, SETTINGS)
    rows = np.nonzero(out[..., 3].any(1))[0]
    assert rows.max() == SETTINGS.ground_y and len(rows) == 36


def test_finished_keyframe_is_binary_alpha_inside_the_palette():
    palette = np.array([(20, 20, 30), (250, 220, 120), (255, 255, 255)], np.uint8)
    img = np.zeros((64, 64, 3), np.uint8) + np.array(BG, np.uint8)
    img[10:40, 20:40] = (25, 22, 33)
    img[40:58, 25:35] = (248, 218, 125)
    out = finish_keyframe(img, palette)
    assert out.shape == (64, 64, 4)
    assert set(np.unique(out[..., 3])) <= {0, 255}
    used = {tuple(c) for c in out[out[..., 3] == 255][:, :3]}
    assert used <= {tuple(c) for c in palette}
    assert out[0, 0, 3] == 0 and out[20, 30, 3] == 255


OLD_BANDS_SHA = "28f6359be6ed533a4d6344d6a7a2e969f665b6fcc1f7b03876a22d6a2fac0a8e"  # 바꾸기 전 코드로 잰 값


def test_old_pose_bands_are_unchanged():
    h = hashlib.sha256()
    for n in sorted(POSES):
        narrow, wide = _guide_bands(POSES[n], SETTINGS, 3)
        h.update(np.packbits(narrow).tobytes()); h.update(np.packbits(wide).tobytes())
    assert h.hexdigest() == OLD_BANDS_SHA


def test_a_drawn_sword_does_not_lower_precision():
    p = POSES["punch"]
    w = p.points["l_wrist"]
    armed = replace(p, sword=(w, (min(63.0, w[0] + 14), w[1])))
    mask = ndimage.binary_dilation(draw_guide(armed, SETTINGS).any(-1), iterations=6)
    with_band = fit(mask, armed, SETTINGS)["precision"]
    without = fit(mask, p, SETTINGS)["precision"]
    assert with_band >= 0.95 and with_band > without + 0.02
