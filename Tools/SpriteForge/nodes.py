"""ComfyUI wrappers around the spriteforge core. Only this file touches torch/folder_paths."""
import hashlib
import json
import os
from pathlib import Path
import uuid

import numpy as np
from PIL import Image, ImageDraw, ImageOps
import torch

from aiohttp import web
import folder_paths
from server import PromptServer

from .spriteforge.aseprite import find_aseprite
from .spriteforge.clean import diagnose
from .spriteforge.compat import alias_pixeloe
from .spriteforge.export import validate_name
from .spriteforge.gamepose import editor_pose, load_game_poses, pose_to_dict
from .spriteforge.job import export_result
from .spriteforge.pipeline import MAX_KEYFRAMES, clean_frames, pick_frames, prepare
from .spriteforge.prompts import DEFAULT_STYLE, NEGATIVE, compose_positive
from .spriteforge.shrink import finish_downscaled
from .spriteforge.keyart import (add_outline, align, character_palette, finish_keyframe, key_out, reference_canvas,
                                 score, snap_to_ground)
from .spriteforge.keyfiles import input_name, key_paths, validate_folder
from .spriteforge.keyprompt import DEFAULT_KEY_STYLE, compose_game_prompt, compose_key_prompt
from .spriteforge.poses import draw_guide, load_poses
from .spriteforge.posestore import list_presets, save_preset
from .spriteforge.hires import RESOLUTIONS, finish_hires
from .spriteforge.overlay import overlay_weapon
from .spriteforge.references import references
from .spriteforge.turnaround import crop, find_views
from .spriteforge.weapon import read_weapon

CATEGORY = "SpriteForge"
KEY_CATEGORY = "SpriteForge/키프레임 생성"
DATA_DIR = Path(__file__).resolve().parent / "data"
POSE_SETTINGS, POSES = load_poses(DATA_DIR / "poses.json")
GAME_POSES_PATH = DATA_DIR / "poses_game.json"
GAME_SETTINGS, GAME_POSES = load_game_poses(GAME_POSES_PATH)
USER_POSES_PATH = DATA_DIR / "poses_user.json"


@PromptServer.instance.routes.get("/spriteforge/poses")
async def _get_poses(request):
    try:
        return web.json_response(list_presets(GAME_POSES_PATH, USER_POSES_PATH))
    except (ValueError, OSError) as e:
        return web.json_response({"error": str(e)}, status=500)


@PromptServer.instance.routes.post("/spriteforge/poses")
async def _post_poses(request):
    try:
        body = await request.json()
        if not isinstance(body, dict) or not isinstance(body.get("pose"), dict):
            raise ValueError("body must be {\"name\": str, \"pose\": object}")
        return web.json_response(save_preset(GAME_POSES_PATH, USER_POSES_PATH, body.get("name"), body["pose"]))
    except ValueError as e:
        return web.json_response({"error": str(e)}, status=400)


def _settings(pose):
    return pose.settings or POSE_SETTINGS


SEGMENTS = MAX_KEYFRAMES - 1
MODEL_INPUTS = ("unet_name", "clip_name", "vae_name", "lora_name", "ckpt_name")

alias_pixeloe()  # lets comfyui_essentials' 🔧 Pixelize run with pixeloe 0.1.x (see spriteforge/compat.py)


def to_u8(t: torch.Tensor) -> np.ndarray:
    return (t.clamp(0, 1) * 255).round().to(torch.uint8).cpu().numpy()


def to_tensor(a: np.ndarray) -> torch.Tensor:
    a = np.asarray(a, np.uint8)
    if a.ndim == 3:
        a = a[None]
    return torch.from_numpy(a.astype(np.float32) / 255)


def on_color(rgba: np.ndarray, color, scale: int = 1) -> np.ndarray:
    rgba = np.asarray(rgba, np.uint8)
    a = rgba[..., 3:4].astype(np.float32) / 255
    rgb = (rgba[..., :3] * a + np.asarray(color, np.float32) * (1 - a)).round().astype(np.uint8)
    return np.repeat(np.repeat(rgb, scale, axis=0), scale, axis=1)


def on_white(rgba: np.ndarray, scale: int = 1) -> np.ndarray:
    return on_color(rgba, (255, 255, 255), scale)


