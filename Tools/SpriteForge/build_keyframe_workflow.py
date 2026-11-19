"""Build the SpriteForge keyframe workflow: turnaround + pose -> one 64 px keyframe with Qwen-Image-Edit-2511.

python Tools/SpriteForge/build_keyframe_workflow.py [--server URL]
writes workflows/sprite_forge_qwen_keyframe.api.json and, with a running ComfyUI, the UI workflow .json.
"""
import argparse
import json
from pathlib import Path
import sys
import urllib.request

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from spriteforge.export import validate_name  # noqa: E402
from spriteforge.keyfiles import validate_folder  # noqa: E402
from spriteforge.keyprompt import DEFAULT_KEY_STYLE  # noqa: E402

KEY_SAVE_ID = "60"
SIZE = 1024
SPRITE = 64
PATCH = 16
QWEN_MODELS = {m["role"]: m["name"] for m in json.loads((HERE / "models.json").read_text(encoding="utf-8"))
               if m["role"].startswith("qwen_")}
WIDGET_TYPES = {"INT", "FLOAT", "STRING", "BOOLEAN", "COMBO"}


def node(class_type: str, title: str, **inputs) -> dict:
    return {"class_type": class_type, "_meta": {"title": title}, "inputs": inputs}


def _pixelize(title: str, image: list) -> dict:
    return node("PixelOEPixelize+", title, image=image, downscale_mode="contrast", target_size=SPRITE,
                patch_size=PATCH, thickness=1, color_matching=True, upscale=False)


def build_keyframe_api(turnaround: str, pose: str, *, character: str, seed: int = 7, folder: str = "",
                       publish: bool = True, steps: int = 4, cfg: float = 1.0, shift: float = 3.1,
                       lora_strength: float = 1.0, style: str = DEFAULT_KEY_STYLE, max_colors: int = 32) -> dict:
    validate_name(character)
    validate_name(pose)
    validate_folder(folder)
    if steps < 1 or cfg <= 0 or not 1 <= max_colors <= 64:
        raise ValueError("steps >= 1, cfg > 0, max_colors 1..64")
    api = {
        "1": node("LoadImage", "4면도", image=turnaround),
        "2": node("SpriteForgeTurnaround", "4면도 자르기", image=["1", 0], view_names="LEFT,RIGHT,FRONT,BACK",
                  side="RIGHT", front="FRONT"),
        "3": node("SpriteForgeReferenceCanvas", "팔레트용 기준 (옆모습)", side=["2", 0]),
        "4": _pixelize("팔레트용 축소", ["3", 0]),
        "5": node("SpriteForgePoseGuide", "포즈 가이드", pose=pose, style=style),
        "6": node("PrimitiveInt", "시드 (생성·파일 이름 공용)", value=seed),
        "10": node("UnetLoaderGGUF", "Qwen 편집 모델", unet_name=QWEN_MODELS["qwen_unet"]),
        "11": node("LoraLoaderModelOnly", "Lightning 4단계", model=["10", 0], lora_name=QWEN_MODELS["qwen_lora"],
                   strength_model=lora_strength),
        "12": node("ModelSamplingAuraFlow", "shift", model=["11", 0], shift=shift),
        "13": node("CFGNorm", "CFGNorm", model=["12", 0], strength=1.0),
        "14": node("CLIPLoader", "텍스트 인코더", clip_name=QWEN_MODELS["qwen_clip"], type="qwen_image",
                   device="default"),
        "15": node("VAELoader", "VAE", vae_name=QWEN_MODELS["qwen_vae"]),
        "16": node("TextEncodeQwenImageEditPlus", "지시 (옆·앞·포즈)", clip=["14", 0], prompt=["5", 2], vae=["15", 0],
                   image1=["2", 0], image2=["2", 1], image3=["5", 0]),
        "17": node("TextEncodeQwenImageEditPlus", "부정 (cfg 1에서는 안 씀)", clip=["14", 0], prompt="", vae=["15", 0],
                   image1=["2", 0], image2=["2", 1], image3=["5", 0]),
        "18": node("FluxKontextMultiReferenceLatentMethod", "참조 방식 +", conditioning=["16", 0],
                   reference_latents_method="index_timestep_zero"),
        "19": node("FluxKontextMultiReferenceLatentMethod", "참조 방식 -", conditioning=["17", 0],
                   reference_latents_method="index_timestep_zero"),
        "20": node("EmptySD3LatentImage", "1024 캔버스", width=SIZE, height=SIZE, batch_size=1),
        "21": node("KSampler", "생성", model=["13", 0], seed=["6", 0], steps=steps, cfg=cfg, sampler_name="euler",
                   scheduler="simple", positive=["18", 0], negative=["19", 0], latent_image=["20", 0], denoise=1.0),
        "22": node("VAEDecode", "디코드", samples=["21", 0], vae=["15", 0]),
        "30": node("SpriteForgeKeyFit", "배경 빼기·가이드 맞춤", image=["22", 0], pose=["5", 1]),
        "31": _pixelize("64px 축소", ["30", 0]),
        "32": node("SpriteForgeKeyFinish", "팔레트 맞춤", image=["31", 0], palette_source=["4", 0], pose=["5", 1],
                   max_colors=max_colors, tidy=True, outline=True),
        KEY_SAVE_ID: node("SpriteForgeKeySave", "키프레임 저장", keyframe=["32", 0], raw=["22", 0], guide=["5", 0],
                          report=["30", 1], pose=["5", 1], character=character, seed=["6", 0], folder=folder,
                          publish=publish),
        "40": node("PreviewImage", "면 찾기", images=["2", 2]),
        "41": node("PreviewImage", "포즈 가이드", images=["5", 0]),
        "42": node("PreviewImage", "맞춤 결과 (가이드 겹침)", images=["30", 2]),
        "43": node("PreviewAny", "맞춤 점수·경고", source=["30", 1]),
        "44": node("PreviewImage", "키프레임 ×4", images=["32", 1]),
        "45": node("PreviewImage", "캐릭터 팔레트", images=["32", 2]),
    }
    return api


