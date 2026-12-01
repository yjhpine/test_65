import numpy as np

from spriteforge.palette import BG_WARN_DISTANCE, extract_palette, pick_background


def px(rows):
    return np.array(rows, np.uint8)


def test_extract_palette_returns_exact_colors_when_under_limit():
    img = px([[(10, 20, 30, 255), (200, 0, 0, 255)], [(10, 20, 30, 255), (0, 0, 0, 0)]])
    assert [tuple(int(v) for v in c) for c in extract_palette([img])] == [(10, 20, 30), (200, 0, 0)]


def test_extract_palette_ignores_semi_transparent():
    img = px([[(0, 255, 0, 127), (9, 9, 9, 128)]])
    assert [tuple(int(v) for v in c) for c in extract_palette([img])] == [(9, 9, 9)]


def test_extract_palette_unions_all_keyframes():
    a = px([[(1, 2, 3, 255)]])
    b = px([[(200, 100, 50, 255)]])
    assert len(extract_palette([a, b])) == 2


def test_extract_palette_reduces_to_limit_deterministically():
    g = np.zeros((10, 10, 4), np.uint8)
    g[..., 0] = np.arange(100).reshape(10, 10) * 2
    g[..., 3] = 255
    p1 = extract_palette([g], max_colors=8)
    p2 = extract_palette([g], max_colors=8)
    assert len(p1) <= 8 and p1.dtype == np.uint8 and np.array_equal(p1, p2)


def test_pick_background_avoids_palette():
    bg, _ = pick_background(np.array([(255, 0, 255), (250, 10, 250)], np.uint8))
    assert bg != (255, 0, 255)
    bg, _ = pick_background(np.array([(10, 250, 10)], np.uint8))
    assert bg != (0, 255, 0)


def test_pick_background_reports_close_candidates():
    _, d = pick_background(np.array([(255, 0, 255), (0, 255, 0), (0, 0, 255)], np.uint8))
    assert d < BG_WARN_DISTANCE
