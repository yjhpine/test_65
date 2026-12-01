import numpy as np
import pytest
from PIL import Image

from spriteforge.aseprite import build_aseprite, find_aseprite, inspect

EXE = find_aseprite()
pytestmark = pytest.mark.skipif(EXE is None, reason="Aseprite not installed")


def test_build_and_inspect_roundtrip_with_spaces_and_korean(tmp_path):
    d = tmp_path / "테스트 폴더"
    d.mkdir()
    pal = np.array([(255, 0, 0), (0, 0, 255)], np.uint8)
    files = []
    for i in range(3):
        p = d / f"f-{i:02d}.png"
        Image.fromarray(np.full((2, 2, 4), (255, 0, 0, 255), np.uint8)).save(p)
        files.append(p)
    out = build_aseprite(EXE, files, d / "run.aseprite", fps=12, tag="run", palette=pal, loop=True)
    info = inspect(EXE, out)
    assert info["frames"] == 3 and info["durations_ms"] == [83, 83, 83]
    assert info["tags"] == [{"name": "run", "from": 0, "to": 2, "aniDir": "forward", "repeats": 0}]
    assert info["palette"][:2] == ["ff0000", "0000ff"]


def test_non_loop_tag_plays_once(tmp_path):
    p = tmp_path / "f-00.png"
    Image.fromarray(np.zeros((2, 2, 4), np.uint8)).save(p)
    out = build_aseprite(EXE, [p], tmp_path / "once.aseprite", 12, "hit", np.array([(1, 2, 3)], np.uint8), loop=False)
    assert inspect(EXE, out)["tags"][0]["repeats"] == 1
