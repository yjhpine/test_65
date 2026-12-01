"""Make a character's animations from its turnaround: keyframes (Qwen-Image-Edit) -> SpriteForge video -> overview.

python Tools/SpriteForge/make_character.py --turnaround 5.webp --character hoodie
    [--anims Idle,Walk] [--seed 7] [--candidates 2] [--keyframes-only] [--use POSE=N] [--result DIR]

Needs a running ComfyUI with SpriteForge linked in. Writes only under ComfyUI's output folder
(SpriteForge/<character>_<time>/ plus the usual SpriteForge/<character>_<anim>_<time>/ video results)
and flat sf_<character>_*.png files in its input folder. Never touches the Unity project.
Run it again with --result <that folder> to continue after an interruption; finished work is skipped.
"""
import argparse
import hashlib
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

from PIL import Image

HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent
sys.path.insert(0, str(HERE))
from build_keyframe_workflow import QWEN_MODELS, build_keyframe_api  # noqa: E402
from build_workflow import EXPORT_ID, build_api  # noqa: E402
from spriteforge.character import load_anims, needed_poses  # noqa: E402
from spriteforge.export import make_output_dir, validate_name  # noqa: E402
from spriteforge.keyart import MIN_SCORE  # noqa: E402
from spriteforge.keyfiles import input_name, key_paths  # noqa: E402
from spriteforge.overview import compare, keyframe_sheet, natural, write_gif  # noqa: E402
from spriteforge.poses import load_poses  # noqa: E402

DATA = HERE / "data"
SHARED = Path(os.environ.get("LOCALAPPDATA", "")) / "Comfy-Desktop" / "ComfyUI-Shared"
DOWNSCALE = 64
FPS = 12


def pick_candidate(reports: list) -> int:
    return max(range(len(reports)), key=lambda i: (float(reports[i].get("score", 0)), -i))


def _save_json(path: Path, data) -> None:
    path.write_text(json.dumps(data, ensure_ascii=False, indent=1), encoding="utf-8")


def _publish(src: Path, dst: Path) -> None:
    if not dst.is_file() or dst.read_bytes() != src.read_bytes():
        shutil.copyfile(src, dst)


def _resume_settings(result: Path, character: str, turnaround_sha: str, seed, candidates):
    """Seed and candidate count of an existing result folder; ValueError if this run would mix with it."""
    manifest = result / "manifest.json"
    if not manifest.is_file():
        return (7 if seed is None else seed), (2 if candidates is None else candidates)
    m = json.loads(manifest.read_text(encoding="utf-8"))
    if m["character"] != character:
        raise ValueError(f"character {character!r} differs from {m['character']!r} in {manifest}")
    if m["turnaround_sha256"] != turnaround_sha:
        raise ValueError(f"the turnaround differs from the one this result was made from ({m['turnaround']})")
    for name, value in (("seed", seed), ("candidates", candidates)):
        if value is not None and value != m[name]:
            raise ValueError(f"{name} {value} differs from {m[name]} in {manifest}; leave it out to continue")
    return m["seed"], m["candidates"]


def _turnaround_rgb(path: Path) -> Image.Image:
    im = Image.open(path)
    if im.mode in ("RGBA", "LA", "P", "PA"):
        rgba = im.convert("RGBA")
        page = Image.new("RGBA", rgba.size, (255, 255, 255, 255))
        page.alpha_composite(rgba)
        return page.convert("RGB")
    return im.convert("RGB")


def _candidate(client, out_dir: Path, folder: str, turn_name: str, character: str, pose: str, seed: int,
               index: dict, log) -> dict:
    p = key_paths(out_dir, folder, pose, seed)
    if not (p["key"].is_file() and p["report"].is_file()):
        log(f"keyframe {pose} seed {seed}")
        t = time.time()
        client.run(build_keyframe_api(turn_name, pose, character=character, seed=seed, folder=folder, publish=False))
        index["timings"].append({"step": f"key {pose} {seed}", "seconds": round(time.time() - t, 1),
                                 **getattr(client, "last_stats", {})})
    return json.loads(p["report"].read_text(encoding="utf-8"))


