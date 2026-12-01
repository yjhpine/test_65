import numpy as np
import pytest
from PIL import Image
from spriteforge.color import oklab
from spriteforge.weapon import find_guard, read_weapon

BROWN, YELLOW, SILVER = (90, 55, 30), (230, 190, 40), (200, 205, 215)

def upright(h=600, w=30, grip=BROWN, guard=YELLOW):
    """A vertical sword, handle at the bottom: grip 25%, guard 3%, blade the rest."""
    a = np.zeros((h, w, 3), np.uint8)
    a[:int(0.72 * h)] = SILVER
    a[int(0.72 * h):int(0.75 * h)] = guard
    a[int(0.75 * h):] = grip
    return a

def sheet(n=4, bg=(240, 240, 240), grip=BROWN, guard=YELLOW):
    img = np.zeros((800, 200 * n, 3), np.uint8) + np.array(bg, np.uint8)
    for i in range(n):
        img[100:700, 85 + 200 * i:115 + 200 * i] = upright(grip=grip, guard=guard)
    return img

def near(colors, rgb, d=0.05):
    return (np.linalg.norm(oklab(colors / 255) - oklab(np.array(rgb, np.float32) / 255), axis=-1) < d).any()

def test_four_upright_views_give_a_horizontal_side_with_the_handle_left():
    w, ref = read_weapon(sheet(), ["SIDE", "EDGE", "FRONT", "BACK"], "SIDE")
    L = w.length
    assert w.side.shape[0] < L / 4 and L == pytest.approx(600, abs=6)
    left = w.side[:, :int(0.2 * L)][w.side[:, :int(0.2 * L), 3] > 0][:, :3].mean(0)
    assert np.abs(left - BROWN).max() < 20
    assert w.guard[0] == pytest.approx(0.28 * L, abs=0.03 * L) and w.grip[0] == pytest.approx(0.12 * L, abs=2)
    assert near(w.blade_colors, SILVER) and not near(w.blade_colors, BROWN)
    assert ref.shape[2] == 3 and (ref[0, 0] == 255).all()

def test_a_tilted_single_view_with_the_handle_on_the_left():
    s = Image.fromarray(upright()).rotate(-70, expand=True, fillcolor=(240, 240, 240))  # handle ends up left
    img = np.asarray(s)
    w, _ = read_weapon(img, ["SIDE"], "SIDE", grip_side="left")
    assert w.side.shape[0] < w.length / 4
    assert np.abs(w.side[:, 5][w.side[:, 5, 3] > 0][:, :3].mean(0) - BROWN).max() < 30

def test_handle_on_top_is_flipped_to_the_left():
    w, _ = read_weapon(sheet()[::-1].copy(), ["A", "B", "C", "D"], "A", grip_side="top")
    assert np.abs(w.side[:, 5][w.side[:, 5, 3] > 0][:, :3].mean(0) - BROWN).max() < 20

def test_a_thin_blade_survives():
    img = np.zeros((800, 1000, 3), np.uint8) + 240
    img[100:700, 490:510] = upright(w=20)  # 2% of the width
    w, _ = read_weapon(img, ["SIDE"], "SIDE")
    assert w.length == pytest.approx(600, abs=6)

def test_transparent_png_on_black_with_a_dark_grip():
    w, _ = read_weapon(sheet(bg=(0, 0, 0), grip=(60, 40, 30)), ["A", "B", "C", "D"], "A")
    assert w.guard is not None and w.length == pytest.approx(600, abs=6)

def test_a_spear_without_a_distinct_grip_has_no_guard():
    w, _ = read_weapon(sheet(grip=SILVER, guard=SILVER), ["A", "B", "C", "D"], "A")
    assert w.guard is None

def test_wrong_view_count_is_an_error():
    with pytest.raises(ValueError, match="views"):
        read_weapon(sheet(3), ["A", "B", "C", "D"], "A")


OUTLINE = (20, 20, 24)

def outlined_tilted(scale=4, outline_px=8, tilt=4):
    """The upright() sword at 4x with a dark outline around grip, guard and blade, slightly tilted, LANCZOS-downsampled."""
    h, w = 600 * scale, 30 * scale
    inner = upright(h, w)
    o = outline_px
    big = np.zeros((h + 2 * o, w + 2 * o, 3), np.uint8) + np.array(OUTLINE, np.uint8)
    big[o:o + h, o:o + w] = inner
    img = Image.fromarray(big)
    canvas = Image.new("RGB", (img.width + 400 * scale // 4 * 2, img.height + 200), (240, 240, 240))
    canvas.paste(img, ((canvas.width - img.width) // 2, 100))
    canvas = canvas.rotate(tilt, resample=Image.BICUBIC, fillcolor=(240, 240, 240))
    small = canvas.resize((canvas.width // scale, canvas.height // scale), Image.LANCZOS)
    return np.asarray(small)

@pytest.mark.parametrize("outline_px", [2, 8])
def test_outlined_antialiased_tilted_blade_finds_the_guard_and_clean_colors(outline_px):
    w, _ = read_weapon(outlined_tilted(outline_px=outline_px), ["SIDE"], "SIDE")
    L = w.length
    assert w.guard is not None
    assert w.guard[0] == pytest.approx(0.28 * L, abs=0.04 * L)
    dist = np.linalg.norm(oklab(w.blade_colors / 255) - oklab(np.array(OUTLINE, np.float32) / 255), axis=-1)
    assert (dist > 0.1).all()
    assert near(w.blade_colors, SILVER, 0.08)
