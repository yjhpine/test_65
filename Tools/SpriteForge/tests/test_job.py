import json

import pytest

from helpers import fake_segment, make_sprite, make_sprite_b
from spriteforge.aseprite import find_aseprite
from spriteforge.job import export_result
from spriteforge.pipeline import clean_frames, pick_frames, prepare

EXE = find_aseprite()
pytestmark = pytest.mark.skipif(EXE is None, reason="Aseprite not installed")


def run_export(tmp_path, open_after):
    p = prepare([make_sprite(), make_sprite_b()])
    segs = [fake_segment(p.keyframes[0], p.keyframes[1], 9)]
    picked, stitched, picks = pick_frames(p, segs, 4)
    frames = clean_frames(p, picked)
    calls = []
    out_dir, written = export_result(p, frames, picked, stitched, picks, [], {"motion": "x"}, name="job", fps=12,
                                     out_base=tmp_path, exe=EXE, open_after=open_after,
                                     launcher=lambda exe, path: calls.append(path))
    return out_dir, written, calls


def test_export_result_opens_aseprite_when_asked(tmp_path):
    out_dir, written, calls = run_export(tmp_path, True)
    assert calls == [out_dir / "job.aseprite"] and (out_dir / "job.aseprite").is_file()
    manifest = json.loads(written["manifest"].read_text(encoding="utf-8"))
    assert manifest["settings"]["frames"] == 4 and manifest["picks"][0]["keyframe"] == 0


def test_export_result_does_not_open_when_off(tmp_path):
    out_dir, _, calls = run_export(tmp_path, False)
    assert calls == [] and (out_dir / "job.aseprite").is_file()


def test_export_records_the_size_of_the_frames_it_wrote(tmp_path):
    p = prepare([make_sprite(), make_sprite_b()])
    segs = [fake_segment(p.keyframes[0], p.keyframes[1], 9)]
    picked, stitched, picks = pick_frames(p, segs, 4)
    frames = [f[::2, ::2] for f in clean_frames(p, picked)]   # what a downscale step hands over
    _, written = export_result(p, frames, picked, stitched, picks, [], {"motion": "x"}, name="small", fps=12,
                               out_base=tmp_path, exe=EXE, open_after=False)
    manifest = json.loads(written["manifest"].read_text(encoding="utf-8"))
    assert manifest["settings"]["output_frame"] == [8, 8]
