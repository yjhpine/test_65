from spriteforge.gamepose import parse_game_pose
from spriteforge.poses import Settings

GAME = Settings(64, 16, 32, 60, 32.0, near="r", sword_hand="right", sword_desc="a katana", body_rules="rules")

def stand_dict():
    """Upright game-proportion figure: head top 28, ankles 58.5 (soles on 60)."""
    return {"grounded": True, "text": "standing", "head": [33.0, 34.6, 6.0, 6.6],
            "points": {"nose": [38.0, 35.5], "neck": [32.0, 41.5],
                       "r_shoulder": [32.5, 42.5], "r_elbow": [33.0, 46.5], "r_wrist": [33.5, 50.0],
                       "l_shoulder": [31.5, 42.5], "l_elbow": [31.0, 46.5], "l_wrist": [31.0, 50.0],
                       "r_hip": [32.5, 50.0], "r_knee": [33.0, 54.5], "r_ankle": [33.0, 58.5],
                       "l_hip": [31.5, 50.0], "l_knee": [31.0, 54.5], "l_ankle": [31.0, 58.5]}}

def base():
    return parse_game_pose("g_stand", stand_dict(), GAME)

def armed(**kw):
    d = stand_dict()
    d["sword"] = [d["points"]["r_wrist"], [45.0, 44.0]]
    d.update(kw)
    return d
