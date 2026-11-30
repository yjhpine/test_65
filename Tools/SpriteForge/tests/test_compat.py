import sys

import pytest

from spriteforge.compat import alias_pixeloe


def _is_pixeloe(name):
    return name == "pixeloe" or name.startswith("pixeloe.")


@pytest.fixture
def isolated_pixeloe(tmp_path, monkeypatch):
    """Hide any real pixeloe; tests put a fake package in tmp_path."""
    saved = {k: v for k, v in sys.modules.items() if _is_pixeloe(k)}
    for k in saved:
        del sys.modules[k]
    monkeypatch.syspath_prepend(str(tmp_path))
    yield tmp_path
    for k in [k for k in sys.modules if _is_pixeloe(k)]:
        del sys.modules[k]
    sys.modules.update(saved)


def write(root, rel, text=""):
    p = root / rel
    p.parent.mkdir(parents=True, exist_ok=True)
    p.write_text(text, encoding="utf-8")


def test_old_pixelize_name_points_at_legacy_module(isolated_pixeloe):
    write(isolated_pixeloe, "pixeloe/__init__.py")
    write(isolated_pixeloe, "pixeloe/legacy/__init__.py")
    write(isolated_pixeloe, "pixeloe/legacy/pixelize.py", "def pixelize(img, **kw):\n    return 'legacy'\n")
    assert alias_pixeloe() is True
    from pixeloe.pixelize import pixelize
    assert pixelize(None) == "legacy"


def test_existing_pixelize_module_is_left_alone(isolated_pixeloe):
    write(isolated_pixeloe, "pixeloe/__init__.py")
    write(isolated_pixeloe, "pixeloe/pixelize.py", "def pixelize(img, **kw):\n    return 'old'\n")
    write(isolated_pixeloe, "pixeloe/legacy/__init__.py")
    write(isolated_pixeloe, "pixeloe/legacy/pixelize.py", "def pixelize(img, **kw):\n    return 'legacy'\n")
    assert alias_pixeloe() is False
    from pixeloe.pixelize import pixelize
    assert pixelize(None) == "old"


def test_no_pixeloe_installed(isolated_pixeloe, monkeypatch):
    monkeypatch.setitem(sys.modules, "pixeloe", None)   # import of pixeloe now fails
    assert alias_pixeloe() is False
