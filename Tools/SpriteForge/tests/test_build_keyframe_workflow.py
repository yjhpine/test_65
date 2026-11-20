import hashlib
import json
from pathlib import Path

import pytest

from build_keyframe_workflow import KEY_SAVE_ID, QWEN_MODELS, api_to_ui, build_keyframe_api, build_pose_keyframe_api

HERE = Path(__file__).resolve().parent.parent


def by_type(api, t):
    return [(k, n) for k, n in api.items() if n["class_type"] == t]


def one(api, t):
    found = by_type(api, t)
    assert len(found) == 1, t
    return found[0]


def test_reference_pictures_are_right_view_front_view_and_pose_guide():
    api = build_keyframe_api("sf_hoodie_turnaround.png", "punch", character="hoodie")
    turn, _ = one(api, "SpriteForgeTurnaround")
    guide, _ = one(api, "SpriteForgePoseGuide")
    encs = by_type(api, "TextEncodeQwenImageEditPlus")
    pos = next(n for _, n in encs if n["inputs"]["prompt"] == [guide, 2])
    assert pos["inputs"]["image1"] == [turn, 0]
    assert pos["inputs"]["image2"] == [turn, 1]
    assert pos["inputs"]["image3"] == [guide, 0]
    assert api[guide]["inputs"]["pose"] == "punch"


def test_qwen_models_and_sampling_values():
    api = build_keyframe_api("t.png", "stand", character="hoodie", seed=11, steps=4, cfg=1.0, shift=3.1)
    assert one(api, "UnetLoaderGGUF")[1]["inputs"]["unet_name"] == QWEN_MODELS["qwen_unet"]
    lora = one(api, "LoraLoaderModelOnly")[1]["inputs"]
    assert (lora["lora_name"], lora["strength_model"]) == (QWEN_MODELS["qwen_lora"], 1.0)
    clip = one(api, "CLIPLoader")[1]["inputs"]
    assert (clip["clip_name"], clip["type"]) == (QWEN_MODELS["qwen_clip"], "qwen_image")
    assert one(api, "ModelSamplingAuraFlow")[1]["inputs"]["shift"] == 3.1
    assert one(api, "CFGNorm")[1]["inputs"]["strength"] == 1.0
    assert all(n["inputs"]["reference_latents_method"] == "index_timestep_zero"
               for _, n in by_type(api, "FluxKontextMultiReferenceLatentMethod"))
    lat = one(api, "EmptySD3LatentImage")[1]["inputs"]
    assert (lat["width"], lat["height"], lat["batch_size"]) == (1024, 1024, 1)
    ks = one(api, "KSampler")[1]["inputs"]
    assert (api[ks["seed"][0]]["inputs"]["value"], ks["steps"], ks["cfg"], ks["sampler_name"], ks["scheduler"]) == (
        11, 4, 1.0, "euler", "simple")


def test_fit_then_pixelize_then_finish_with_the_turnaround_palette_then_save():
    api = build_keyframe_api("t.png", "stand", character="hoodie", seed=5, folder="SpriteForge/x/keyframes",
                             publish=False)
    fit, _ = one(api, "SpriteForgeKeyFit")
    finish, fin = one(api, "SpriteForgeKeyFinish")
    ref, _ = one(api, "SpriteForgeReferenceCanvas")
    pix = {n["inputs"]["image"][0]: k for k, n in by_type(api, "PixelOEPixelize+")}
    assert fin["inputs"]["image"] == [pix[fit], 0]
    assert fin["inputs"]["palette_source"] == [pix[ref], 0]
    guide, _ = one(api, "SpriteForgePoseGuide")
    assert fin["inputs"]["pose"] == [guide, 1]                 # grounded poses get their soles snapped
    assert fin["inputs"]["outline"] is True
    for k in pix.values():
        p = api[k]["inputs"]
        assert (p["target_size"], p["patch_size"], p["upscale"]) == (64, 16, False)
    save = api[KEY_SAVE_ID]
    assert save["class_type"] == "SpriteForgeKeySave"
    assert save["inputs"]["keyframe"] == [finish, 0]
    assert (save["inputs"]["folder"], save["inputs"]["publish"]) == ("SpriteForge/x/keyframes", False)


def test_sampler_and_save_share_one_seed_node():
    api = build_keyframe_api("t.png", "stand", character="hoodie", seed=9)
    seed_id, seed_node = one(api, "PrimitiveInt")
    assert seed_node["inputs"]["value"] == 9
    assert one(api, "KSampler")[1]["inputs"]["seed"] == [seed_id, 0]
    assert api[KEY_SAVE_ID]["inputs"]["seed"] == [seed_id, 0]


@pytest.mark.parametrize("kw", [dict(character="a b"), dict(folder="../out"), dict(steps=0)])
def test_bad_values_are_rejected(kw):
    args = dict(character="hoodie")
    args.update(kw)
    with pytest.raises(ValueError):
        build_keyframe_api("t.png", "stand", **args)


def test_models_json_lists_the_four_qwen_files_with_sizes():
    models = {m["role"]: m for m in json.loads((HERE / "models.json").read_text(encoding="utf-8"))}
    assert models["qwen_unet"]["bytes"] == 12842830432
    assert models["qwen_clip"]["bytes"] == 9384670680
    assert models["qwen_vae"]["bytes"] == 253806246
    assert models["qwen_lora"]["bytes"] == 849608296
    assert {r: m["name"] for r, m in models.items() if r.startswith("qwen_")} == QWEN_MODELS


