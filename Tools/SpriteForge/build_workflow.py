"""Build SpriteForge ComfyUI prompts (API format). Standard library only.

python Tools/SpriteForge/build_workflow.py   -> writes workflows/sprite_forge_wan22_flf.api.json
"""
import json
from pathlib import Path
import sys

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from spriteforge.prompts import DEFAULT_STYLE  # noqa: E402  (standard library only)

SEGMENTS = 4
# Output slots of SpriteForgePrepare / SpriteForgeMotion (see nodes.py RETURN_NAMES).
PREP_SPEC, PREP_W, PREP_H, PREP_PALETTE, PREP_REPORT = 0, 1, 2, 3 + 2 * SEGMENTS, 4 + 2 * SEGMENTS
MOTION_POS, MOTION_NEG, MOTION_LEN, MOTION_SETTINGS = 0, 1, 2, 3 + SEGMENTS
CLEAN_IMAGE = 3  # SpriteForgeClean: frames on the chroma background, for a downscale node
EXPORT_ID = "32"
DOWNSCALE_MAX = 1024


def prep_seg(i: int, end: bool) -> int:
    """Prepare output index of seg{i}_start / seg{i}_end (i is 1-based)."""
    return 3 + 2 * (i - 1) + (1 if end else 0)


def node(class_type: str, title: str, **inputs) -> dict:
    return {"class_type": class_type, "inputs": inputs, "_meta": {"title": title}}


def build_api(keyframes: list[str], *, name: str, motion: str, loop: bool = False, frames: int = 8,
              seed: int = 7, segment_frames: int = 33, input_cell: int = 1, grid: int = 0, fps: int = 12,
              open_in_aseprite: bool = True, smoke: bool = False, shift: float = 5.0,
              lora_strength: float = 1.0, style: str = DEFAULT_STYLE, downscale: int = 0) -> dict:
    """downscale: 0 keeps the cleaned frames; otherwise the long side of the sprite after 🔧 Pixelize."""
    if not 2 <= len(keyframes) <= 5:
        raise ValueError("2..5 keyframe file names")
    if downscale and not (0 < downscale <= DOWNSCALE_MAX and downscale % 8 == 0):
        raise ValueError(f"downscale must be 0 or a multiple of 8 up to {DOWNSCALE_MAX}")
    api = {}
    for i, image in enumerate(keyframes, 1):
        api[str(i)] = node("SpriteForgeKeyframe", f"키프레임 {i}", image=image)
    api["10"] = node("SpriteForgePrepare", "준비", input_cell=input_cell, grid=grid, loop=loop, max_colors=64,
                     **{f"keyframe_{i}": [str(i), 0] for i in range(1, len(keyframes) + 1)})
    api["11"] = node("SpriteForgeMotion", "동작 설정", motion=motion, style=style, seed=seed,
                     segment_frames=segment_frames)
    segments = {}
    for i in range(1, SEGMENTS + 1):
        if smoke:
            sid = str(20 + i)
            api[sid] = node("RepeatImageBatch", f"구간 {i} (시험용 반복)", image=["10", prep_seg(i, False)],
                            amount=segment_frames)
            segments[f"segment_{i}"] = [sid, 0]
        else:
            segments[f"segment_{i}"] = _wan_segment(api, i)
    if not smoke:
        _wan_loaders(api, shift, lora_strength)
    api["30"] = node("SpriteForgeSample", "프레임 고르기", spec=["10", PREP_SPEC], frames=frames,
                     use_source_keyframes=True, **segments)
    api["31"] = node("SpriteForgeClean", "도트 정리", spec=["10", PREP_SPEC], picked=["30", 0],
                     picks=["30", 2], despeckle=0.035)
    final = ["31", 0]
    if downscale:
        api["37"] = node("PixelOEPixelize+", "다운스케일 (Pixelize)", image=["31", CLEAN_IMAGE],
                         downscale_mode="contrast", target_size=downscale, patch_size=16, thickness=1,
                         color_matching=True, upscale=False)
        api["38"] = node("SpriteForgeDownscaled", "축소 정리", spec=["10", PREP_SPEC], image=["37", 0], tidy=True)
        api["39"] = node("PreviewImage", "축소 결과 ×4", images=["38", 1])
        final = ["38", 0]
    api[EXPORT_ID] = node("SpriteForgeExport", "내보내기", spec=["10", PREP_SPEC], frames=final,
                          picked=["30", 0], stitched=["30", 1], picks=["30", 2], diagnostics=["31", 2],
                          motion_settings=["11", MOTION_SETTINGS], name=name, fps=fps,
                          open_in_aseprite=open_in_aseprite, aseprite_path="")
    api["33"] = node("PreviewImage", "팔레트", images=["10", PREP_PALETTE])
    api["34"] = node("PreviewImage", "정리 결과 ×4", images=["31", 1])
    api["35"] = node("PreviewAny", "준비 report (경고 확인)", source=["10", PREP_REPORT])
    api["36"] = node("PreviewImage", "고른 프레임 (정리 전, 원본 해상도)", images=["30", 0])
    return api