def run_character(client, *, turnaround: Path, character: str, anims: list, poses: dict, seed: int | None = None,
                  candidates: int | None = None, result_dir: Path | None = None, keyframes_only: bool = False,
                  use: dict | None = None, project_root: Path = REPO, log=print) -> dict:
    """seed / candidates default to 7 / 2 for a new result and to the result's manifest when continuing one."""
    validate_name(character)
    needed = needed_poses(anims)
    use = dict(use or {})
    for pose, n in use.items():
        if pose not in needed or n < 0:
            raise ValueError(f"--use {pose}={n}: not a pose of these animations or a negative index")
    out_dir, in_dir = Path(client.output_dir).resolve(), Path(client.input_dir)
    turn_sha = hashlib.sha256(Path(turnaround).read_bytes()).hexdigest()
    if result_dir:
        result = Path(result_dir).resolve()
        seed, candidates = _resume_settings(result, character, turn_sha, seed, candidates)
    else:
        seed, candidates = (7 if seed is None else seed), (2 if candidates is None else candidates)
    if candidates < 1:
        raise ValueError("candidates must be at least 1")
    if not result_dir:
        result = make_output_dir(out_dir, character)
    rel = result.relative_to(out_dir).as_posix()
    index_path = result / "index.json"
    index = (json.loads(index_path.read_text(encoding="utf-8")) if index_path.is_file()
             else {"character": character, "result_dir": str(result), "poses": {}, "anims": {}, "timings": []})

    turn_name = input_name(character, "turnaround")
    _turnaround_rgb(turnaround).save(in_dir / turn_name)
    if not (result / "manifest.json").is_file():
        _save_json(result / "manifest.json", {
            "turnaround": str(turnaround), "turnaround_sha256": turn_sha,
            "character": character, "seed": seed, "candidates": candidates, "anims": [a.name for a in anims],
            "poses_sha256": hashlib.sha256((DATA / "poses.json").read_bytes()).hexdigest(),
            "anims_sha256": hashlib.sha256((DATA / "anims.json").read_bytes()).hexdigest(),
            "models": QWEN_MODELS})

    keys_dir = result / "keyframes"
    keys_dir.mkdir(exist_ok=True)
    folder = f"{rel}/keyframes"
    for pose in needed:
        rec, want, final = index["poses"].get(pose), use.get(pose), keys_dir / f"{pose}.png"
        if rec and final.is_file() and (want is None or rec["seed"] == seed + want):
            _publish(final, in_dir / input_name(character, pose))
            continue
        reports = []
        base = max(candidates, (want + 1) if want is not None else 0)

        def failed():
            return want is None and max(float(r.get("score", 0)) for r in reports) < MIN_SCORE
        while len(reports) < base or (failed() and len(reports) < 2 * candidates):
            reports.append(_candidate(client, out_dir, folder, turn_name, character, pose, seed + len(reports),
                                      index, log))
        k = want if want is not None else pick_candidate(reports)
        chosen = key_paths(out_dir, folder, pose, seed + k)["key"]
        shutil.copyfile(chosen, final)
        _publish(final, in_dir / input_name(character, pose))
        best = float(reports[k].get("score", 0))
        index["poses"][pose] = {"seed": seed + k, "score": reports[k].get("score"), "low_score": best < MIN_SCORE,
                                "warnings": reports[k].get("warnings", []),
                                "candidates": [{"seed": seed + i, "score": r.get("score"), "warnings": r.get("warnings", [])}
                                               for i, r in enumerate(reports)]}
        log(f"  {pose}: seed {seed + k}, score {best:.2f}{' (LOW)' if best < MIN_SCORE else ''}"
            + (f", {'; '.join(reports[k].get('warnings', []))}" if reports[k].get("warnings") else ""))
        _save_json(index_path, index)

    if not keyframes_only:
        def done(a):
            rec = index["anims"].get(a.name)
            return bool(rec) and Path(rec["out_dir"]).is_dir() and rec["keys"] == {
                k: index["poses"][k]["seed"] for k in a.keys}
        todo = [a for a in anims if not done(a)]
        if todo:
            client.free()
        for a in todo:
            log(f"animation {a.name}")
            api = build_api([input_name(character, k) for k in a.keys], name=f"{character}_{a.name}",
                            motion=a.motion, loop=a.loop, frames=a.frames, seed=seed,
                            segment_frames=a.segment_frames, open_in_aseprite=False, downscale=DOWNSCALE, fps=FPS)
            t = time.time()
            entry = client.run(api)
            index["anims"][a.name] = {"out_dir": entry["outputs"][EXPORT_ID]["text"][0],
                                      "keys": {k: index["poses"][k]["seed"] for k in a.keys},
                                      "seconds": round(time.time() - t, 1), **getattr(client, "last_stats", {})}
            _save_json(index_path, index)

    _overview(result, index, anims, needed, project_root)
    _save_json(index_path, index)
    return index


