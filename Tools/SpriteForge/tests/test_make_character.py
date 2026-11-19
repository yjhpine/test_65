import json
from pathlib import Path

import numpy as np
from PIL import Image
import pytest

from build_keyframe_workflow import KEY_SAVE_ID
from build_workflow import EXPORT_ID
from make_character import pick_candidate, run_character
from spriteforge.character import load_anims
from spriteforge.keyfiles import key_paths
from spriteforge.poses import load_poses

HERE = Path(__file__).resolve().parent.parent
_, POSES = load_poses(HERE / "data" / "poses.json")
ANIMS = load_anims(HERE / "data" / "anims.json", POSES)


class FakeComfy:
    """Writes what the real nodes would write; scores candidates so seed 8 wins for 'punch'."""

    def __init__(self, root: Path):
        self.input_dir, self.output_dir = root / "input", root / "output"
        self.input_dir.mkdir(parents=True)
        self.output_dir.mkdir(parents=True)
        self.calls = []

    def run(self, api: dict) -> dict:
        if KEY_SAVE_ID in api and api[KEY_SAVE_ID]["class_type"] == "SpriteForgeKeySave":
            s = api[KEY_SAVE_ID]["inputs"]
            pose = api["5"]["inputs"]["pose"]
            self.calls.append(("key", pose, s["seed"]))
            p = key_paths(self.output_dir, s["folder"], pose, s["seed"])
            p["key"].parent.mkdir(parents=True, exist_ok=True)
            img = np.zeros((64, 64, 4), np.uint8)
            img[20:58, 28:36] = (s["seed"], 10, 10, 255)
            Image.fromarray(img, "RGBA").save(p["key"])
            good = 0.9 if (pose == "punch") == (s["seed"] == 8) else 0.5
            p["report"].write_text(json.dumps({"score": good, "warnings": []}), encoding="utf-8")
            assert s["publish"] is False
            return {"outputs": {KEY_SAVE_ID: {"text": [str(p["key"])]}}}
        e = api[EXPORT_ID]["inputs"]
        self.calls.append(("anim", e["name"]))
        out = self.output_dir / "SpriteForge" / f"{e['name']}_x"
        (out / "frames").mkdir(parents=True, exist_ok=True)
        n = api["30"]["inputs"]["frames"]
        for i in range(n):
            Image.new("RGBA", (64, 64), (i * 10, 0, 0, 255)).save(out / "frames" / f"{e['name']}-{i:02d}.png")
        return {"outputs": {EXPORT_ID: {"text": [str(out)]}}}

    def free(self):
        self.calls.append(("free",))


@pytest.fixture
def turnaround(tmp_path):
    p = tmp_path / "turn.webp"
    Image.new("RGB", (40, 20), (200, 230, 240)).save(p)
    return p


def subset(*names):
    return [a for a in ANIMS if a.name in names]


def test_pick_candidate_takes_the_best_score_first_on_ties():
    assert pick_candidate([{"score": 0.5}, {"score": 0.9}, {"score": 0.9}]) == 1


def test_order_is_poses_then_free_then_anims_and_each_pose_once(tmp_path, turnaround):
    c = FakeComfy(tmp_path)
    index = run_character(c, turnaround=turnaround, character="hoodie", anims=subset("AttackNomerl", "AttackUP"),
                          poses=POSES, seed=7, candidates=2, project_root=tmp_path)
    kinds = [x[0] for x in c.calls]
    assert kinds == ["key"] * 6 + ["free"] + ["anim"] * 2       # guard, punch, uppercut x 2 seeds
    assert [x[1] for x in c.calls if x[0] == "key"] == ["guard", "guard", "punch", "punch", "uppercut", "uppercut"]
    assert set(index["anims"]) == {"AttackNomerl", "AttackUP"}


