from build_workflow import build_api
from spriteforge.prompts import DEFAULT_STYLE, compose_positive


def test_compose_positive_appends_style():
    assert compose_positive(" punch ", "pixel art, static camera") == "punch, pixel art, static camera"


def test_compose_positive_without_style():
    assert compose_positive("punch", "  ") == "punch"


def test_workflow_exposes_editable_style():
    assert build_api(["a.png", "b.png"], name="x", motion="m", smoke=True)["11"]["inputs"]["style"] == DEFAULT_STYLE
    assert build_api(["a.png", "b.png"], name="x", motion="m", smoke=True, style="s")["11"]["inputs"]["style"] == "s"
