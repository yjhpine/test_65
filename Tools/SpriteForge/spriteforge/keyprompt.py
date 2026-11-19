"""Prompt for generating one keyframe with Qwen-Image-Edit (standard library only)."""

DEFAULT_KEY_STYLE = ("2D game character art, side view facing right, full body, flat cel shading, clean dark outline, "
                     "plain solid bright green background (#00ff00), no shadow on the ground, no floor, no text")


def compose_key_prompt(pose_text: str, style: str = DEFAULT_KEY_STYLE) -> str:
    pose_text, style = pose_text.strip().rstrip("."), style.strip().rstrip(".")
    text = ("Picture 1 shows a character from the side and picture 2 shows the same character from the front. "
            "Draw this same character alone in the exact pose of the stick figure in picture 3, "
            f"matching its position and size: {pose_text}. "
            "Keep the face, hair, eye colour, clothes, socks, shoes and body proportions exactly as in picture 1 "
            "and picture 2.")
    return f"{text} {style}." if style else text