class SpriteForgeKeyframe:
    @classmethod
    def INPUT_TYPES(cls):
        input_dir = folder_paths.get_input_directory()
        files = [f for f in os.listdir(input_dir) if os.path.isfile(os.path.join(input_dir, f))]
        files = folder_paths.filter_files_content_types(files, ["image"])
        return {"required": {"image": (sorted(files), {"image_upload": True})}}

    RETURN_TYPES = ("SF_KEYFRAME", "IMAGE")
    RETURN_NAMES = ("keyframe", "preview")
    FUNCTION = "load"
    CATEGORY = CATEGORY
    DESCRIPTION = "투명 배경 PNG 키프레임을 RGBA 그대로 불러온다."

    def load(self, image):
        img = ImageOps.exif_transpose(Image.open(folder_paths.get_annotated_filepath(image)))
        rgba = np.asarray(img.convert("RGBA"))
        return (rgba, to_tensor(on_white(rgba)))

    @classmethod
    def IS_CHANGED(cls, image):
        with open(folder_paths.get_annotated_filepath(image), "rb") as f:
            return hashlib.sha256(f.read()).hexdigest()

    @classmethod
    def VALIDATE_INPUTS(cls, image):
        if not folder_paths.exists_annotated_filepath(image):
            return f"Invalid image file: {image}"
        return True


class SpriteForgePrepare:
    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {
            "keyframe_1": ("SF_KEYFRAME",), "keyframe_2": ("SF_KEYFRAME",),
            "input_cell": ("INT", {"default": 1, "min": 1, "max": 64, "tooltip": "입력 이미지에서 도트 한 칸의 px"}),
            "grid": ("INT", {"default": 0, "min": 0, "max": 64, "tooltip": "영상에서 도트 한 칸의 px. 0 = 자동"}),
            "loop": ("BOOLEAN", {"default": False, "tooltip": "켜면 키프레임 1을 마지막에 다시 붙인다"}),
            "max_colors": ("INT", {"default": 64, "min": 2, "max": 256}),
        }, "optional": {f"keyframe_{i}": ("SF_KEYFRAME",) for i in range(3, MAX_KEYFRAMES + 1)}}

    RETURN_TYPES = ("SF_SPEC", "INT", "INT") + ("IMAGE",) * (2 * SEGMENTS) + ("IMAGE", "STRING")
    RETURN_NAMES = (("spec", "width", "height")
                    + tuple(f"seg{i}_{e}" for i in range(1, SEGMENTS + 1) for e in ("start", "end"))
                    + ("palette", "report"))
    FUNCTION = "run"
    CATEGORY = CATEGORY

    def run(self, keyframe_1, keyframe_2, input_cell, grid, loop, max_colors, **optional):
        keyframes = [keyframe_1, keyframe_2] + [optional[f"keyframe_{i}"] for i in range(3, MAX_KEYFRAMES + 1)
                                                if optional.get(f"keyframe_{i}") is not None]
        spec = prepare(keyframes, input_cell, grid, loop, max_colors)
        kf = spec.keyframes
        segs = []
        for i in range(SEGMENTS):
            if i < spec.segment_count:
                segs += [to_tensor(kf[i]), to_tensor(kf[i + 1])]
            else:
                segs += [to_tensor(kf[-1]), to_tensor(kf[-1])]
        swatch = np.repeat(np.repeat(spec.palette[None], 32, axis=0), 32, axis=1)
        p = spec.plan
        report = {"frame": [p.frame_w, p.frame_h], "grid": p.grid, "canvas": [p.canvas_w, p.canvas_h],
                  "segments": spec.segment_count, "background": "%02x%02x%02x" % spec.background,
                  "palette_size": int(len(spec.palette)), "warnings": spec.warnings}
        return (spec, p.canvas_w, p.canvas_h, *segs, to_tensor(swatch),
                json.dumps(report, ensure_ascii=False, indent=2))


