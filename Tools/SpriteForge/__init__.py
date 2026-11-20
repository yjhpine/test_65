"""SpriteForge ComfyUI custom nodes (linked into custom_nodes by install.ps1).

Outside ComfyUI (pytest, cli.py) this package exposes no nodes, so importing it
never requires torch or folder_paths. WEB_DIRECTORY holds the pose editor's frontend
(served at /extensions/ComfyUI-SpriteForge/).
"""
WEB_DIRECTORY = "./web"

try:
    import folder_paths  # noqa: F401  (exists only inside ComfyUI)
except ImportError:
    NODE_CLASS_MAPPINGS, NODE_DISPLAY_NAME_MAPPINGS = {}, {}
else:
    from .nodes import NODE_CLASS_MAPPINGS, NODE_DISPLAY_NAME_MAPPINGS

__all__ = ["NODE_CLASS_MAPPINGS", "NODE_DISPLAY_NAME_MAPPINGS", "WEB_DIRECTORY"]
