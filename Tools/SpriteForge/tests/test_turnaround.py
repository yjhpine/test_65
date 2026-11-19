import numpy as np
import pytest

from spriteforge.turnaround import background_color, crop, find_views

BG = (238, 249, 252)
NAMES = ("LEFT", "RIGHT", "FRONT", "BACK")


def sheet(figures=4):
    """Four 'people' whose white socks almost vanish into the background, with labels and guide lines."""
    img = np.zeros((800, 1200, 3), np.uint8) + np.array(BG, np.uint8)
    boxes = []
    for i in range(figures):
        x0 = 120 + i * 270
        img[100:150, x0 + 20:x0 + 80] = (250, 220, 120)          # hair
        img[150:450, x0:x0 + 100] = (30, 30, 35)                 # hoodie
        img[450:600, x0 + 30:x0 + 70] = (255, 255, 255)          # sock: nearly background
        img[450:600, x0 + 28:x0 + 30] = (90, 90, 100)            # sock outline
        img[600:640, x0 + 25:x0 + 85] = (240, 190, 40)           # shoe
        img[680:692, x0 + 30:x0 + 70] = (90, 90, 110)            # label text under the figure
        boxes.append((x0, 100, x0 + 100, 640))
    img[300, :] = (200, 214, 222)                                # guide line across everything
    img[500, :] = (200, 214, 222)
    img[10:24, 8:60] = (90, 90, 110)                             # "150 cm"
    return img, boxes


def test_background_is_the_border_colour():
    img, _ = sheet()
    assert tuple(background_color(img)) == BG


def test_finds_four_views_left_to_right_with_socks_and_shoes_but_no_labels():
    img, boxes = sheet()
    views = find_views(img, NAMES)
    assert list(views) == list(NAMES)
    for name, (x0, y0, x1, y1) in zip(NAMES, boxes):
        bx0, by0, bx1, by1 = views[name]
        assert abs(bx0 - x0) <= 3 and abs(bx1 - x1) <= 3, name
        assert abs(by0 - y0) <= 3 and abs(by1 - y1) <= 3, name   # shoes kept, label (y 680) left out


def test_wrong_number_of_views_is_an_error():
    img, _ = sheet(figures=3)
    with pytest.raises(ValueError, match="3"):
        find_views(img, NAMES)


def test_crop_pads_and_stays_inside_the_image():
    img, _ = sheet()
    out = crop(img, (5, 5, 50, 60), pad=10)
    assert out.shape == (70, 60, 3)