class SpriteForgeMotion:
    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {
            "motion": ("STRING", {"multiline": True, "default": "the character throws a quick straight punch forward"}),
            "style": ("STRING", {"multiline": True, "default": DEFAULT_STYLE,
                                 "tooltip": "motion 뒤에 붙는 공통 문구(시점, 고정 카메라, 단색 배경 등)"}),
            "seed": ("INT", {"default": 7, "min": 0, "max": 0xffffffffffffffff - SEGMENTS}),
            "segment_frames": ("INT", {"default": 33, "min": 5, "max": 129, "step": 4,
                                       "tooltip": "구간당 영상 프레임 수(4n+1, 16fps)"}),
        }}

    RETURN_TYPES = ("STRING", "STRING", "INT") + ("INT",) * SEGMENTS + ("STRING",)
    RETURN_NAMES = ("positive", "negative", "length") + tuple(f"seed_{i}" for i in range(1, SEGMENTS + 1)) + ("settings",)
    FUNCTION = "run"
    CATEGORY = CATEGORY

    def run(self, motion, style, seed, segment_frames):
        if (segment_frames - 1) % 4:
            raise ValueError("segment_frames must be 4n+1 (5, 9, ..., 33, ...)")
        positive = compose_positive(motion, style)
        settings = {"motion": motion, "style": style, "positive": positive, "negative": NEGATIVE,
                    "seed": seed, "segment_frames": segment_frames}
        return (positive, NEGATIVE, segment_frames, *[seed + i for i in range(SEGMENTS)],
                json.dumps(settings, ensure_ascii=False))


class SpriteForgeSample:
    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {
            "spec": ("SF_SPEC",),
            "frames": ("INT", {"default": 8, "min": 1, "max": 256, "tooltip": "시트 총 프레임 수"}),
            "use_source_keyframes": ("BOOLEAN", {"default": True}),
        }, "optional": {f"segment_{i}": ("IMAGE", {"lazy": True}) for i in range(1, SEGMENTS + 1)}}

    RETURN_TYPES = ("IMAGE", "IMAGE", "STRING")
    RETURN_NAMES = ("picked", "stitched", "picks")
    FUNCTION = "run"
    CATEGORY = CATEGORY

    def check_lazy_status(self, spec, frames, use_source_keyframes, **segments):
        return [f"segment_{i}" for i in range(1, spec.segment_count + 1)
                if f"segment_{i}" in segments and segments[f"segment_{i}"] is None]

    def run(self, spec, frames, use_source_keyframes, **segments):
        videos = []
        for i in range(1, spec.segment_count + 1):
            video = segments.get(f"segment_{i}")
            if video is None:
                raise ValueError(f"segment_{i} is not connected")
            videos.append(to_u8(video))
        picked, stitched, picks = pick_frames(spec, videos, frames, use_source_keyframes)
        info = [{"index": p.index, "segment": p.segment, "keyframe": p.keyframe,
                 "source": bool(use_source_keyframes and p.keyframe is not None)} for p in picks]
        return (to_tensor(np.stack(picked)), to_tensor(stitched), json.dumps(info))


class SpriteForgeClean:
    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {
            "spec": ("SF_SPEC",), "picked": ("IMAGE",), "picks": ("STRING", {"forceInput": True}),
            "despeckle": ("FLOAT", {"default": 0.035, "min": 0.0, "max": 0.2, "step": 0.005}),
        }}

    RETURN_TYPES = ("SF_FRAMES", "IMAGE", "STRING", "IMAGE")
    RETURN_NAMES = ("frames", "preview", "diagnostics", "image")
    OUTPUT_TOOLTIPS = ("", "", "", "정리한 프레임을 배경색 위에 놓은 원래 크기 이미지. 다운스케일 노드에 연결한다")
    FUNCTION = "run"
    CATEGORY = CATEGORY

    def run(self, spec, picked, picks, despeckle):
        info = json.loads(picks)
        exact = [i for i, p in enumerate(info) if p.get("source")]
        frames = clean_frames(spec, list(to_u8(picked)), despeckle, exact=exact)
        slots = [i for i, p in enumerate(info) if p["keyframe"] is not None]
        preview = np.stack([on_white(f, 4) for f in frames])
        image = np.stack([on_color(f, spec.background) for f in frames])
        return (frames, to_tensor(preview), json.dumps(diagnose(frames, slots)), to_tensor(image))


