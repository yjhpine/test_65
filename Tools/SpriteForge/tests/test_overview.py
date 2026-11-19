from PIL import Image

from spriteforge.overview import compare, keyframe_sheet, write_gif


def frames(tmp_path, name, n, size=64):
    out = []
    for i in range(n):
        p = tmp_path / f"{name}-{i:02d}.png"
        Image.new("RGBA", (size, size), (i * 20, 0, 0, 255)).save(p)
        out.append(p)
    return out


def test_keyframe_sheet_has_one_labelled_tile_per_pose(tmp_path):
    items = [(f"pose{i}", p) for i, p in enumerate(frames(tmp_path, "k", 5))]
    img = keyframe_sheet(items, scale=4, columns=3)
    assert img.width == 3 * (64 * 4 + 8) + 8
    assert img.height == 2 * (64 * 4 + 24) + 8


def test_compare_puts_project_above_new_at_the_same_scale(tmp_path):
    img = compare(frames(tmp_path, "old", 8), frames(tmp_path, "new", 10), scale=3)
    assert img.width == 10 * (64 * 3 + 4) + 4 + 80
    assert img.height == 2 * (64 * 3 + 4) + 4


def test_gif_has_every_frame(tmp_path):
    out = tmp_path / "a.gif"
    write_gif(frames(tmp_path, "g", 6), out, fps=12, scale=2)
    im = Image.open(out)
    assert im.n_frames == 6 and im.size == (128, 128)
