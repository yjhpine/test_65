import numpy as np
import pytest
from game_fixtures import GAME, armed, base
from spriteforge.gamepose import parse_game_pose
from spriteforge.keyart import BG
from spriteforge.overlay import overlay_weapon
from spriteforge.weapon import Weapon

S = GAME.scale
DARK, SIL, BROWN, EDGE = (30, 30, 35), (200, 205, 215), (90, 55, 30), (250, 120, 120)

def weapon(guard=True):
    side = np.zeros((12, 200, 4), np.uint8)
    side[:, :50] = (*BROWN, 255); side[:, 50:] = (*SIL, 255); side[:3, 50:] = (*EDGE, 255)
    return Weapon(side, (24.0, 6.0), (50.0, 6.0) if guard else None, np.array([SIL], np.uint8))

def scene(pose, blade_angle=0.0, blade=True, half=5):
    """Body block (the sword-hand wrist is inside it) and, optionally, a silver blade drawn from the grip."""
    rgb = np.zeros((1024, 1024, 3), np.uint8) + np.array(BG, np.uint8)
    rgb[int(pose.points["neck"][1] * S):int(58.5 * S), int(29 * S):int(36 * S)] = DARK
    if blade:
        (gx, gy), (tx, ty) = pose.sword
        a = np.arctan2(ty - gy, tx - gx) + np.radians(blade_angle)
        L = np.hypot(tx - gx, ty - gy) * S
        for t in np.linspace(0.1, 1, 400):
            x, y = gx * S + np.cos(a) * L * t, gy * S + np.sin(a) * L * t
            rgb[int(y) - half:int(y) + half, int(x) - half:int(x) + half] = SIL
    return rgb

def pose(**kw):
    return parse_game_pose("g_x", armed(**kw), GAME, base())

def colour_at(rgb, x, y):
    return tuple(int(v) for v in rgb[int(y), int(x)])

def test_found_blade_is_replaced_by_the_weapon_reaching_the_pose_tip():
    p = pose()
    out, info = overlay_weapon(scene(p), p, GAME, weapon())
    assert info["blade_found"] and not info["warnings"]
    (gx, gy), (tx, ty) = p.sword
    tip = (gx + 0.85 * (tx - gx), gy + 0.85 * (ty - gy))
    assert np.abs(np.array(colour_at(out, tip[0] * S, tip[1] * S)) - SIL).max() < 25

def test_missing_blade_falls_back_to_the_wrist():
    p = pose()
    out, info = overlay_weapon(scene(p, blade=False), p, GAME, weapon())
    assert not info["blade_found"] and any("not found" in w for w in info["warnings"])
    assert info["anchor"] == pytest.approx([p.sword[0][0] * S, p.sword[0][1] * S], abs=1)

def test_old_blade_outside_the_body_is_erased_but_body_pixels_stay():
    p = pose()
    out, info = overlay_weapon(scene(p, blade_angle=30), p, GAME, weapon())
    assert info["blade_found"] and any("off the pose" in w for w in info["warnings"])
    (gx, gy), (tx, ty) = p.sword
    a = np.arctan2(ty - gy, tx - gx) + np.radians(30)
    L = np.hypot(tx - gx, ty - gy) * S
    assert colour_at(out, gx * S + np.cos(a) * L * 0.95, gy * S + np.sin(a) * L * 0.95) == BG
    assert colour_at(out, 33 * S, 52 * S) == DARK

def test_edge_flip_moves_the_edge_stripe_to_the_other_side():
    a, _ = overlay_weapon(scene(pose(), blade=False), pose(), GAME, weapon())
    b, _ = overlay_weapon(scene(pose(), blade=False), pose(edge_flip=True), GAME, weapon())
    ea, eb = np.argwhere((a == EDGE).all(-1)), np.argwhere((b == EDGE).all(-1))
    (gx, gy), (tx, ty) = pose().sword
    n = np.array([-(ty - gy), tx - gx]); n /= np.linalg.norm(n)
    side = lambda pts: np.sign(((pts[:, ::-1] - np.array([gx * S, gy * S])) @ n).mean())
    assert side(ea) == -side(eb)

def test_front_keeps_the_hand_on_top_and_back_stays_under_the_body():
    p = pose()
    out, _ = overlay_weapon(scene(p, blade=False), p, GAME, weapon())
    gx, gy = p.sword[0]
    assert colour_at(out, gx * S, gy * S) == DARK        # the wrist is inside the body block
    back = pose(sword_layer="back")
    out2, _ = overlay_weapon(scene(back, blade=False), back, GAME, weapon())
    body = (scene(back, blade=False) == DARK).all(-1)
    assert ((out2 == DARK).all(-1) | ~body).all()

def test_no_guard_weapon_is_placed_at_the_wrist_even_when_a_blade_is_found():
    p = pose()
    _, info = overlay_weapon(scene(p), p, GAME, weapon(guard=False))
    assert info["blade_found"] and info["anchor"] == pytest.approx([p.sword[0][0] * S, p.sword[0][1] * S], abs=1)


def _blade_point(p, blade_angle, x_cells=None, frac=None):
    (gx, gy), (tx, ty) = p.sword
    a = np.arctan2(ty - gy, tx - gx) + np.radians(blade_angle)
    L = np.hypot(tx - gx, ty - gy) * S
    if frac is None:
        frac = (x_cells * S - gx * S) / (np.cos(a) * L)
    return gx * S + np.cos(a) * L * frac, gy * S + np.sin(a) * L * frac


def test_blade_crossing_the_body_keeps_its_pixels_over_the_body_in_back_mode():
    p = pose(sword_layer="back")
    out, info = overlay_weapon(scene(p, blade_angle=30, half=24), p, GAME, weapon())
    assert info["blade_found"]
    assert colour_at(out, *_blade_point(p, 30, x_cells=35.5)) != BG
    assert colour_at(out, *_blade_point(p, 30, frac=0.95)) == BG


def test_enclosed_blade_coloured_patch_inside_the_body_stays():
    p = pose()
    rgb = scene(p)
    cx, cy = int(32 * S), int(54 * S)
    rgb[cy - 3:cy + 3, cx - 3:cx + 3] = SIL
    out, _ = overlay_weapon(rgb, p, GAME, weapon())
    assert colour_at(out, cx, cy) == SIL


def test_two_hand_keeps_the_second_hand_on_top():
    p = pose(sword_grip="two", grip2=0.3, sword=[[33.5, 50.0], [33.5, 38.0]])
    wx, wy = p.points["l_wrist"]
    rgb = scene(p, blade=False)
    rgb[int(wy * S) - 20:int(wy * S) + 20, int(wx * S) - 20:int(wx * S) + 20] = DARK
    out, _ = overlay_weapon(rgb, p, GAME, weapon())
    assert colour_at(out, wx * S, wy * S) == DARK
