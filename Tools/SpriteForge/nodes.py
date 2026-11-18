"""ComfyUI wrappers around the spriteforge core. Only this file touches torch/folder_paths."""
from datetime import datetime
import hashlib
import json
import os
from pathlib import Path
import uuid

import numpy as np
from PIL import Image, ImageOps
import torch

import folder_paths

from .spriteforge.aseprite import build_aseprite, find_aseprite, open_in_aseprite
from .spriteforge.clean import diagnose
from .spriteforge.export import make_output_dir, validate_name, write_outputs
from .spriteforge.pipeline import MAX_KEYFRAMES, clean_frames, pick_frames, prepare

CATEGORY = "SpriteForge"
POSITIVE_SUFFIX = (", 2D pixel art game sprite, side view, the character stays in place, static camera, "
                   "fixed framing, flat solid background, no camera movement, no zoom")
NEGATIVE = ("camera movement, zoom, pan, blurry, smeared, motion blur, extra limbs, deformed, morphing, "
            "background objects, scenery, text, watermark, gradient background, shadow")
SEGMENTS = MAX_KEYFRAMES - 1
MODEL_INPUTS = ("unet_name", "clip_name", "vae_name", "lora_name", "ckpt_name")


def to_u8(t: torch.Tensor) -> np.ndarray:
    return (t.clamp(0, 1) * 255).round().to(torch.uint8).cpu().numpy()


def to_tensor(a: np.ndarray) -> torch.Tensor:
    a = np.asarray(a, np.uint8)
    if a.ndim == 3:
        a = a[None]
    return torch.from_numpy(a.astype(np.float32) / 255)


def on_white(rgba: np.ndarray, scale: int = 1) -> np.ndarray:
    rgba = np.asarray(rgba, np.uint8)
    a = rgba[..., 3:4].astype(np.float32) / 255
    rgb = (rgba[..., :3] * a + 255 * (1 - a)).round().astype(np.uint8)
    return np.repeat(np.repeat(rgb, scale, axis=0), scale, axis=1)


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
            "seed": ("INT", {"default": 7, "min": 0, "max": 0xffffffffffffffff - SEGMENTS}),
            "segment_frames": ("INT", {"default": 33, "min": 5, "max": 129, "step": 4,
                                       "tooltip": "구간당 영상 프레임 수(4n+1, 16fps)"}),
        }}

    RETURN_TYPES = ("STRING", "STRING", "INT") + ("INT",) * SEGMENTS + ("STRING",)
    RETURN_NAMES = ("positive", "negative", "length") + tuple(f"seed_{i}" for i in range(1, SEGMENTS + 1)) + ("settings",)
    FUNCTION = "run"
    CATEGORY = CATEGORY

    def run(self, motion, seed, segment_frames):
        if (segment_frames - 1) % 4:
            raise ValueError("segment_frames must be 4n+1 (5, 9, ..., 33, ...)")
        positive = motion.strip() + POSITIVE_SUFFIX
        settings = {"motion": motion, "positive": positive, "negative": NEGATIVE,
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
        info = [{"index": p.index, "segment": p.segment, "keyframe": p.keyframe} for p in picks]
        return (to_tensor(np.stack(picked)), to_tensor(stitched), json.dumps(info))


class SpriteForgeClean:
    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {
            "spec": ("SF_SPEC",), "picked": ("IMAGE",), "picks": ("STRING", {"forceInput": True}),
            "despeckle": ("FLOAT", {"default": 0.035, "min": 0.0, "max": 0.2, "step": 0.005}),
        }}

    RETURN_TYPES = ("SF_FRAMES", "IMAGE", "STRING")
    RETURN_NAMES = ("frames", "preview", "diagnostics")
    FUNCTION = "run"
    CATEGORY = CATEGORY

    def run(self, spec, picked, picks, despeckle):
        frames = clean_frames(spec, list(to_u8(picked)), despeckle)
        slots = [i for i, p in enumerate(json.loads(picks)) if p["keyframe"] is not None]
        preview = np.stack([on_white(f, 4) for f in frames])
        return (frames, to_tensor(preview), json.dumps(diagnose(frames, slots)))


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
        out_dir = make_output_dir(Path(folder_paths.get_output_directory()), name)
        p = spec.plan
        models = sorted({str(v) for node in (prompt or {}).values()
                         for k, v in node.get("inputs", {}).items() if k in MODEL_INPUTS})
        try:
            import comfyui_version
            comfy_version = comfyui_version.__version__
        except ImportError:
            comfy_version = None
        manifest = {
            "version": 1, "name": name, "created": datetime.now().isoformat(timespec="seconds"),
            "comfyui_version": comfy_version, "keyframe_sha256": spec.keyframe_sha256,
            "settings": {"frame": [p.frame_w, p.frame_h], "grid": p.grid, "canvas": [p.canvas_w, p.canvas_h],
                         "input_cell": spec.input_cell, "loop": spec.loop, "max_colors_used": int(len(spec.palette)),
                         "frames": len(frames), "fps": fps},
            "motion": json.loads(motion_settings),
            "palette": ["%02x%02x%02x" % tuple(int(v) for v in c) for c in spec.palette],
            "background": "%02x%02x%02x" % spec.background,
            "picks": json.loads(picks), "diagnostics": json.loads(diagnostics), "warnings": spec.warnings,
            "models": models, "prompt": prompt,
        }
        written = write_outputs(out_dir, name, frames, list(to_u8(picked)), to_u8(stitched), manifest)
        sprite = build_aseprite(exe, written["frame_files"], out_dir / f"{name}.aseprite", fps, name,
                                spec.palette, spec.loop)
        if open_in_aseprite:
            open_in_aseprite(exe, sprite)
        preview_name = f"spriteforge_{uuid.uuid4().hex[:8]}.png"
        sheet = np.asarray(Image.open(written["sheet"]))
        Image.fromarray(on_white(sheet, 4)).save(Path(folder_paths.get_temp_directory()) / preview_name)
        return {"ui": {"images": [{"filename": preview_name, "subfolder": "", "type": "temp"}],
                       "text": [str(out_dir)]},
                "result": (str(out_dir),)}


NODE_CLASS_MAPPINGS = {
    "SpriteForgeKeyframe": SpriteForgeKeyframe,
    "SpriteForgePrepare": SpriteForgePrepare,
    "SpriteForgeMotion": SpriteForgeMotion,
    "SpriteForgeSample": SpriteForgeSample,
    "SpriteForgeClean": SpriteForgeClean,
    "SpriteForgeExport": SpriteForgeExport,
}
NODE_DISPLAY_NAME_MAPPINGS = {
    "SpriteForgeKeyframe": "SpriteForge · 키프레임",
    "SpriteForgePrepare": "SpriteForge · 준비",
    "SpriteForgeMotion": "SpriteForge · 동작 설정",
    "SpriteForgeSample": "SpriteForge · 프레임 고르기",
    "SpriteForgeClean": "SpriteForge · 도트 정리",
    "SpriteForgeExport": "SpriteForge · 내보내기",
}
