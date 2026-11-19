"""Where keyframe files go: candidates under the ComfyUI output folder, the chosen one in the input folder."""
from pathlib import Path, PurePosixPath, PureWindowsPath

from .export import validate_name


def validate_folder(folder: str) -> str:
    """A relative folder under the output directory, without '..' or a drive."""
    if not isinstance(folder, str):
        raise ValueError("folder must be text")
    win, posix = PureWindowsPath(folder), PurePosixPath(folder.replace("\\", "/"))
    if win.drive or win.root or posix.is_absolute() or ".." in posix.parts:
        raise ValueError(f"folder must be relative to the output folder without '..': {folder!r}")
    return folder


def input_name(character: str, pose: str) -> str:
    validate_name(character)
    validate_name(pose)
    return f"sf_{character}_{pose}.png"


def key_paths(output_dir: Path, folder: str, pose: str, seed: int) -> dict:
    validate_folder(folder)
    validate_name(pose)
    base = Path(output_dir) / folder / pose
    return {"key": base / f"seed{seed}.png", "raw": base / f"seed{seed}_raw.png",
            "report": base / f"seed{seed}.json", "guide": base / "guide.png"}
