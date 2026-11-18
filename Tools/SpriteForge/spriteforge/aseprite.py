"""Build and inspect .aseprite files through the Aseprite CLI (batch mode + Lua).

Aseprite only ever touches an ASCII temp folder; Python copies files in and out,
so output paths with spaces or Korean characters are safe.
"""
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

import numpy as np

DEFAULT_PATHS = (
    r"D:\SteamLibrary\steamapps\common\Aseprite\Aseprite.exe",
    r"C:\Program Files (x86)\Steam\steamapps\common\Aseprite\Aseprite.exe",
    r"C:\Program Files\Aseprite\Aseprite.exe",
)
LUA_DIR = Path(__file__).resolve().parent.parent / "aseprite"


def find_aseprite(explicit: str | None = None) -> Path | None:
    if explicit:
        p = Path(explicit)
        if not p.is_file():
            raise FileNotFoundError(f"Aseprite not found: {explicit}")
        return p
    env = os.environ.get("SPRITEFORGE_ASEPRITE")
    for candidate in ([env] if env else []) + list(DEFAULT_PATHS):
        if Path(candidate).is_file():
            return Path(candidate)
    return None


def _run(exe: Path, script: str, params: dict, timeout: float) -> subprocess.CompletedProcess:
    args = [str(exe), "-b"]
    for key, value in params.items():
        args += ["--script-param", f"{key}={value}"]
    args += ["--script", str(LUA_DIR / script)]
    return subprocess.run(args, capture_output=True, text=True, encoding="utf-8",
                          errors="replace", timeout=timeout)


def build_aseprite(exe: Path, frame_files: list[Path], out_path: Path, fps: int, tag: str,
                   palette: np.ndarray, loop: bool, timeout: float = 120) -> Path:
    if not frame_files:
        raise ValueError("No frames")
    if not 1 <= fps <= 60:
        raise ValueError("fps must be 1..60")
    hexes = ",".join("%02x%02x%02x" % tuple(int(v) for v in c)
                     for c in np.asarray(palette, np.uint8).reshape(-1, 3))
    with tempfile.TemporaryDirectory(prefix="spriteforge_") as tmp:
        for i, f in enumerate(frame_files):
            shutil.copyfile(f, Path(tmp) / f"f{i:03d}.png")
        result = _run(exe, "make_sprite.lua", {
            "dir": Path(tmp).as_posix(), "count": len(frame_files), "fps": fps,
            "tag": tag, "palette": hexes, "loop": "1" if loop else "0"}, timeout)
        built = Path(tmp) / "out.aseprite"
        if result.returncode != 0 or not built.is_file():
            raise RuntimeError(f"Aseprite failed ({result.returncode}): {result.stdout}{result.stderr}")
        out_path = Path(out_path)
        out_path.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(built, out_path)
    return out_path


def inspect(exe: Path, path: Path) -> dict:
    with tempfile.TemporaryDirectory(prefix="spriteforge_") as tmp:
        local = Path(tmp) / "in.aseprite"
        shutil.copyfile(path, local)
        result = _run(exe, "inspect_sprite.lua", {"file": local.as_posix()}, 60)
    lines = [ln for ln in result.stdout.splitlines() if ln.startswith("{")]
    if result.returncode != 0 or not lines:
        raise RuntimeError(f"Aseprite inspect failed: {result.stdout}{result.stderr}")
    return json.loads(lines[-1])


def open_in_aseprite(exe: Path, path: Path) -> None:
    flags = 0
    if os.name == "nt":
        flags = subprocess.DETACHED_PROCESS | subprocess.CREATE_NEW_PROCESS_GROUP
    subprocess.Popen([str(exe), str(path)], creationflags=flags, close_fds=True,
                     stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
