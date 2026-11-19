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