class SpriteForgeDownscaled:
    """Frames back from a downscale node: snap to the run palette, key the background, tidy stray pixels."""

    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {
            "spec": ("SF_SPEC",), "image": ("IMAGE", {"tooltip": "다운스케일 노드가 줄인 프레임 (배경색 위)"}),
            "tidy": ("BOOLEAN", {"default": True, "tooltip": "외톨이 점·구멍·어중간한 색 한 점 정리"}),
        }}

    RETURN_TYPES = ("SF_FRAMES", "IMAGE")
    RETURN_NAMES = ("frames", "preview")
    FUNCTION = "run"
    CATEGORY = CATEGORY

    def run(self, spec, image, tidy):
        frames = finish_downscaled(list(to_u8(image)), spec.palette, spec.background, tidy)
        preview = np.stack([on_white(f, 4) for f in frames])
        return (frames, to_tensor(preview))


class SpriteForgeExport:
    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {
            "spec": ("SF_SPEC",), "frames": ("SF_FRAMES",), "picked": ("IMAGE",), "stitched": ("IMAGE",),
            "picks": ("STRING", {"forceInput": True}), "diagnostics": ("STRING", {"forceInput": True}),
            "motion_settings": ("STRING", {"forceInput": True}),
            "name": ("STRING", {"default": "sprite"}),
            "fps": ("INT", {"default": 12, "min": 1, "max": 60}),
            "open_in_aseprite": ("BOOLEAN", {"default": True}),
            "aseprite_path": ("STRING", {"default": ""}),
        }, "hidden": {"prompt": "PROMPT"}}

    RETURN_TYPES = ("STRING",)
    RETURN_NAMES = ("out_dir",)
    FUNCTION = "run"
    OUTPUT_NODE = True
    CATEGORY = CATEGORY

    def run(self, spec, frames, picked, stitched, picks, diagnostics, motion_settings, name, fps,
            open_in_aseprite, aseprite_path, prompt=None):
        validate_name(name)
        exe = find_aseprite(aseprite_path or None)
        if exe is None:
            raise RuntimeError("Aseprite를 찾을 수 없습니다. aseprite_path에 Aseprite.exe 경로를 넣어 주세요")
        models = sorted({str(v) for node in (prompt or {}).values()
                         for k, v in node.get("inputs", {}).items() if k in MODEL_INPUTS})
        try:
            import comfyui_version
            comfy_version = comfyui_version.__version__
        except ImportError:
            comfy_version = None
        out_dir, written = export_result(
            spec, frames, list(to_u8(picked)), to_u8(stitched), json.loads(picks), json.loads(diagnostics),
            json.loads(motion_settings), name=name, fps=fps, out_base=Path(folder_paths.get_output_directory()),
            exe=exe, open_after=open_in_aseprite, prompt=prompt, comfy_version=comfy_version, models=models)
        preview_name = f"spriteforge_{uuid.uuid4().hex[:8]}.png"
        sheet = np.asarray(Image.open(written["sheet"]))
        Image.fromarray(on_white(sheet, 4)).save(Path(folder_paths.get_temp_directory()) / preview_name)
        return {"ui": {"images": [{"filename": preview_name, "subfolder": "", "type": "temp"}],
                       "text": [str(out_dir)]},
                "result": (str(out_dir),)}


def _single(image) -> np.ndarray:
    return to_u8(image)[0][..., :3]


class SpriteForgeTurnaround:
    """Find the views on a turnaround sheet; the side and front views become Qwen's reference pictures."""

    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {
            "image": ("IMAGE",),
            "view_names": ("STRING", {"default": "LEFT,RIGHT,FRONT,BACK", "tooltip": "왼쪽부터 면 이름"}),
            "side": ("STRING", {"default": "RIGHT", "tooltip": "오른쪽을 보는 옆모습 면"}),
            "front": ("STRING", {"default": "FRONT"}),
        }}

    RETURN_TYPES = ("IMAGE", "IMAGE", "IMAGE")
    RETURN_NAMES = ("side", "front", "views")
    FUNCTION = "run"
    CATEGORY = KEY_CATEGORY

    def run(self, image, view_names, side, front):
        rgb = _single(image)
        names = [s.strip() for s in view_names.split(",") if s.strip()]
        for n in (side, front):
            if n not in names:
                raise ValueError(f"{n} is not one of the view names {names}")
        views = find_views(rgb, names)
        preview = Image.fromarray(rgb.copy())
        dr = ImageDraw.Draw(preview)
        for n, box in views.items():
            dr.rectangle(box, outline=(255, 0, 0), width=4)
            dr.text((box[0] + 6, box[1] + 6), n, fill=(255, 0, 0))
        return (to_tensor(crop(rgb, views[side], pad=8)), to_tensor(crop(rgb, views[front], pad=8)),
                to_tensor(np.asarray(preview)))


