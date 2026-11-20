import json, shutil
from pathlib import Path
import pytest
from spriteforge.gamepose import load_game_poses
from spriteforge.poses import FOOT, Settings, guide_bottom, head_top
import rescale_poses

DATA = Path(__file__).resolve().parent.parent / "data"

def test_game_set_settings_and_names():
    settings, poses = load_game_poses(DATA / "poses_game.json")
    assert (settings.canvas, settings.scale, settings.height_px, settings.ground_y, settings.center_x) == (64, 16, 32, 60, 32)
    assert settings.near == "r" and settings.sword_hand == "right"
    assert settings.sword_desc == "a slim single-edged silver katana with a yellow guard and a dark grip"
    assert settings.body_rules.startswith("Her body and clothes must stay intact and solid")
    assert {"g_stand", "g_combo1", "g_combo2", "g_combo3", "g_combo4", "g_combo5"} <= set(poses)

def test_stand_is_32_cells_on_the_ground():
    _, poses = load_game_poses(DATA / "poses_game.json")
    s = poses["g_stand"]
    assert head_top(s) == pytest.approx(28, abs=0.25) and guide_bottom(s) == pytest.approx(60, abs=0.25)

def test_presets_are_clean_and_grounded_ones_touch_the_ground():
    _, poses = load_game_poses(DATA / "poses_game.json")
    for name, p in poses.items():
        assert p.warnings == (), name
        if p.grounded:
            assert guide_bottom(p) == pytest.approx(60, abs=0.25), name
    for n in ("g_combo1", "g_combo2", "g_combo3", "g_combo4", "g_combo5"):
        assert poses[n].sword is not None, n

def test_approved_keys_two_and_three_have_the_left_foot_in_front():
    _, poses = load_game_poses(DATA / "poses_game.json")
    assert poses["g_combo2"].front_foot == "left" and poses["g_combo3"].front_foot == "left"

def test_reference_pictures_are_kept():
    refs = DATA / "pose_refs" / "game_combo"
    assert all((refs / f).is_file() for f in ["turnaround.png"] + [f"key{i}.png" for i in range(1, 6)])

def test_rescale_cli_rewrites_with_a_backup(tmp_path):
    f = tmp_path / "poses_game.json"
    shutil.copy(DATA / "poses_game.json", f)
    assert rescale_poses.main(["--height", "34", str(f)]) == 0
    assert (tmp_path / "poses_game.json.bak").is_file()
    settings, poses = load_game_poses(f)
    assert settings.height_px == 34 and guide_bottom(poses["g_stand"]) == pytest.approx(60, abs=0.25)
    assert guide_bottom(poses["g_stand"]) - head_top(poses["g_stand"]) == pytest.approx(34, abs=0.3)
