"""Queue a SpriteForge prompt on a running ComfyUI and verify the output folder. Stdlib only.

python Tools/SpriteForge/run_integration.py --case smoke|attack|loop [--server URL] [--input-dir DIR] [--gpu-log]
"""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time
import urllib.request
import uuid

HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent
sys.path.insert(0, str(HERE))
from build_workflow import EXPORT_ID, build_api  # noqa: E402

CASES = {
    "smoke": dict(keyframes=["Assets/Art/Idle/idle_v4_01.png", "Assets/Art/Idle/idle_v4_05.png"],
                  frames=4, smoke=True, loop=False, motion="smoke test"),
    "attack": dict(keyframes=["Assets/Art/Attack/AttackNomerl/attack_v7_punch_01.png",
                              "Assets/Art/Attack/AttackNomerl/attack_v7_punch_03.png"],
                   frames=8, smoke=False, loop=False,
                   motion="the character throws a quick straight punch forward"),
    "loop": dict(keyframes=["Assets/Art/Idle/idle_v4_01.png", "Assets/Art/Idle/idle_v4_05.png"],
                 frames=8, smoke=False, loop=True,
                 motion="the character idles in place, breathing, body gently bobbing up and down"),
}
DEFAULT_INPUT = Path(os.environ.get("LOCALAPPDATA", "")) / "Comfy-Desktop" / "ComfyUI-Shared" / "input"


def http_json(url: str, payload: dict | None = None) -> dict:
    data = json.dumps(payload).encode() if payload is not None else None
    req = urllib.request.Request(url, data=data, headers={"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=60) as r:
        return json.loads(r.read().decode("utf-8"))


def run(case: str, server: str, input_dir: Path, gpu_log: bool, overrides: dict | None = None) -> int:
    spec = dict(CASES[case], **(overrides or {}))
    names = []
    for rel in spec["keyframes"]:
        src = REPO / rel
        dst_name = f"spriteforge_test_{Path(rel).name}"
        shutil.copyfile(src, input_dir / dst_name)
        names.append(dst_name)
    api = build_api(names, name=case, motion=spec["motion"], loop=spec["loop"], frames=spec["frames"],
                    smoke=spec["smoke"], open_in_aseprite=False,
                    **{k: spec[k] for k in ("seed", "grid", "segment_frames", "shift", "style", "lora_strength", "downscale")
                       if k in spec})
    segments = len(names) - 1 + (1 if spec["loop"] else 0)
    log = None
    if gpu_log:
        log = tempfile.NamedTemporaryFile("w+", suffix=".csv", delete=False)
        gpu = subprocess.Popen(["nvidia-smi", "--query-gpu=memory.used", "--format=csv,noheader,nounits",
                                "-lms", "1000"], stdout=log, stderr=subprocess.DEVNULL)
    start = time.time()
    pid = http_json(f"{server}/prompt", {"prompt": api, "client_id": uuid.uuid4().hex})["prompt_id"]
    entry = None
    while time.time() - start < 3600:
        time.sleep(5)
        history = http_json(f"{server}/history/{pid}")
        if pid in history and history[pid].get("status", {}).get("completed") is not None:
            entry = history[pid]
            if entry["status"].get("status_str") in ("success", "error"):
                break
    elapsed = time.time() - start
    peak = None
    if gpu_log:
        gpu.terminate()
        gpu.wait()
        log.seek(0)
        values = [int(v) for v in log.read().split() if v.strip().isdigit()]
        peak = max(values) if values else None
        log.close()
        os.unlink(log.name)
    if entry is None:
        print("FAIL: timed out after 3600 s")
        return 1
    if entry["status"].get("status_str") != "success":
        print("FAIL:", json.dumps(entry["status"].get("messages"), ensure_ascii=False)[:4000])
        return 1
    out_dir = Path(entry["outputs"][EXPORT_ID]["text"][0])
    problems = [p for p in (out_dir / f"{case}_sheet.png", out_dir / f"{case}.aseprite", out_dir / "manifest.json")
                if not p.is_file()]
    frame_count = len(list((out_dir / "frames").glob("*.png")))
    if frame_count != spec["frames"]:
        problems.append(f"frames/ has {frame_count} files, expected {spec['frames']}")
    if problems:
        print("FAIL: missing", problems)
        return 1
    print("OK")
    print(out_dir)
    print(f"elapsed {elapsed:.1f} s, per segment {elapsed / segments:.1f} s"
          + (f", peak VRAM {peak} MiB" if peak is not None else ""))
    return 0


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--case", choices=sorted(CASES), required=True)
    parser.add_argument("--server", default="http://127.0.0.1:8188")
    parser.add_argument("--input-dir", type=Path, default=DEFAULT_INPUT)
    parser.add_argument("--gpu-log", action="store_true")
    parser.add_argument("--set", action="append", default=[], metavar="KEY=JSON",
                        help="override a case value, e.g. --set seed=11 --set keyframes='[\"a.png\",\"b.png\"]'")
    args = parser.parse_args(argv)
    overrides = {k: json.loads(v) for k, v in (s.split("=", 1) for s in args.set)}
    return run(args.case, args.server.rstrip("/"), args.input_dir, args.gpu_log, overrides)


if __name__ == "__main__":
    sys.exit(main())