class SpriteForgeReferenceCanvas:
    """The side view at standing size on the green canvas; shrunk by 🔧 Pixelize it gives the palette."""

    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {"side": ("IMAGE",)}}

    RETURN_TYPES = ("IMAGE",)
    RETURN_NAMES = ("canvas",)
    FUNCTION = "run"
    CATEGORY = KEY_CATEGORY

    def run(self, side):
        return (to_tensor(reference_canvas(_single(side), POSE_SETTINGS)),)


class SpriteForgePoseGuide:
    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {
            "pose": (sorted(POSES), {"default": "stand"}),
            "style": ("STRING", {"default": DEFAULT_KEY_STYLE, "multiline": True,
                                 "tooltip": "그림체 문구. 포즈 설명은 data/poses.json의 text가 앞에 붙는다"}),
        }}

    RETURN_TYPES = ("IMAGE", "SF_POSE", "STRING")
    RETURN_NAMES = ("guide", "pose", "prompt")
    FUNCTION = "run"
    CATEGORY = KEY_CATEGORY

    def run(self, pose, style):
        p = POSES[pose]
        return (to_tensor(draw_guide(p, _settings(p))), p, compose_key_prompt(p.text, style))


class SpriteForgePoseEditor:
    """Game pose from the in-node editor (web/pose_editor.js), which keeps the pose in the hidden pose_json widget."""

    @classmethod
    def INPUT_TYPES(cls):
        stand = GAME_POSES["g_stand"]
        return {"required": {
            "name": ("STRING", {"default": "g_pose", "tooltip": "키프레임 이름 (파일 이름에 쓰임, g_로 시작)"}),
            "text": ("STRING", {"multiline": True, "default": stand.text,
                                "tooltip": "동작 설명 (영어). 예: end of a horizontal slash"}),
            "pose_json": ("STRING", {"default": json.dumps(pose_to_dict(stand)),
                                     "tooltip": "편집 화면이 쓰는 포즈 JSON (화면에서는 숨김)"}),
        }}

    RETURN_TYPES = ("IMAGE", "SF_POSE", "STRING")
    RETURN_NAMES = ("guide", "pose", "report")
    FUNCTION = "run"
    CATEGORY = KEY_CATEGORY

    def run(self, name, text, pose_json):
        pose = editor_pose(name, text, pose_json, GAME_SETTINGS, GAME_POSES["g_stand"])
        report = {"name": pose.name, "front_foot": pose.front_foot, "warnings": list(pose.warnings)}
        return (to_tensor(draw_guide(pose, _settings(pose))), pose, json.dumps(report, ensure_ascii=False))


class SpriteForgeKeyFit:
    """Key out the green, check the figure against the guide and move it onto the guide / ground row."""

    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {"image": ("IMAGE",), "pose": ("SF_POSE",)}}

    RETURN_TYPES = ("IMAGE", "STRING", "IMAGE")
    RETURN_NAMES = ("image", "report", "preview")
    FUNCTION = "run"
    CATEGORY = KEY_CATEGORY

    def run(self, image, pose):
        rgb = _single(image)
        cfg = _settings(pose)
        size = cfg.canvas * cfg.scale
        notes = []
        if rgb.shape[:2] != (size, size):
            notes.append(f"resized from {rgb.shape[1]}x{rgb.shape[0]}")
            rgb = np.asarray(Image.fromarray(rgb).resize((size, size), Image.LANCZOS))
        out, mask, info = align(rgb, key_out(rgb), pose, cfg)
        info["warnings"] = list(pose.warnings) + notes + info["warnings"]
        info["score"] = round(score(info), 4)
        info["pose"] = pose.name
        guide = draw_guide(pose, cfg)
        preview = np.where(guide.any(-1, keepdims=True), (guide * 0.6 + out * 0.4).astype(np.uint8), out)
        return (to_tensor(out), json.dumps(info, ensure_ascii=False), to_tensor(preview))


