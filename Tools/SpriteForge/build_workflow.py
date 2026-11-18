"""Build SpriteForge ComfyUI prompts (API format). Standard library only.

python Tools/SpriteForge/build_workflow.py   -> writes workflows/sprite_forge_wan22_flf.api.json
"""
import json
from pathlib import Path

HERE = Path(__file__).resolve().parent
SEGMENTS = 4
# Output slots of SpriteForgePrepare / SpriteForgeMotion (see nodes.py RETURN_NAMES).
PREP_SPEC, PREP_W, PREP_H, PREP_PALETTE = 0, 1, 2, 3 + 2 * SEGMENTS
MOTION_POS, MOTION_NEG, MOTION_LEN, MOTION_SETTINGS = 0, 1, 2, 3 + SEGMENTS
EXPORT_ID = "32"


def prep_seg(i: int, end: bool) -> int:
    """Prepare output index of seg{i}_start / seg{i}_end (i is 1-based)."""
    return 3 + 2 * (i - 1) + (1 if end else 0)


def node(class_type: str, title: str, **inputs) -> dict:
    return {"class_type": class_type, "inputs": inputs, "_meta": {"title": title}}


def build_api(keyframes: list[str], *, name: str, motion: str, loop: bool = False, frames: int = 8,
              seed: int = 7, segment_frames: int = 33, input_cell: int = 1, grid: int = 0, fps: int = 12,
              open_in_aseprite: bool = True, smoke: bool = False) -> dict:
    if not 2 <= len(keyframes) <= 5:
        raise ValueError("2..5 keyframe file names")
    api = {}
    for i, image in enumerate(keyframes, 1):
        api[str(i)] = node("SpriteForgeKeyframe", f"키프레임 {i}", image=image)
    api["10"] = node("SpriteForgePrepare", "준비", input_cell=input_cell, grid=grid, loop=loop, max_colors=64,
                     **{f"keyframe_{i}": [str(i), 0] for i in range(1, len(keyframes) + 1)})
    api["11"] = node("SpriteForgeMotion", "동작 설정", motion=motion, seed=seed, segment_frames=segment_frames)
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
        _wan_loaders(api)
    api["30"] = node("SpriteForgeSample", "프레임 고르기", spec=["10", PREP_SPEC], frames=frames,
                     use_source_keyframes=True, **segments)
    api["31"] = node("SpriteForgeClean", "도트 정리", spec=["10", PREP_SPEC], picked=["30", 0],
                     picks=["30", 2], despeckle=0.035)
    api[EXPORT_ID] = node("SpriteForgeExport", "내보내기", spec=["10", PREP_SPEC], frames=["31", 0],
                          picked=["30", 0], stitched=["30", 1], picks=["30", 2], diagnostics=["31", 2],
                          motion_settings=["11", MOTION_SETTINGS], name=name, fps=fps,
                          open_in_aseprite=open_in_aseprite, aseprite_path="")
    api["33"] = node("PreviewImage", "팔레트", images=["10", PREP_PALETTE])
    api["34"] = node("PreviewImage", "정리 결과 ×4", images=["31", 1])
    return api


def _wan_loaders(api: dict) -> None:
    raise NotImplementedError("Model graph is added in Task 9")


def _wan_segment(api: dict, i: int) -> list:
    raise NotImplementedError("Model graph is added in Task 9")


def main() -> None:
    api = build_api(["keyframe_start.png", "keyframe_end.png"], name="sprite",
                    motion="the character throws a quick straight punch forward")
    out = HERE / "workflows" / "sprite_forge_wan22_flf.api.json"
    out.parent.mkdir(exist_ok=True)
    out.write_text(json.dumps(api, ensure_ascii=False, indent=2), encoding="utf-8")
    print(out)


if __name__ == "__main__":
    main()