def test_best_candidate_is_published_to_input_and_kept_in_the_result(tmp_path, turnaround):
    c = FakeComfy(tmp_path)
    index = run_character(c, turnaround=turnaround, character="hoodie", anims=subset("AttackNomerl"),
                          poses=POSES, seed=7, candidates=2, project_root=tmp_path, keyframes_only=True)
    assert index["poses"]["punch"]["seed"] == 8 and index["poses"]["guard"]["seed"] == 7
    published = np.array(Image.open(c.input_dir / "sf_hoodie_punch.png"))
    assert published[30, 30, 0] == 8
    result = Path(index["result_dir"])
    assert (result / "keyframes" / "punch.png").is_file()
    assert (c.input_dir / "sf_hoodie_turnaround.png").is_file()
    assert ("free",) not in c.calls


def test_anim_prompt_uses_the_published_keyframes_and_settings(tmp_path, turnaround, monkeypatch):
    seen = []
    c = FakeComfy(tmp_path)
    original = c.run

    def spy(api):
        if api.get(EXPORT_ID, {}).get("class_type") == "SpriteForgeExport":
            seen.append(api)
        return original(api)
    monkeypatch.setattr(c, "run", spy)
    run_character(c, turnaround=turnaround, character="hoodie", anims=subset("AttackDown"), poses=POSES, seed=7,
                  candidates=1, project_root=tmp_path)
    api = seen[0]
    assert [api[k]["inputs"]["image"] for k in ("1", "2", "3")] == [
        "sf_hoodie_guard.png", "sf_hoodie_stomp_raise.png", "sf_hoodie_stomp.png"]
    assert api["10"]["inputs"]["loop"] is True
    assert api["30"]["inputs"]["frames"] == 8
    assert api["11"]["inputs"]["segment_frames"] == 9
    assert api[EXPORT_ID]["inputs"]["open_in_aseprite"] is False
    assert api[EXPORT_ID]["inputs"]["name"] == "hoodie_AttackDown"
    assert any(n["class_type"] == "PixelOEPixelize+" and n["inputs"]["target_size"] == 64 for n in api.values())


def test_rerun_on_the_same_result_skips_finished_work(tmp_path, turnaround):
    c = FakeComfy(tmp_path)
    index = run_character(c, turnaround=turnaround, character="hoodie", anims=subset("Idle"), poses=POSES,
                          seed=7, candidates=1, project_root=tmp_path)
    c.calls.clear()
    run_character(c, turnaround=turnaround, character="hoodie", anims=subset("Idle"), poses=POSES, seed=7,
                  candidates=1, project_root=tmp_path, result_dir=Path(index["result_dir"]))
    assert [x for x in c.calls if x[0] != "free"] == []


def test_use_switches_one_pose_and_redoes_only_the_anims_that_use_it(tmp_path, turnaround):
    c = FakeComfy(tmp_path)
    index = run_character(c, turnaround=turnaround, character="hoodie", anims=subset("AttackNomerl", "Idle"),
                          poses=POSES, seed=7, candidates=2, project_root=tmp_path)
    c.calls.clear()
    index = run_character(c, turnaround=turnaround, character="hoodie", anims=subset("AttackNomerl", "Idle"),
                          poses=POSES, seed=7, candidates=2, project_root=tmp_path,
                          result_dir=Path(index["result_dir"]), use={"punch": 0})
    assert index["poses"]["punch"]["seed"] == 7
    assert [x for x in c.calls if x[0] == "key"] == []           # candidates already exist
    assert [x for x in c.calls if x[0] == "anim"] == [("anim", "hoodie_AttackNomerl")]


def test_writes_stay_in_the_result_folder_and_flat_sf_inputs(tmp_path, turnaround):
    c = FakeComfy(tmp_path)
    index = run_character(c, turnaround=turnaround, character="hoodie", anims=subset("JumpUP"), poses=POSES,
                          seed=7, candidates=1, project_root=tmp_path)
    result = Path(index["result_dir"])
    assert result.parent == c.output_dir / "SpriteForge"
    assert all(p.name.startswith("sf_hoodie_") and p.parent == c.input_dir for p in c.input_dir.rglob("*") if p.is_file())
    assert (result / "index.json").is_file() and (result / "manifest.json").is_file()
    assert (result / "overview" / "keyframes.png").is_file()
    assert (result / "overview" / "JumpUP.gif").is_file()
