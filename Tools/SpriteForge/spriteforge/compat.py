"""Keep the downscale node SpriteForge wires in working with the pixeloe that is installed.

comfyui_essentials' 🔧 Pixelize node does `from pixeloe.pixelize import pixelize`. pixeloe 0.1.x moved that
function to `pixeloe.legacy.pixelize`, so the node fails with ModuleNotFoundError. Registering the old module
name for the legacy module makes the node run unchanged; nothing is written to either package.
"""
import importlib
import sys


def alias_pixeloe() -> bool:
    """Return True when the old `pixeloe.pixelize` name had to be pointed at `pixeloe.legacy.pixelize`."""
    try:
        importlib.import_module("pixeloe.pixelize")
        return False
    except ImportError:
        pass
    try:
        legacy = importlib.import_module("pixeloe.legacy.pixelize")
    except ImportError:
        return False
    sys.modules["pixeloe.pixelize"] = legacy
    setattr(sys.modules["pixeloe"], "pixelize", legacy)
    return True
