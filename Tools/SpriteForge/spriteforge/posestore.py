"""Pose preset list/save for the game pose editor: the shipped set plus the user's own file, with backups."""
import json
import os
import shutil
import tempfile
from dataclasses import asdict
from datetime import datetime
from pathlib import Path

from .export import validate_name
from .gamepose import limb_lengths, load_game_poses, parse_game_pose, pose_to_dict


def _read_user(user_path: Path):
    """Return (poses dict, error text or None). A missing file is an empty, healthy set."""
    if not user_path.exists():
        return {}, None
    try:
        doc = json.loads(user_path.read_text(encoding="utf-8"))
        poses = doc["poses"]
        if not isinstance(poses, dict):
            raise ValueError("poses must be an object")
        return poses, None
    except (OSError, ValueError, KeyError, TypeError) as e:
        return {}, f"{user_path.name}: {e}"


def list_presets(game_path, user_path) -> dict:
    user_path = Path(user_path)
    settings, game = load_game_poses(game_path)
    stand = game["g_stand"]
    presets = [{"name": n, "source": "game", "pose": pose_to_dict(game[n])} for n in sorted(game)]
    warnings = []
    raw, err = _read_user(user_path)
    if err:
        warnings.append(f"user presets unreadable, ignored: {err}")
    for n in sorted(raw):
        if n in game:
            warnings.append(f"{n}: skipped, same name as a built-in preset")
            continue
        try:
            pose = parse_game_pose(n, raw[n], settings, base=stand)
        except (ValueError, KeyError, TypeError) as e:
            warnings.append(f"{n}: skipped, {e}")
            continue
        presets.append({"name": n, "source": "user", "pose": pose_to_dict(pose)})
    return {"settings": asdict(settings), "base_lengths": limb_lengths(stand.points),
            "presets": presets, "warnings": warnings}


def save_preset(game_path, user_path, name, pose: dict) -> dict:
    user_path = Path(user_path)
    if not isinstance(name, str):
        raise ValueError("name must be a string")
    if not name.startswith("g_"):
        name = "g_" + name
    validate_name(name)
    settings, game = load_game_poses(game_path)
    if name in game:
        raise ValueError(f"{name} is a built-in preset")
    clean = pose_to_dict(parse_game_pose(name, pose, settings, base=game["g_stand"]))

    warnings = []
    poses, err = _read_user(user_path)
    if err:
        moved = user_path.with_name(f"{user_path.stem}.broken-{datetime.now():%Y%m%d_%H%M%S}{user_path.suffix}")
        os.replace(user_path, moved)
        warnings.append(f"broken user presets file moved to {moved.name}: {err}")
    elif user_path.exists():
        shutil.copyfile(user_path, user_path.with_name(user_path.name + ".bak"))
    poses[name] = clean

    user_path.parent.mkdir(parents=True, exist_ok=True)
    fd, tmp = tempfile.mkstemp(dir=user_path.parent, prefix=user_path.name + ".", suffix=".tmp")
    try:
        with os.fdopen(fd, "w", encoding="utf-8") as f:
            json.dump({"poses": poses}, f, ensure_ascii=False, indent=2)
        os.replace(tmp, user_path)
    except BaseException:
        if os.path.exists(tmp):
            os.unlink(tmp)
        raise
    return {"name": name, "warnings": warnings}
