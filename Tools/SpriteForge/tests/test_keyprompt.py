from pathlib import Path

import pytest

from spriteforge.keyfiles import input_name, key_paths, validate_folder
from spriteforge.keyprompt import DEFAULT_KEY_STYLE, compose_key_prompt


def test_prompt_names_the_three_pictures_the_pose_and_the_green_background():
    p = compose_key_prompt("throwing a straight punch", DEFAULT_KEY_STYLE)
    assert "picture 1" in p.lower() and "picture 2" in p.lower() and "picture 3" in p.lower()
    assert "throwing a straight punch" in p
    assert "facing right" in p and "#00ff00" in p


def test_empty_style_keeps_the_instruction():
    p = compose_key_prompt("standing", "")
    assert "standing" in p and p.strip().endswith(".")


def test_key_paths_live_under_the_output_folder(tmp_path):
    paths = key_paths(tmp_path, "SpriteForge/hoodie_1/keyframes", "punch", 8)
    assert paths["key"] == tmp_path / "SpriteForge/hoodie_1/keyframes/punch/seed8.png"
    assert paths["raw"].name == "seed8_raw.png" and paths["report"].name == "seed8.json"
    assert paths["guide"].name == "guide.png"


@pytest.mark.parametrize("bad", ["../x", "C:/x", "/abs", "a/../../b", "a\\..\\b"])
def test_unsafe_folders_are_rejected(bad):
    with pytest.raises(ValueError):
        validate_folder(bad)


def test_input_name_is_flat_and_prefixed():
    assert input_name("hoodie", "jump_apex") == "sf_hoodie_jump_apex.png"
    with pytest.raises(ValueError):
        input_name("hoodie girl", "stand")


from game_fixtures import GAME, armed, base, stand_dict
from spriteforge.gamepose import parse_game_pose
from spriteforge.keyprompt import compose_game_prompt


def test_game_prompt_orders_intro_pose_foot_sword_keep_style_rules():
    p = parse_game_pose("g_x", armed(), GAME, base())
    t = compose_game_prompt(p, GAME, style="flat style")
    parts = ["Picture 1 shows a character from the side", "matching its position and size: standing.",
             "Her RIGHT foot (the leg nearer to the viewer) is in front, her LEFT foot (the leg farther from the viewer) is behind.",
             "She holds a katana in her RIGHT hand.", "exactly as in picture 1 and picture 2.", "flat style.", "rules"]
    idx = [t.index(s) for s in parts]
    assert idx == sorted(idx)


def test_weapon_picture_changes_the_intro_the_sword_and_the_keep_sentence():
    p = parse_game_pose("g_x", armed(), GAME, base())
    t = compose_game_prompt(p, GAME, weapon=True)
    assert t.startswith("Picture 1 shows the character from the side (left) and the front (right). Picture 2 shows her weapon.")
    assert "She holds exactly the weapon from picture 2 in her RIGHT hand." in t and "a katana" not in t
    assert "Keep the weapon's shape and colours exactly as in picture 2." in t


def test_empty_hands_two_hands_and_back_layer():
    assert "She has empty hands, no weapon." in compose_game_prompt(base(), GAME)
    two = parse_game_pose("g_x", armed(sword_grip="two", grip2=0.4, sword_layer="back"), GAME, base())
    t = compose_game_prompt(two, GAME)
    assert "She holds a katana with both hands, her RIGHT hand nearer the guard, her LEFT hand further up the shaft." in t
    assert "The blade passes behind her body." in t


def test_even_feet():
    d = stand_dict(); d["points"]["l_ankle"] = d["points"]["r_ankle"]
    assert "Her feet are side by side." in compose_game_prompt(parse_game_pose("g_x", d, GAME, base()), GAME)
