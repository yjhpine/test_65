import json
from pathlib import Path
import pytest
from spriteforge.gamepose import pose_to_dict
from spriteforge.posestore import list_presets, save_preset

GAME = Path(__file__).resolve().parent.parent / "data" / "poses_game.json"

def test_list_without_a_user_file_has_the_game_set_first(tmp_path):
    out = list_presets(GAME, tmp_path / "u.json")
    assert out["presets"][0]["name"] == "g_combo1"
    assert all(p["source"] == "game" for p in out["presets"]) and out["warnings"] == []
    assert out["settings"]["ground_y"] == 60 and "r_knee-r_ankle" in out["base_lengths"]

def test_save_adds_the_prefix_and_lists_it(tmp_path):
    u = tmp_path / "u.json"
    pose = next(p["pose"] for p in list_presets(GAME, u)["presets"] if p["name"] == "g_stand")
    assert save_preset(GAME, u, "my_ready", pose)["name"] == "g_my_ready"
    names = [(p["name"], p["source"]) for p in list_presets(GAME, u)["presets"]]
    assert ("g_my_ready", "user") in names

def test_overwrite_keeps_a_backup(tmp_path):
    u = tmp_path / "u.json"
    pose = next(p["pose"] for p in list_presets(GAME, u)["presets"] if p["name"] == "g_stand")
    save_preset(GAME, u, "g_a", pose)
    save_preset(GAME, u, "g_a", dict(pose, text="changed"))
    assert json.loads((tmp_path / "u.json.bak").read_text(encoding="utf-8"))["poses"]["g_a"]["text"] == pose["text"]
    assert json.loads(u.read_text(encoding="utf-8"))["poses"]["g_a"]["text"] == "changed"

def test_broken_user_file_is_moved_aside_on_save(tmp_path):
    u = tmp_path / "u.json"
    u.write_text("{not json", encoding="utf-8")
    assert list_presets(GAME, u)["warnings"]
    pose = next(p["pose"] for p in list_presets(GAME, u)["presets"] if p["name"] == "g_stand")
    out = save_preset(GAME, u, "g_a", pose)
    assert any("broken" in w for w in out["warnings"]) and list(tmp_path.glob("u.broken-*.json"))
    assert "g_a" in json.loads(u.read_text(encoding="utf-8"))["poses"]

@pytest.mark.parametrize("name, needle", [("g_stand", "built-in"), ("bad name!", "name")])
def test_bad_names_are_rejected(tmp_path, name, needle):
    pose = next(p["pose"] for p in list_presets(GAME, tmp_path / "u.json")["presets"] if p["name"] == "g_stand")
    with pytest.raises(ValueError, match=needle):
        save_preset(GAME, tmp_path / "u.json", name, pose)

def test_invalid_pose_is_rejected(tmp_path):
    with pytest.raises(ValueError):
        save_preset(GAME, tmp_path / "u.json", "g_a", {"text": "x"})
