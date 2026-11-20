from dataclasses import replace
import json
import math
import numpy as np
import pytest
from game_fixtures import GAME, armed, base, stand_dict
from spriteforge.gamepose import (GRIP2_RANGE, editor_pose, front_foot, limb_lengths, parse_game_pose,
                                  pose_to_dict, rescale_doc, solve_two_bone)
from spriteforge.poses import FOOT

UP = [[33.5, 50.0], [33.5, 38.0]]  # sword held straight up: a second hand at grip2 0.3 is within reach

def test_minimal_pose_gets_defaults():
    p = base()
    assert (p.sword, p.sword_layer, p.edge_flip, p.sword_grip, p.grip2) == (None, "front", False, "one", None)
    assert p.front_foot == "right" and p.settings is GAME and p.warnings == ()

def test_name_needs_the_game_prefix():
    with pytest.raises(ValueError, match="stand"):
        parse_game_pose("stand", stand_dict(), GAME)

@pytest.mark.parametrize("dx, foot", [(3, "left"), (-3, "right"), (0.5, "even")])
def test_front_foot_is_the_characters_own_foot(dx, foot):
    pts = {k: tuple(v) for k, v in stand_dict()["points"].items()}
    pts["l_ankle"] = (pts["r_ankle"][0] + dx, pts["r_ankle"][1])
    assert front_foot(pts) == foot

@pytest.mark.parametrize("sword", [[[33.5, 50.0], [70.0, 44.0]], [[33.5, 50.0], [34.0, 50.5]]])
def test_bad_swords_are_rejected(sword):
    with pytest.raises(ValueError, match="sword"):
        parse_game_pose("g_x", armed(sword=sword), GAME, base())

def test_grip_snaps_to_the_sword_hand_wrist():
    p = parse_game_pose("g_x", armed(sword=[[36.0, 50.0], [45.0, 44.0]]), GAME, base())
    assert p.sword[0] == p.points["r_wrist"] and any("grip" in w for w in p.warnings)

def test_default_layer_is_front_for_the_near_hand_and_back_for_the_far_hand():
    assert parse_game_pose("g_x", armed(), GAME, base()).sword_layer == "front"
    d = armed(sword=[stand_dict()["points"]["l_wrist"], [45.0, 44.0]])
    assert parse_game_pose("g_x", d, replace(GAME, sword_hand="left"), base()).sword_layer == "back"

def test_two_hands_put_the_second_wrist_on_the_weapon_axis():
    p = parse_game_pose("g_x", armed(sword_grip="two", grip2=0.3, sword=UP), GAME, base())
    (gx, gy), (tx, ty) = p.sword
    want = (gx + 0.3 * (tx - gx), gy + 0.3 * (ty - gy))
    assert not any("reach" in w for w in p.warnings)
    assert p.points["l_wrist"] == pytest.approx(want, abs=1e-6)
    b = limb_lengths(base().points)
    got = limb_lengths(p.points)
    assert got["l_shoulder-l_elbow"] == pytest.approx(b["l_shoulder-l_elbow"], abs=1e-6)
    assert got["l_elbow-l_wrist"] == pytest.approx(b["l_elbow-l_wrist"], abs=1e-6)

def test_out_of_reach_second_hand_is_pulled_in_and_warned():
    p = parse_game_pose("g_x", armed(sword_grip="two", grip2=0.8, sword=[[33.5, 50.0], [63.0, 50.0]]), GAME, base())
    assert any("reach" in w for w in p.warnings)
    b = limb_lengths(base().points)
    sh, wr = np.array(p.points["l_shoulder"]), np.array(p.points["l_wrist"])
    assert np.hypot(*(wr - sh)) == pytest.approx(b["l_shoulder-l_elbow"] + b["l_elbow-l_wrist"], abs=1e-6)

@pytest.mark.parametrize("kw, needle", [({"sword_grip": "two", "grip2": GRIP2_RANGE[1] + 0.1}, "grip2"),
                                        ({"sword_layer": "middle"}, "sword_layer")])
def test_bad_sword_settings_are_rejected(kw, needle):
    with pytest.raises(ValueError, match=needle):
        parse_game_pose("g_x", armed(**kw), GAME, base())

def test_two_hands_need_a_sword():
    with pytest.raises(ValueError, match="sword"):
        parse_game_pose("g_x", dict(stand_dict(), sword_grip="two"), GAME, base())

def test_a_stretched_limb_is_warned_but_accepted():
    d = stand_dict()
    d["points"]["r_ankle"] = [33.0, 61.5]  # shin 7 instead of 4
    p = parse_game_pose("g_x", d, GAME, base())
    assert any(w.startswith("r_knee-r_ankle is 1.75x") for w in p.warnings)

def test_solve_two_bone_keeps_lengths_and_bends_to_the_asked_side():
    up, upr = solve_two_bone((0, 0), (3, 0), 2, 2, +1), solve_two_bone((0, 0), (3, 0), 2, 2, -1)
    assert up[0] == pytest.approx((1.5, math.sqrt(1.75))) and upr[0] == pytest.approx((1.5, -math.sqrt(1.75)))
    assert up[1] == pytest.approx((3, 0)) and up[2] is True
    assert solve_two_bone((0, 0), (9, 0), 2, 2, 1)[1:] == ((4.0, 0.0), False)

def test_two_hands_default_to_just_behind_the_grip():
    p = parse_game_pose("g_x", armed(sword_grip="two"), GAME, base())
    assert p.grip2 == -0.15

def test_pose_to_dict_round_trips():
    p = parse_game_pose("g_x", armed(sword_grip="two", grip2=0.3, sword=UP, edge_flip=True), GAME, base())
    q = parse_game_pose("g_x", pose_to_dict(p), GAME, base())
    assert (q.points, q.sword, q.grip2, q.edge_flip, q.sword_grip) == (p.points, p.sword, p.grip2, p.edge_flip, p.sword_grip)

def test_rescale_keeps_the_soles_and_reaches_the_new_height():
    doc = {"settings": {"canvas": 64, "scale": 16, "height_px": 32, "ground_y": 60, "center_x": 32},
           "poses": {"g_stand": stand_dict()}}
    out = rescale_doc(doc, 34)
    s = out["poses"]["g_stand"]
    assert out["settings"]["height_px"] == 34 and doc["settings"]["height_px"] == 32
    assert s["points"]["r_ankle"][1] + FOOT == pytest.approx(60)
    assert s["head"][1] - s["head"][3] == pytest.approx(60 - 34, abs=1e-6)

def test_editor_pose_takes_the_text_widget_and_validates():
    p = editor_pose("g_my", "a new text", json.dumps(armed()), GAME, base())
    assert p.name == "g_my" and p.text == "a new text" and p.sword is not None

def test_editor_pose_reports_broken_json():
    with pytest.raises(ValueError, match="pose_json"):
        editor_pose("g_my", "t", "{oops", GAME, base())
