import copy
import json
from pathlib import Path

import pytest

from spriteforge.character import load_anims, needed_poses
from spriteforge.poses import load_poses

HERE = Path(__file__).resolve().parent
ANIMS = HERE.parent / "data" / "anims.json"
REPO = HERE.parent.parent.parent
_, POSES = load_poses(HERE.parent / "data" / "poses.json")


def write(tmp_path, doc):
    p = tmp_path / "anims.json"
    p.write_text(json.dumps(doc), encoding="utf-8")
    return p


def test_project_anims_are_the_nine_project_folders():
    anims = load_anims(ANIMS, POSES)
    assert [a.name for a in anims] == ["Idle", "Walk", "JumpUP", "JumpDown", "AttackWaiting", "AttackNomerl",
                                       "AttackUP", "AttackDown", "EnemyHit"]
    for a in anims:
        folder = REPO / "Assets" / "Art" / a.project_dir
        assert len(list(folder.glob("*.png"))) == a.frames, a.name


@pytest.mark.parametrize("change, needle", [
    (lambda a: a.__setitem__("keys", ["stand", "nope"]), "nope"),
    (lambda a: a.__setitem__("keys", ["stand"]), "keys"),
    (lambda a: a.__setitem__("keys", ["stand"] * 6), "keys"),
    (lambda a: a.update(loop=True, keys=["stand", "walk_a", "walk_b", "guard", "punch"]), "keys"),
    (lambda a: a.update(frames=1), "frames"),
    (lambda a: a.update(segment_frames=10), "segment_frames"),
    (lambda a: a.update(name="Idle 2"), "name"),
    (lambda a: a.update(motion=""), "motion"),
])
def test_broken_anim_is_rejected(tmp_path, change, needle):
    doc = json.loads(ANIMS.read_text(encoding="utf-8"))
    first = copy.deepcopy(doc["anims"][0])
    change(first)
    doc["anims"] = [first]
    with pytest.raises(ValueError, match=needle):
        load_anims(write(tmp_path, doc), POSES)


def test_needed_poses_keep_first_use_order_without_repeats():
    anims = load_anims(ANIMS, POSES)
    poses = needed_poses(anims)
    assert poses[:4] == ["stand", "stand_inhale", "walk_a", "walk_b"]
    assert len(poses) == len(set(poses)) == 14
