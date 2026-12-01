"""Pictures for looking at a whole character at once: keyframe sheet, project-vs-new comparison, GIFs."""
from pathlib import Path
import re

from PIL import Image, ImageDraw

BACK = (200, 200, 205, 255)
PAGE = (245, 245, 245)
INK = (30, 30, 30)


def natural(paths) -> list:
    return sorted(paths, key=lambda p: [int(t) if t.isdigit() else t for t in re.split(r"(\d+)", Path(p).name)])


def _tile(path: Path, scale: int) -> Image.Image:
    im = Image.open(path).convert("RGBA")
    bg = Image.new("RGBA", im.size, BACK)
    bg.alpha_composite(im)
    return bg.convert("RGB").resize((im.width * scale, im.height * scale), Image.NEAREST)


def keyframe_sheet(items, scale: int = 4, columns: int = 7, size: int = 64) -> Image.Image:
    """items: [(label, png path)]. One labelled tile per keyframe."""
    t = size * scale
    rows = max(1, -(-len(items) // columns))
    img = Image.new("RGB", (columns * (t + 8) + 8, rows * (t + 24) + 8), PAGE)
    dr = ImageDraw.Draw(img)
    for i, (label, path) in enumerate(items):
        x, y = 8 + (i % columns) * (t + 8), 8 + (i // columns) * (t + 24)
        dr.text((x, y), str(label), fill=INK)
        img.paste(_tile(path, scale), (x, y + 16))
    return img


def compare(project_frames, new_frames, scale: int = 3, size: int = 64) -> Image.Image:
    """Project animation on the top row, the new one below, same scale."""
    t = size * scale
    n = max(len(project_frames), len(new_frames), 1)
    img = Image.new("RGB", (n * (t + 4) + 4 + 80, 2 * (t + 4) + 4), PAGE)
    dr = ImageDraw.Draw(img)
    for r, (label, frames) in enumerate((("project", project_frames), ("new", new_frames))):
        y = 4 + r * (t + 4)
        dr.text((6, y + t // 2), label, fill=INK)
        for i, p in enumerate(frames):
            img.paste(_tile(p, scale), (80 + 4 + i * (t + 4), y))
    return img


def write_gif(frames, path: Path, fps: int = 12, scale: int = 4) -> None:
    tiles = [_tile(p, scale) for p in frames]
    if not tiles:
        raise ValueError("no frames for the GIF")
    tiles[0].save(path, save_all=True, append_images=tiles[1:], duration=round(1000 / fps), loop=0,
                  optimize=False, disposal=1)