def _is_link(v) -> bool:
    return isinstance(v, list) and len(v) == 2 and isinstance(v[0], str) and isinstance(v[1], int)


def _depths(api: dict) -> dict:
    memo = {}

    def depth(k):
        if k not in memo:
            memo[k] = 0
            ups = [v[0] for v in api[k]["inputs"].values() if _is_link(v)]
            memo[k] = 1 + max((depth(u) for u in ups), default=-1)
        return memo[k]
    for k in api:
        depth(k)
    return memo


def api_to_ui(api: dict, object_info: dict) -> dict:
    """A loadable UI workflow (nodes, links, widget values in definition order) from an API prompt."""
    ids = {k: int(k) for k in api}
    depth = _depths(api)
    rows = {}
    nodes, links = [], []
    order = sorted(api, key=lambda k: (depth[k], ids[k]))
    built = {}
    for k in order:
        n, info = api[k], object_info[api[k]["class_type"]]
        spec = {**info["input"].get("required", {}), **info["input"].get("optional", {})}
        names = info["input_order"].get("required", []) + info["input_order"].get("optional", [])
        inputs, values = [], []
        for name in names:
            s = spec[name]
            typ = "COMBO" if isinstance(s[0], list) else s[0]
            opts = s[1] if len(s) > 1 and isinstance(s[1], dict) else {}
            v = n["inputs"].get(name)
            if typ in WIDGET_TYPES and not opts.get("forceInput"):
                inputs.append({"name": name, "type": typ, "widget": {"name": name}, "link": None})
                values.append(opts.get("default", "") if _is_link(v) or v is None else v)
                # the frontend adds a control widget to these, saved right after the value
                if opts.get("control_after_generate") or (typ == "INT" and name in ("seed", "noise_seed")):
                    values.append("fixed")
                if opts.get("image_upload"):
                    values.append("image")
            else:
                inputs.append({"name": name, "type": typ, "link": None})
        col = depth[k]
        rows[col] = rows.get(col, 0) + 1
        built[k] = {"id": ids[k], "type": n["class_type"], "pos": [100 + col * 380, 100 + (rows[col] - 1) * 260],
                    "size": [320, 180], "flags": {}, "order": len(built), "mode": 0, "inputs": inputs,
                    "outputs": [{"name": nm, "type": t, "links": None}
                                for nm, t in zip(info.get("output_name", info["output"]), info["output"])],
                    "title": n.get("_meta", {}).get("title", n["class_type"]),
                    "properties": {"Node name for S&R": n["class_type"]}, "widgets_values": values}
    for k in order:
        for name, v in api[k]["inputs"].items():
            if not _is_link(v):
                continue
            src, slot = v
            entry = next(i for i in built[k]["inputs"] if i["name"] == name)
            lid = len(links) + 1
            entry["link"] = lid
            out = built[src]["outputs"][slot]
            out["links"] = (out["links"] or []) + [lid]
            links.append([lid, ids[src], slot, ids[k], built[k]["inputs"].index(entry), out["type"]])
    nodes = [built[k] for k in order]
    return {"id": "00000000-0000-0000-0000-000000000000", "revision": 0, "last_node_id": max(ids.values()),
            "last_link_id": len(links), "nodes": nodes, "links": links, "groups": [], "config": {},
            "extra": {"ds": {"scale": 0.8, "offset": [0, 0]}}, "version": 0.4}


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--server", default="http://127.0.0.1:8188")
    args = parser.parse_args()
    api = build_keyframe_api("sf_hoodie_turnaround.png", "stand", character="hoodie")
    out = HERE / "workflows"
    (out / "sprite_forge_qwen_keyframe.api.json").write_text(json.dumps(api, ensure_ascii=False, indent=1),
                                                             encoding="utf-8")
    with urllib.request.urlopen(f"{args.server.rstrip('/')}/object_info", timeout=60) as r:
        info = json.loads(r.read().decode("utf-8"))
    ui = api_to_ui(api, info)
    (out / "sprite_forge_qwen_keyframe.json").write_text(json.dumps(ui, ensure_ascii=False, indent=1),
                                                         encoding="utf-8")
    print("wrote", out)


if __name__ == "__main__":
    main()
