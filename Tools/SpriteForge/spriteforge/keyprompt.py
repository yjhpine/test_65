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


def compose_game_prompt(pose, settings, style: str = DEFAULT_KEY_STYLE, weapon: bool = False) -> str:
    """Prompt for a game-proportion pose: pictures are the character sheet, (weapon,) and the stick figure."""
    if weapon:
        parts = ["Picture 1 shows the character from the side (left) and the front (right). "
                 "Picture 2 shows her weapon."]
    else:
        parts = ["Picture 1 shows a character from the side and picture 2 shows the same character from the front."]
    parts.append("Draw this same character alone in the exact pose of the stick figure in picture 3, "
                 f"matching its position and size: {pose.text}.")
    hand = settings.sword_hand.upper()
    other = "LEFT" if hand == "RIGHT" else "RIGHT"
    if pose.front_foot == "even":
        parts.append("Her feet are side by side.")
    elif pose.front_foot in ("left", "right"):
        front = pose.front_foot.upper()
        back = "RIGHT" if front == "LEFT" else "LEFT"
        near_side = settings.near.upper()  # "R" or "L"
        near_name = "RIGHT" if near_side == "R" else "LEFT"
        rel = lambda side: "nearer to" if side == near_name else "farther from"
        parts.append(f"Her {front} foot (the leg {rel(front)} the viewer) is in front, "
                     f"her {back} foot (the leg {rel(back)} the viewer) is behind.")
    if pose.sword is None:
        parts.append("She has empty hands, no weapon.")
    else:
        what = "exactly the weapon from picture 2" if weapon else settings.sword_desc
        if pose.sword_grip == "two":
            grip = f"with both hands, her {hand} hand nearer the guard"
            if pose.grip2 is not None and pose.grip2 > 0:
                grip += f", her {other} hand further up the shaft"
        else:
            grip = f"in her {hand} hand"
        parts.append(f"She holds {what} {grip}.")
        if pose.sword_layer == "back":
            parts.append("The blade passes behind her body.")
    if not weapon:
        parts.append("Keep the face, hair, eye colour, clothes, socks, shoes and body proportions "
                     "exactly as in picture 1 and picture 2.")
    else:
        parts.append("Keep the face, hair, eye colour, clothes, socks, shoes and body proportions "
                     "exactly as in picture 1. Keep the weapon's shape and colours exactly as in picture 2.")
    if style:
        parts.append(f"{style}.")
    if settings.body_rules:
        parts.append(settings.body_rules)
    return " ".join(parts)
