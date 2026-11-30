import numpy as np
from spriteforge.references import references, side_by_side

def block(h, w, v):
    return np.full((h, w, 3), v, np.uint8)

def test_side_by_side_matches_heights_and_keeps_order():
    out = side_by_side(block(100, 40, 10), block(50, 30, 200), gap=8)
    assert out.shape == (116, 8 + 40 + 8 + 60 + 8, 3)
    assert (out[50, 8 + 20] == 10).all() and (out[50, 8 + 40 + 8 + 30] == 200).all() and (out[0, 0] == 255).all()

def test_without_a_weapon_the_three_pictures_are_unchanged():
    s, f, g = block(10, 5, 1), block(10, 5, 2), block(16, 16, 3)
    assert all(a is b for a, b in zip(references(s, f, g), (s, f, g)))

def test_with_a_weapon_picture_one_has_both_views_and_two_is_the_weapon():
    s, f, g, w = block(10, 5, 1), block(10, 5, 2), block(16, 16, 3), block(4, 20, 4)
    a, b, c = references(s, f, g, w)
    assert a.shape[1] > s.shape[1] + f.shape[1] and b is w and c is g
