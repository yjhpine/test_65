"""Rescale pose files to a new standing height, keeping the soles on the ground row.

python Tools/SpriteForge/rescale_poses.py --height N [--ground G] [--center C] [FILES...]

FILES default to data/poses_game.json and, when it exists, data/poses_user.json. Each file is copied to
<file>.bak before it is rewritten. A file without "settings" (the user preset file) is scaled with the
settings of the first file that has them, read before anything is changed. Nothing is written when a
scaled point or sword tip would leave the canvas.
"""
import argparse
import json
from pathlib import Path
import re
import shutil
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))

from spriteforge.gamepose import rescale_doc  # noqa: E402
from spriteforge.poses import FOOT, _pose  # noqa: E402

DATA = Path(__file__).resolve().parent / "data"
_NUMBER_LIST = re.compile(r"\[\s*(-?[\d.eE+-]+(?:\s*,\s*-?[\d.eE+-]+)*)\s*\]")


def default_files() -> list[Path]:
    files = [DATA / "poses_game.json"]
    if (DATA / "poses_user.json").is_file():
        files.append(DATA / "poses_user.json")
    return files


def _round(v):
    if isinstance(v, float):
        return round(v, 3)
    if isinstance(v, list):
        return [_round(x) for x in v]
    if isinstance(v, dict):
        return {k: _round(x) for k, x in v.items()}
    return v


def dumps(doc: dict) -> str:
    """Indented JSON with every list of numbers kept on one line."""
    text = json.dumps(_round(doc), indent=2, ensure_ascii=False)
    return _NUMBER_LIST.sub(lambda m: "[" + ", ".join(s.strip() for s in m.group(1).split(",")) + "]", text) + "\n"


def _check(doc: dict, canvas: int) -> None:
    for name, d in doc["poses"].items():
        _pose(name, d, canvas)
        tip = (d.get("sword") or [None, None])[1]
        if tip is not None and not all(0 <= c <= canvas for c in tip):
            raise ValueError(f"pose {name}: sword tip must be inside 0..{canvas}")


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(prog="rescale_poses", description=__doc__.split("\n\n")[0])
    parser.add_argument("--height", type=int, required=True, help="standing height in cells (head top to soles)")
    parser.add_argument("--ground", type=int, help="ground row of the soles (default: keep)")
    parser.add_argument("--center", type=float, help="centre column (default: keep)")
    parser.add_argument("files", nargs="*", type=Path)
    args = parser.parse_args(argv)
    if args.height <= FOOT:
        parser.error(f"--height must be more than {FOOT}")
    files = args.files or default_files()
    try:
        docs = {f: json.loads(f.read_text(encoding="utf-8")) for f in files}
        ref = next((d["settings"] for d in docs.values() if "settings" in d), None)
        if ref is None:
            raise ValueError("no file has settings; include the game set file")
        out = {}
        for f, doc in docs.items():
            own = "settings" in doc
            scaled = rescale_doc(doc if own else {**doc, "settings": dict(ref)}, args.height, args.ground, args.center)
            _check(scaled, int(scaled["settings"]["canvas"]))
            if not own:
                del scaled["settings"]
            out[f] = scaled
    except (OSError, ValueError, KeyError) as e:
        print(f"error: {e}", file=sys.stderr)
        return 1
    for f, scaled in out.items():
        shutil.copyfile(f, f.with_name(f.name + ".bak"))
        f.write_text(dumps(scaled), encoding="utf-8", newline="\n")
        print(f"{f}: height {args.height}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
