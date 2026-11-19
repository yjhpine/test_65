import copy
import json
from pathlib import Path

import numpy as np
import pytest

from spriteforge.poses import KEYPOINTS, LIMBS, Settings, draw_guide, load_poses, limb_samples

DATA = Path(__file__).resolve().parent.parent / "data" / "poses.json"


def raw():
    return json.loads(DATA.read_text(encoding="utf-8"))


def write(tmp_path, doc):
    p = tmp_path / "poses.json"
    p.write_text(json.dumps(doc), encoding="utf-8")
    return p


def test_project_pose_file_loads_all_fourteen_poses():
    settings, poses = load_poses(DATA)
    assert settings == Settings(canvas=64, scale=16, height_px=45, ground_y=58, center_x=31)
    assert set(poses) == {"stand", "stand_inhale", "walk_a", "walk_b", "jump_crouch", "jump_apex", "land_crouch",
                          "guard", "guard_bob", "punch", "uppercut", "stomp_raise", "stomp", "hurt"}
    assert all(p.text for p in poses.values())


@pytest.mark.parametrize("breakage, needle", [
    (lambda d: d["poses"]["stand"]["points"].pop("l_knee"), "l_knee"),
    (lambda d: d["poses"]["stand"]["points"].__setitem__("nose", [70, 10]), "nose"),
    (lambda d: d["poses"]["stand"].__setitem__("text", " "), "text"),
    (lambda d: d["poses"]["stand"].pop("head"), "head"),
    (lambda d: d["poses"]["stand"]["points"].__setitem__("tail", [1, 1]), "tail"),
])
def test_broken_pose_is_rejected_with_its_name(tmp_path, breakage, needle):
    doc = copy.deepcopy(raw())
    breakage(doc)
    with pytest.raises(ValueError, match="stand") as err:
        load_poses(write(tmp_path, doc))
    assert needle in str(err.value)


def test_guide_is_canvas_times_scale_on_black_and_deterministic():
    settings, poses = load_poses(DATA)
    a = draw_guide(poses["stand"], settings)
    b = draw_guide(poses["stand"], settings)
    assert a.shape == (1024, 1024, 3) and a.dtype == np.uint8
    assert np.array_equal(a, b)
    assert (a[0, 0] == 0).all() and (a[-1, -1] == 0).all()


def test_guide_draws_the_near_thigh_in_its_openpose_colour():
    settings, poses = load_poses(DATA)
    pose = poses["stand"]
    img = draw_guide(pose, settings)
    (y0, x0), (y1, x1) = [np.array(pose.points[k][::-1]) * settings.scale for k in ("l_hip", "l_knee")]
    mid = img[int((y0 + y1) / 2), int((x0 + x1) / 2)]
    colour = next(c for a, b, c in LIMBS if (a, b) == ("l_hip", "l_knee"))
    assert tuple(int(v) for v in mid) == colour


def test_limb_samples_stay_on_the_canvas_and_cover_every_body_limb():
    settings, poses = load_poses(DATA)
    pts = limb_samples(poses["punch"], settings)
    assert pts.ndim == 2 and pts.shape[1] == 2 and len(pts) > 50
    assert pts.min() >= 0 and pts.max() < settings.canvas * settings.scale
    wrist = np.array(poses["punch"].points["l_wrist"][::-1]) * settings.scale
    assert np.min(np.abs(pts - wrist).sum(1)) < 4


def test_keypoint_names_follow_openpose_order():
    assert KEYPOINTS[:2] == ("nose", "neck") and KEYPOINTS[13] == "l_ankle" and len(KEYPOINTS) == 18