INFO = {
    "A": {"input": {"required": {"img": ["IMAGE"], "seed": ["INT", {"default": 0, "control_after_generate": True}],
                                 "name": ["STRING", {"default": "x"}]}},
          "input_order": {"required": ["img", "seed", "name"]}, "output": ["IMAGE", "STRING"],
          "output_name": ["image", "text"]},
    "B": {"input": {"required": {"image": [["a.png"], {"image_upload": True}]}}, "input_order": {"required": ["image"]},
          "output": ["IMAGE"], "output_name": ["IMAGE"]},
}


def test_api_to_ui_matches_the_frontend_for_force_inputs_and_seed_widgets():
    info = {"C": {"input": {"required": {"report": ["STRING", {"forceInput": True}], "seed": ["INT", {"default": 7}],
                                         "name": ["STRING", {"default": "x"}]}},
                  "input_order": {"required": ["report", "seed", "name"]}, "output": ["STRING"], "output_name": ["s"]},
            **INFO}
    api = {"1": {"class_type": "A", "inputs": {"seed": 1, "name": "q"}},
           "2": {"class_type": "C", "inputs": {"report": ["1", 1], "seed": 7, "name": "n"}}}
    ui = api_to_ui(api, info)
    node = next(n for n in ui["nodes"] if n["id"] == 2)
    assert node["widgets_values"] == [7, "fixed", "n"]
    report = next(i for i in node["inputs"] if i["name"] == "report")
    assert "widget" not in report and report["link"] == 1


def test_api_to_ui_turns_links_into_links_and_values_into_widgets():
    api = {"1": {"class_type": "B", "_meta": {"title": "load"}, "inputs": {"image": "a.png"}},
           "2": {"class_type": "A", "_meta": {"title": "a"}, "inputs": {"img": ["1", 0], "seed": 9, "name": "n"}}}
    ui = api_to_ui(api, INFO)
    nodes = {n["id"]: n for n in ui["nodes"]}
    assert nodes[1]["widgets_values"] == ["a.png", "image"]
    assert nodes[2]["widgets_values"] == [9, "fixed", "n"]
    assert ui["links"] == [[1, 1, 0, 2, 0, "IMAGE"]]
    assert nodes[2]["inputs"][0]["link"] == 1 and nodes[1]["outputs"][0]["links"] == [1]


OLD_API_SHA = "8a1369b710c6ae4a49fc80c9688fcb0f47affebf99b83cd0a0f6f58557f38dd7"  # 바꾸기 전 코드로 잰 값


def test_old_builder_output_is_unchanged():
    api = build_keyframe_api("sf_hoodie_turnaround.png", "punch", character="hoodie", seed=11)
    assert hashlib.sha256(json.dumps(api, sort_keys=True, ensure_ascii=False).encode()).hexdigest() == OLD_API_SHA


def test_pose_workflow_feeds_qwen_from_the_reference_node():
    api = build_pose_keyframe_api("t.png", character="hoodie")
    refs, _ = one(api, "SpriteForgeReferences")
    pos = next(n for _, n in by_type(api, "TextEncodeQwenImageEditPlus") if n["inputs"]["prompt"] == [refs, 3])
    assert [pos["inputs"][f"image{i}"] for i in (1, 2, 3)] == [[refs, 0], [refs, 1], [refs, 2]]
    assert not by_type(api, "SpriteForgeWeapon") and "weapon_ref" not in api[refs]["inputs"]


def test_fit_then_hires_then_save_with_the_report_chain():
    api = build_pose_keyframe_api("t.png", character="hoodie", resolution=576)
    fit, _ = one(api, "SpriteForgeKeyFit"); fin, f = one(api, "SpriteForgeHiResFinish")
    assert f["inputs"]["image"] == [fit, 0] and f["inputs"]["report"] == [fit, 1] and f["inputs"]["resolution"] == 576
    save = api[KEY_SAVE_ID]["inputs"]
    assert save["keyframe"] == [fin, 0] and save["report"] == [fin, 2]
    assert not by_type(api, "PixelOEPixelize+")


def test_weapon_and_overlay_are_wired_in_order():
    api = build_pose_keyframe_api("t.png", character="hoodie", weapon="w.png", weapon_overlay=True)
    wpn, _ = one(api, "SpriteForgeWeapon"); ov, o = one(api, "SpriteForgeWeaponOverlay")
    fit, _ = one(api, "SpriteForgeKeyFit"); fin, f = one(api, "SpriteForgeHiResFinish"); refs, r = one(api, "SpriteForgeReferences")
    assert r["inputs"]["weapon_ref"] == [wpn, 0] and o["inputs"]["image"] == [fit, 0] and o["inputs"]["weapon"] == [wpn, 1]
    assert f["inputs"]["image"] == [ov, 0] and f["inputs"]["report"] == [ov, 2] and f["inputs"]["weapon"] == [wpn, 1]


def test_pose_editor_gets_the_preset_and_seed_is_shared():
    api = build_pose_keyframe_api("t.png", character="hoodie", pose_name="g_combo2", seed=5)
    ed, e = one(api, "SpriteForgePoseEditor")
    assert e["inputs"]["name"] == "g_combo2" and json.loads(e["inputs"]["pose_json"])["sword"] is not None
    sampler = one(api, "KSampler")[1]["inputs"]["seed"]
    assert sampler == api[KEY_SAVE_ID]["inputs"]["seed"] and api[sampler[0]]["inputs"]["value"] == 5


@pytest.mark.parametrize("kw", [{"resolution": 600}, {"weapon_overlay": True}, {"pose_name": "punch"}])
def test_bad_pose_workflow_values_are_rejected(kw):
    with pytest.raises(ValueError):
        build_pose_keyframe_api("t.png", character="hoodie", **kw)
