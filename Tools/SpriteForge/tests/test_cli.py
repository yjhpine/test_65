import numpy as np
from PIL import Image

from cli import main
from helpers import make_sprite


def write_frames(d, n=3):
    d.mkdir()
    s = make_sprite()
    for i in range(n):
        big = np.repeat(np.repeat(s, 8, 0), 8, 1)
        Image.fromarray(big).save(d / f"in-{i:02d}.png")


def test_cli_clean_folder(tmp_path):
    write_frames(tmp_path / "in")
    rc = main(["clean", "--frames", str(tmp_path / "in"), "--grid", "8", "--name", "cli",
               "--out", str(tmp_path / "out"), "--no-aseprite"])
    sheet = next((tmp_path / "out" / "SpriteForge").glob("cli_*/cli_sheet.png"))
    assert rc == 0 and Image.open(sheet).size == (48, 16)
    assert np.array_equal(np.asarray(Image.open(sheet))[:, :16], make_sprite())


def test_cli_clean_sheet(tmp_path):
    big = np.repeat(np.repeat(make_sprite(), 8, 0), 8, 1)
    Image.fromarray(np.concatenate([big] * 3, 1)).save(tmp_path / "s.png")
    rc = main(["clean", "--sheet", str(tmp_path / "s.png"), "--count", "3", "--grid", "8", "--name", "cs",
               "--out", str(tmp_path / "o"), "--no-aseprite"])
    assert rc == 0


def test_cli_clean_rgb_input_uses_background(tmp_path):
    s = make_sprite()
    rgb = np.where(s[..., 3:] > 0, s[..., :3], np.array([0, 255, 0], np.uint8)).astype(np.uint8)
    d = tmp_path / "in"
    d.mkdir()
    Image.fromarray(np.repeat(np.repeat(rgb, 8, 0), 8, 1)).save(d / "a.png")
    rc = main(["clean", "--frames", str(d), "--grid", "8", "--name", "rgb", "--out", str(tmp_path / "o"),
               "--background", "00ff00", "--no-aseprite"])
    sheet = next((tmp_path / "o" / "SpriteForge").glob("rgb_*/rgb_sheet.png"))
    assert rc == 0 and np.array_equal(np.asarray(Image.open(sheet)), s)


def test_cli_rejects_non_divisible_grid(tmp_path):
    write_frames(tmp_path / "in")
    assert main(["clean", "--frames", str(tmp_path / "in"), "--grid", "7", "--name", "x",
                 "--out", str(tmp_path), "--no-aseprite"]) == 1