class SpriteForgeKeyFinish:
    """Snap the 64 px keyframe to the character palette taken from the shrunk turnaround view."""

    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {
            "image": ("IMAGE", {"tooltip": "🔧 Pixelize가 64px로 줄인 키프레임 (초록 배경 위)"}),
            "palette_source": ("IMAGE", {"tooltip": "🔧 Pixelize가 줄인 4면도 옆모습"}),
            "pose": ("SF_POSE", {"tooltip": "땅을 딛는 포즈면 발바닥 줄을 땅 줄에 다시 맞춘다"}),
            "max_colors": ("INT", {"default": 32, "min": 1, "max": 64}),
            "tidy": ("BOOLEAN", {"default": True}),
            "outline": ("BOOLEAN", {"default": True, "tooltip": "실루엣 바깥에 팔레트의 가장 어두운 색으로 1px 외곽선"}),
        }}

    RETURN_TYPES = ("SF_KEYFRAME", "IMAGE", "IMAGE")
    RETURN_NAMES = ("keyframe", "preview", "palette")
    FUNCTION = "run"
    CATEGORY = KEY_CATEGORY

    def run(self, image, palette_source, pose, max_colors, tidy, outline):
        rgb64 = _single(image)
        cfg = _settings(pose)
        c = cfg.canvas
        if rgb64.shape[:2] != (c, c):
            raise ValueError(f"expected a {c}x{c} image from the downscale node, got {rgb64.shape[1]}x{rgb64.shape[0]}")
        palette = character_palette(_single(palette_source), max_colors)
        key = finish_keyframe(rgb64, palette, tidy=tidy)
        if outline:
            key = add_outline(key, palette)
        if pose.grounded:
            key = snap_to_ground(key, cfg)
        strip = np.repeat(np.repeat(palette[None], 16, axis=0), 16, axis=1)
        return (key, to_tensor(on_white(key, 4)), to_tensor(strip))


