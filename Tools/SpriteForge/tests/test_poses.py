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


import hashlib
from dataclasses import replace
from spriteforge.poses import POMMEL, SWORD_COLOR, sword_samples

OLD_GUIDES_SHA = "949dab0914fa8d6ca88f95e6a407d73a19020eceac76c19b5bb2b8c7eac5cd85"  # 바꾸기 전 코드로 잰 값


def test_old_pose_guides_are_unchanged():
    settings, poses = load_poses(DATA)
    h = hashlib.sha256()
    for n in sorted(poses):
        h.update(draw_guide(poses[n], settings).tobytes())
    assert h.hexdigest() == OLD_GUIDES_SHA


def crossed_thighs(near):
    settings, poses = load_poses(DATA)
    p = poses["stand"]
    pts = dict(p.points, r_hip=p.points["l_hip"], r_knee=p.points["l_knee"])
    return replace(p, points=pts), replace(settings, near=near)


@pytest.mark.parametrize("near, colour", [("r", (0, 255, 85)), ("l", (0, 170, 255))])
def test_the_near_side_is_drawn_on_top(near, colour):
    pose, settings = crossed_thighs(near)
    img = draw_guide(pose, settings)
    (y0, x0), (y1, x1) = [np.array(pose.points[k][::-1]) * 16 for k in ("l_hip", "l_knee")]
    assert tuple(img[int((y0 + y1) / 2), int((x0 + x1) / 2)]) == colour


def swordy(layer="front", grip="one", grip2=None):
    settings, poses = load_poses(DATA)
    p = poses["punch"]
    wrist = p.points["l_wrist"]
    return replace(p, sword=(wrist, (wrist[0] + 12, wrist[1])), sword_layer=layer,
                   sword_grip=grip, grip2=grip2), settings


def test_sword_is_drawn_from_grip_to_tip():
    pose, settings = swordy()
    img = draw_guide(pose, settings)
    (gx, gy), (tx, ty) = pose.sword
    assert tuple(img[int(gy * 16), int((gx + 0.75 * (tx - gx)) * 16)]) == SWORD_COLOR
    assert tuple(img[int(gy * 16), int((tx + 1) * 16)]) == (0, 0, 0)


def test_sword_samples_start_behind_the_grip():
    pose, settings = swordy()
    s = sword_samples(pose, settings)
    (gx, _), (tx, _) = pose.sword
    assert s[:, 1].min() == pytest.approx((gx - POMMEL * (tx - gx)) * 16, abs=4)
    pose2, _ = swordy(grip="two", grip2=-0.4)
    assert sword_samples(pose2, settings)[:, 1].min() == pytest.approx((gx - 0.4 * (tx - gx)) * 16, abs=4)
    none = replace(pose, sword=None)
    assert sword_samples(none, settings).shape == (0, 2)
