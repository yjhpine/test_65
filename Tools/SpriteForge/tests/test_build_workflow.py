import pytest

from build_workflow import build_api


def previews(api):
    return {(n["class_type"], tuple(next(iter(n["inputs"].values()))))
            for n in api.values() if n["class_type"] in ("PreviewAny", "PreviewImage")}


def test_report_and_high_res_previews_are_wired():
    api = build_api(["a.png", "b.png"], name="x", motion="m", smoke=True)
    found = previews(api)
    assert ("PreviewAny", ("10", 12)) in found      # Prepare report: warnings visible before generation ends
    assert ("PreviewImage", ("30", 0)) in found     # Sample picked: high-res frames before cleanup


def test_downscale_off_keeps_clean_frames_going_to_export():
    api = build_api(["a.png", "b.png"], name="x", motion="m", smoke=True)
    assert api["32"]["inputs"]["frames"] == ["31", 0]
    assert not any(n["class_type"] == "PixelOEPixelize+" for n in api.values())


def test_downscale_inserts_pixelize_then_palette_tidy_before_export():
    api = build_api(["a.png", "b.png"], name="x", motion="m", smoke=True, downscale=64)
    pix = next(k for k, n in api.items() if n["class_type"] == "PixelOEPixelize+")
    tidy = next(k for k, n in api.items() if n["class_type"] == "SpriteForgeDownscaled")
    p = api[pix]["inputs"]
    assert p["image"] == ["31", 3]                      # Clean's frames on the chroma background
    assert (p["target_size"], p["upscale"], p["downscale_mode"]) == (64, False, "contrast")
    assert api[tidy]["inputs"]["image"] == [pix, 0] and api[tidy]["inputs"]["spec"] == ["10", 0]
    assert api["32"]["inputs"]["frames"] == [tidy, 0]
    assert ("PreviewImage", (tidy, 1)) in previews(api)


@pytest.mark.parametrize("bad", [-8, 12, 2048])
def test_downscale_rejects_sizes_the_node_cannot_take(bad):
    with pytest.raises(ValueError):
        build_api(["a.png", "b.png"], name="x", motion="m", smoke=True, downscale=bad)
