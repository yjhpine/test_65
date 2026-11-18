"""Prompt text shared by the ComfyUI Motion node and build_workflow.py (standard library only)."""

DEFAULT_STYLE = ("2D pixel art game sprite, side view, the character stays in place, static camera, "
                 "fixed framing, flat solid background, no camera movement, no zoom")
NEGATIVE = ("camera movement, zoom, pan, blurry, smeared, motion blur, extra limbs, deformed, morphing, "
            "background objects, scenery, text, watermark, gradient background, shadow")


def compose_positive(motion: str, style: str) -> str:
    motion, style = motion.strip(), style.strip()
    return f"{motion}, {style}" if style else motion