def load_models() -> dict:
    """role -> file name, from models.json."""
    return {m["role"]: m["name"] for m in json.loads((HERE / "models.json").read_text(encoding="utf-8"))}


def _wan_loaders(api: dict, shift: float = 5.0, lora_strength: float = 1.0) -> None:
    """Wan 2.2 I2V A14B GGUF high/low models with the 4-step lightx2v LoRA (official template values)."""
    m = load_models()
    api["40"] = node("UnetLoaderGGUF", "Wan 고노이즈 (GGUF)", unet_name=m["unet_high"])
    api["41"] = node("UnetLoaderGGUF", "Wan 저노이즈 (GGUF)", unet_name=m["unet_low"])
    api["42"] = node("LoraLoaderModelOnly", "4단계 LoRA 고노이즈", model=["40", 0], lora_name=m["lora_high"],
                     strength_model=lora_strength)
    api["43"] = node("LoraLoaderModelOnly", "4단계 LoRA 저노이즈", model=["41", 0], lora_name=m["lora_low"],
                     strength_model=lora_strength)
    api["44"] = node("ModelSamplingSD3", "shift 고노이즈", model=["42", 0], shift=shift)
    api["45"] = node("ModelSamplingSD3", "shift 저노이즈", model=["43", 0], shift=shift)
    api["46"] = node("CLIPLoader", "텍스트 인코더", clip_name=m["clip"], type="wan", device="default")
    api["47"] = node("VAELoader", "VAE", vae_name=m["vae"])
    api["48"] = node("CLIPTextEncode", "프롬프트 (긍정)", text=["11", MOTION_POS], clip=["46", 0])
    api["49"] = node("CLIPTextEncode", "프롬프트 (부정)", text=["11", MOTION_NEG], clip=["46", 0])


def _wan_segment(api: dict, i: int) -> list:
    """First/last-frame video for segment i (1-based): conditioning -> high -> low -> decode."""
    b = 50 + 10 * (i - 1)
    flf, high, low, dec = str(b), str(b + 1), str(b + 2), str(b + 3)
    seed = ["11", 3 + (i - 1)]
    api[flf] = node("WanFirstLastFrameToVideo", f"구간 {i} 첫·끝 프레임", positive=["48", 0], negative=["49", 0],
                    vae=["47", 0], width=["10", PREP_W], height=["10", PREP_H], length=["11", MOTION_LEN],
                    batch_size=1, start_image=["10", prep_seg(i, False)], end_image=["10", prep_seg(i, True)])
    common = dict(steps=4, cfg=1.0, sampler_name="euler", scheduler="simple", noise_seed=seed,
                  positive=[flf, 0], negative=[flf, 1])
    api[high] = node("KSamplerAdvanced", f"구간 {i} 고노이즈", model=["44", 0], add_noise="enable",
                     latent_image=[flf, 2], start_at_step=0, end_at_step=2, return_with_leftover_noise="enable",
                     **common)
    api[low] = node("KSamplerAdvanced", f"구간 {i} 저노이즈", model=["45", 0], add_noise="disable",
                    latent_image=[high, 0], start_at_step=2, end_at_step=10000,
                    return_with_leftover_noise="disable", **common)
    api[dec] = node("VAEDecode", f"구간 {i} 디코드", samples=[low, 0], vae=["47", 0])
    return [dec, 0]


def main() -> None:
    api = build_api(["keyframe_start.png", "keyframe_end.png"], name="sprite",
                    motion="the character throws a quick straight punch forward", downscale=64)
    out = HERE / "workflows" / "sprite_forge_wan22_flf.api.json"
    out.parent.mkdir(exist_ok=True)
    out.write_text(json.dumps(api, ensure_ascii=False, indent=2), encoding="utf-8")
    print(out)


if __name__ == "__main__":
    main()