class SpriteForgeKeySave:
    """Save the keyframe (and the raw picture, guide and fit report) under output; publish it to input."""

    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {
            "keyframe": ("SF_KEYFRAME",), "raw": ("IMAGE",), "guide": ("IMAGE",),
            "report": ("STRING", {"forceInput": True}), "pose": ("SF_POSE",),
            "character": ("STRING", {"default": "hoodie"}),
            "seed": ("INT", {"default": 7, "min": 0, "max": 0xffffffffffffffff, "tooltip": "생성 시드 (파일 이름용)"}),
            "folder": ("STRING", {"default": "", "tooltip": "output 아래 폴더. 비우면 SpriteForge/keyframes/<character>"}),
            "publish": ("BOOLEAN", {"default": True,
                                    "tooltip": "input 폴더에 sf_<character>_<pose>.png로 저장 (영상 워크플로에서 고를 수 있음)"}),
        }}

    RETURN_TYPES = ("STRING",)
    RETURN_NAMES = ("path",)
    FUNCTION = "run"
    OUTPUT_NODE = True
    CATEGORY = KEY_CATEGORY

    def run(self, keyframe, raw, guide, report, pose, character, seed, folder, publish):
        validate_name(character)
        folder = validate_folder(folder or f"SpriteForge/keyframes/{character}")
        paths = key_paths(Path(folder_paths.get_output_directory()), folder, pose.name, seed)
        paths["key"].parent.mkdir(parents=True, exist_ok=True)
        Image.fromarray(keyframe, "RGBA").save(paths["key"])
        Image.fromarray(_single(raw)).save(paths["raw"])
        Image.fromarray(_single(guide)).save(paths["guide"])
        info = json.loads(report)
        info.update(character=character, seed=seed, pose=pose.name, pose_text=pose.text)
        paths["report"].write_text(json.dumps(info, ensure_ascii=False, indent=1), encoding="utf-8")
        if publish:
            Image.fromarray(keyframe, "RGBA").save(Path(folder_paths.get_input_directory())
                                                   / input_name(character, pose.name))
        preview_name = f"spriteforge_key_{uuid.uuid4().hex[:8]}.png"
        Image.fromarray(on_white(keyframe, max(1, 512 // keyframe.shape[1]))).save(Path(folder_paths.get_temp_directory()) / preview_name)
        return {"ui": {"images": [{"filename": preview_name, "subfolder": "", "type": "temp"}],
                       "text": [str(paths["key"])]},
                "result": (str(paths["key"]),)}


class SpriteForgeWeapon:
    """Read a weapon turnaround (or one side view): lay it flat, find the grip, the blade start and the blade colours."""

    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {
            "image": ("IMAGE",),
            "view_names": ("STRING", {"default": "SIDE", "tooltip": "왼쪽부터 면 이름. 하나면 그림 전체가 그 면"}),
            "side": ("STRING", {"default": "SIDE", "tooltip": "옆모습 면 이름"}),
            "grip_side": (["bottom", "top", "left", "right"],
                          {"tooltip": "원래 그림에서 손잡이가 있는 쪽"}),
            "grip_at": ("FLOAT", {"default": 0.12, "min": 0.0, "max": 0.9, "step": 0.01,
                                  "tooltip": "쥐는 점 위치. 손잡이 끝에서 무기 길이의 비율"}),
        }}

    RETURN_TYPES = ("IMAGE", "SF_WEAPON", "IMAGE")
    RETURN_NAMES = ("weapon_ref", "weapon", "preview")
    FUNCTION = "run"
    CATEGORY = KEY_CATEGORY

    def run(self, image, view_names, side, grip_side, grip_at):
        names = [n.strip() for n in view_names.split(",") if n.strip()]
        weapon, ref = read_weapon(_single(image), names, side.strip(), grip_side, grip_at)
        s = weapon.side
        pic = np.full(s.shape[:2] + (3,), 255, np.uint8)
        opaque = s[..., 3] >= 128
        pic[opaque] = s[..., :3][opaque]
        pil = Image.fromarray(pic).resize((s.shape[1] * 2, s.shape[0] * 2), Image.NEAREST)
        draw = ImageDraw.Draw(pil)
        for point, color in ((weapon.grip, (255, 0, 0)), (weapon.guard, (0, 0, 255))):
            if point is not None:
                x, y = point[0] * 2 + 1, point[1] * 2 + 1
                draw.ellipse((x - 4, y - 4, x + 4, y + 4), outline=color, width=2)
        return (to_tensor(ref), weapon, to_tensor(np.asarray(pil)))


class SpriteForgeReferences:
    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {
            "side": ("IMAGE",), "front": ("IMAGE",), "guide": ("IMAGE",), "pose": ("SF_POSE",),
            "style": ("STRING", {"default": DEFAULT_KEY_STYLE, "multiline": True,
                                 "tooltip": "그림체 문구. 포즈·무기 설명은 앞에 자동으로 붙는다"}),
        }, "optional": {"weapon_ref": ("IMAGE",)}}

    RETURN_TYPES = ("IMAGE", "IMAGE", "IMAGE", "STRING")
    RETURN_NAMES = ("image1", "image2", "image3", "prompt")
    FUNCTION = "run"
    CATEGORY = KEY_CATEGORY

    def run(self, side, front, guide, pose, style, weapon_ref=None):
        weapon = None if weapon_ref is None else _single(weapon_ref)
        a, b, c = references(_single(side), _single(front), _single(guide), weapon)
        prompt = compose_game_prompt(pose, _settings(pose), style, weapon=weapon is not None)
        return (to_tensor(a), to_tensor(b), to_tensor(c), prompt)


class SpriteForgeWeaponOverlay:
    """Replace the blade Qwen drew with the real weapon side view, in the right layer order."""

    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {"image": ("IMAGE",), "pose": ("SF_POSE",), "weapon": ("SF_WEAPON",)},
                "optional": {"report": ("STRING", {"forceInput": True})}}

    RETURN_TYPES = ("IMAGE", "IMAGE", "STRING")
    RETURN_NAMES = ("image", "preview", "report")
    FUNCTION = "run"
    CATEGORY = KEY_CATEGORY

    def run(self, image, pose, weapon, report=None):
        settings = _settings(pose)
        out, info = overlay_weapon(_single(image), pose, settings, weapon)
        data = json.loads(report) if report else {}
        data["warnings"] = list(data.get("warnings", [])) + info["warnings"]
        data["weapon_overlay"] = info
        preview = Image.fromarray(out)
        if info["anchor"] is not None:
            draw = ImageDraw.Draw(preview)
            x, y = info["anchor"]
            draw.ellipse((x - 8, y - 8, x + 8, y + 8), outline=(255, 0, 0), width=3)
        preview = preview.resize((preview.width // 2, preview.height // 2), Image.NEAREST)
        return (to_tensor(out), to_tensor(np.asarray(preview)), json.dumps(data, ensure_ascii=False))


class SpriteForgeHiResFinish:
    """Scale the aligned 1024 keyframe to the guide height (sword ignored) and reduce it to R x R with binary alpha."""

    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {"image": ("IMAGE",), "pose": ("SF_POSE",),
                             "resolution": ("INT", {"default": 640, "min": RESOLUTIONS[0], "max": RESOLUTIONS[-1],
                                                    "step": 64, "tooltip": "결과 한 변 (화소)"})},
                "optional": {"weapon": ("SF_WEAPON",), "report": ("STRING", {"forceInput": True})}}

    RETURN_TYPES = ("SF_KEYFRAME", "IMAGE", "STRING")
    RETURN_NAMES = ("keyframe", "preview", "report")
    FUNCTION = "run"
    CATEGORY = KEY_CATEGORY

    def run(self, image, pose, resolution, weapon=None, report=None):
        key, info = finish_hires(_single(image), pose, _settings(pose), resolution, weapon)
        data = json.loads(report) if report else {}
        data["warnings"] = list(data.get("warnings", [])) + info["warnings"]
        data["hires"] = info
        return (key, to_tensor(on_white(key)), json.dumps(data, ensure_ascii=False))


NODE_CLASS_MAPPINGS = {
    "SpriteForgeTurnaround": SpriteForgeTurnaround,
    "SpriteForgeReferenceCanvas": SpriteForgeReferenceCanvas,
    "SpriteForgePoseGuide": SpriteForgePoseGuide,
    "SpriteForgePoseEditor": SpriteForgePoseEditor,
    "SpriteForgeWeapon": SpriteForgeWeapon,
    "SpriteForgeReferences": SpriteForgeReferences,
    "SpriteForgeWeaponOverlay": SpriteForgeWeaponOverlay,
    "SpriteForgeHiResFinish": SpriteForgeHiResFinish,
    "SpriteForgeKeyFit": SpriteForgeKeyFit,
    "SpriteForgeKeyFinish": SpriteForgeKeyFinish,
    "SpriteForgeKeySave": SpriteForgeKeySave,
    "SpriteForgeKeyframe": SpriteForgeKeyframe,
    "SpriteForgePrepare": SpriteForgePrepare,
    "SpriteForgeMotion": SpriteForgeMotion,
    "SpriteForgeSample": SpriteForgeSample,
    "SpriteForgeClean": SpriteForgeClean,
    "SpriteForgeDownscaled": SpriteForgeDownscaled,
    "SpriteForgeExport": SpriteForgeExport,
}
NODE_DISPLAY_NAME_MAPPINGS = {
    "SpriteForgeTurnaround": "SpriteForge · 4면도",
    "SpriteForgeReferenceCanvas": "SpriteForge · 팔레트 기준",
    "SpriteForgePoseGuide": "SpriteForge · 포즈 가이드",
    "SpriteForgePoseEditor": "SpriteForge · 포즈 편집",
    "SpriteForgeWeapon": "SpriteForge · 무기",
    "SpriteForgeReferences": "SpriteForge · 참고 그림 합치기",
    "SpriteForgeWeaponOverlay": "SpriteForge · 무기 붙이기",
    "SpriteForgeHiResFinish": "SpriteForge · 고해상도 마무리",
    "SpriteForgeKeyFit": "SpriteForge · 키프레임 맞춤",
    "SpriteForgeKeyFinish": "SpriteForge · 키프레임 마무리",
    "SpriteForgeKeySave": "SpriteForge · 키프레임 저장",
    "SpriteForgeKeyframe": "SpriteForge · 키프레임",
    "SpriteForgePrepare": "SpriteForge · 준비",
    "SpriteForgeMotion": "SpriteForge · 동작 설정",
    "SpriteForgeSample": "SpriteForge · 프레임 고르기",
    "SpriteForgeClean": "SpriteForge · 도트 정리",
    "SpriteForgeDownscaled": "SpriteForge · 축소 정리",
    "SpriteForgeExport": "SpriteForge · 내보내기",
}
