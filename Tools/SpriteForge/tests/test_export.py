import json
from datetime import datetime

import numpy as np
import pytest
from PIL import Image

from spriteforge.export import make_output_dir, validate_name, write_outputs


@pytest.mark.parametrize("bad", ["", "달리기", "a b", "../x", "x" * 81])
def test_validate_name_rejects(bad):
    with pytest.raises(ValueError):
        validate_name(bad)


def test_validate_name_accepts():
    assert validate_name("run_right-01") == "run_right-01"


def test_make_output_dir_never_overwrites(tmp_path):
    now = datetime(2026, 11, 18, 9, 5, 7)
    a = make_output_dir(tmp_path, "run", now)
    b = make_output_dir(tmp_path, "run", now)
    assert a == tmp_path / "SpriteForge" / "run_20261118_090507" and b.name == "run_20261118_090507_2"
    assert a.is_dir() and b.is_dir()


def test_write_outputs(tmp_path):
    frames = [np.full((2, 4, 4), (i * 40, 0, 0, 255), np.uint8) for i in range(3)]
    raw = [np.zeros((16, 32, 3), np.uint8)] * 3
    stitched = np.stack([np.full((16, 32, 3), i * 40, np.uint8) for i in range(5)])
    r = write_outputs(tmp_path, "run", frames, raw, stitched, {"한글": "값"})
    assert Image.open(r["sheet"]).size == (12, 2)
    assert [p.name for p in r["frame_files"]] == ["run-00.png", "run-01.png", "run-02.png"]
    video = Image.open(r["raw_dir"] / "run_stitched.webp")
    assert video.n_frames == 5
    total = 0
    for i in range(video.n_frames):
        video.seek(i)
        video.load()
        total += video.info["duration"]
    assert total == 5 * 62
    assert json.loads(r["manifest"].read_text(encoding="utf-8")) == {"한글": "값"}
