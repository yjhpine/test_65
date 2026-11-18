from build_workflow import build_api


def previews(api):
    return {(n["class_type"], tuple(next(iter(n["inputs"].values()))))
            for n in api.values() if n["class_type"] in ("PreviewAny", "PreviewImage")}


def test_report_and_high_res_previews_are_wired():
    api = build_api(["a.png", "b.png"], name="x", motion="m", smoke=True)
    found = previews(api)
    assert ("PreviewAny", ("10", 12)) in found      # Prepare report: warnings visible before generation ends
    assert ("PreviewImage", ("30", 0)) in found     # Sample picked: high-res frames before cleanup