def _overview(result: Path, index: dict, anims: list, needed: list, project_root: Path) -> None:
    ov = result / "overview"
    ov.mkdir(exist_ok=True)
    items = [(p, result / "keyframes" / f"{p}.png") for p in needed if (result / "keyframes" / f"{p}.png").is_file()]
    if items:
        keyframe_sheet(items).save(ov / "keyframes.png")
    for a in anims:
        rec = index["anims"].get(a.name)
        if not rec:
            continue
        frames = natural(Path(rec["out_dir"]).glob("frames/*.png"))
        if not frames:
            continue
        write_gif(frames, ov / f"{a.name}.gif", fps=FPS)
        project = natural((Path(project_root) / "Assets" / "Art" / a.project_dir).glob("*.png"))
        compare(project, frames).save(ov / f"{a.name}_compare.png")


class ComfyClient:
    """Queue API prompts on a running ComfyUI and wait for them (standard library only)."""

    def __init__(self, server: str, input_dir: Path, output_dir: Path, timeout: float = 3600):
        self.server, self.input_dir, self.output_dir, self.timeout = server.rstrip("/"), input_dir, output_dir, timeout
        self.last_stats = {}

    def _post(self, path: str, payload=None):
        data = json.dumps(payload).encode() if payload is not None else None
        req = urllib.request.Request(self.server + path, data=data, headers={"Content-Type": "application/json"})
        try:
            with urllib.request.urlopen(req, timeout=60) as r:
                body = r.read().decode("utf-8")
        except urllib.error.HTTPError as e:
            raise RuntimeError(f"ComfyUI {path}: {e.read().decode('utf-8', 'replace')[:3000]}") from None
        return json.loads(body) if body.strip() else {}

    def run(self, api: dict) -> dict:
        log = tempfile.NamedTemporaryFile("w+", suffix=".csv", delete=False)
        gpu = subprocess.Popen(["nvidia-smi", "--query-gpu=memory.used", "--format=csv,noheader,nounits", "-lms", "1000"],
                               stdout=log, stderr=subprocess.DEVNULL, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        try:
            queued = self._post("/prompt", {"prompt": api, "client_id": uuid.uuid4().hex})
            if queued.get("node_errors"):
                raise RuntimeError(f"ComfyUI rejected the prompt: {json.dumps(queued['node_errors'])[:3000]}")
            pid, start = queued["prompt_id"], time.time()
            while time.time() - start < self.timeout:
                time.sleep(3)
                entry = self._post(f"/history/{pid}").get(pid)
                if entry and entry.get("status", {}).get("completed") is not None:
                    if entry["status"].get("status_str") != "success":
                        raise RuntimeError(f"ComfyUI run failed: {json.dumps(entry['status'].get('messages'))[-3000:]}")
                    return entry
            raise RuntimeError(f"ComfyUI run timed out after {self.timeout} s")
        finally:
            gpu.terminate()
            gpu.wait()
            log.seek(0)
            used = [int(v) for v in log.read().split() if v.strip().isdigit()]
            log.close()
            os.unlink(log.name)
            self.last_stats = {"peak_vram_mib": max(used)} if used else {}

    def free(self) -> None:
        self._post("/free", {"unload_models": True, "free_memory": True})


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--turnaround", type=Path, required=True)
    ap.add_argument("--character", default="hoodie")
    ap.add_argument("--anims", default="", help="comma-separated names from data/anims.json (default: all)")
    ap.add_argument("--seed", type=int, help="default 7 (a continued --result keeps its own)")
    ap.add_argument("--candidates", type=int, help="default 2; more are made when all score low")
    ap.add_argument("--keyframes-only", action="store_true")
    ap.add_argument("--use", action="append", default=[], metavar="POSE=N", help="use candidate N (0-based) for POSE")
    ap.add_argument("--result", type=Path, help="continue in this result folder")
    ap.add_argument("--server", default="http://127.0.0.1:8188")
    ap.add_argument("--input-dir", type=Path, default=SHARED / "input")
    ap.add_argument("--output-dir", type=Path, default=SHARED / "output")
    args = ap.parse_args(argv)
    _, poses = load_poses(DATA / "poses.json")
    anims = load_anims(DATA / "anims.json", poses)
    if args.anims:
        wanted = [s.strip() for s in args.anims.split(",") if s.strip()]
        unknown = set(wanted) - {a.name for a in anims}
        if unknown:
            ap.error(f"unknown animations: {', '.join(sorted(unknown))}")
        anims = [a for a in anims if a.name in wanted]
    use = {}
    for item in args.use:
        pose, _, n = item.partition("=")
        use[pose.strip()] = int(n)
    client = ComfyClient(args.server, args.input_dir, args.output_dir)
    index = run_character(client, turnaround=args.turnaround, character=args.character, anims=anims, poses=poses,
                          seed=args.seed, candidates=args.candidates, result_dir=args.result,
                          keyframes_only=args.keyframes_only, use=use)
    print(index["result_dir"])
    return 0


if __name__ == "__main__":
    sys.exit(main())
