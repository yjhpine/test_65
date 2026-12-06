// The strong strike aimed up (2026-12-06, user: "위쪽 강타 검기 vfx를 어울리게 새로 만들어봐"). A strike aimed 25 degrees or
// more up plays the lift's pose (lift_01: crouched, the sword low behind her; lift_04: risen, the sword up and forward), so
// this is the strong crescent of hero-slash-strong.mjs cut the lift's way: the same long white crescent on the hero's
// sprite grid with the red ghost, the dark teal echo, the teal rim, the shards and the cross flash, but rising
// (counterclockwise) from low behind her, under and up her front, its fullest part out where the sword ends up (about
// 50 degrees up), its tail curling over her head. The crescent's ellipse is tipped up by TILT. Presentation only: the
// strike's hit area stays its own.
//
// Space: the origin is the hero sprite's pivot (x 65.5, y 100 from the top of its 128 px frame, 20 px above the soles),
// 2 art pixels per sprite pixel (import at 48 PPU next to the 24 PPU hero), x right, y down, facing right.
// t = 0 is the end of the windup; same clock as the level strike (the head runs round in 0.06 s, gone by 0.42).
import { hex, fit, Rng } from '../core.mjs';

const PIVOT = [65.5, 100], S = 2;
// Ellipse in sprite px before the tip: centre, radius along its long axis, squash of the short axis; the sweep runs
// counterclockwise from A0 to A1 (angles in the untipped ellipse), W = the thickest part at s = 1 - LEAD.
export const TRAIL = { c: [56, 94], R: 112, sq: 0.42, tilt: 48, a0: -86, a1: 72, W: 46, lead: 0.44 };
const SPAN = TRAIL.a1 - TRAIL.a0;
const COS = Math.cos(TRAIL.tilt * Math.PI / 180), SIN = Math.sin(TRAIL.tilt * Math.PI / 180);
const prof = s => {
  const pk = 1 - TRAIL.lead, x = s < pk ? 0.5 * s / pk : 0.5 + 0.5 * (s - pk) / TRAIL.lead;
  return Math.max(0, Math.sin(Math.PI * Math.min(1, Math.max(0, x)))) ** 1.2;
};
const SMEAR = ['#f9f7f8', '#e3dce1', '#d2cace'];        // the sprite trails' D / T / G

export const meta = {
  name: 'Hero slash strong up',
  size: [256, 320], origin: [64, 240],
  duration: 0.42, fps: 60, loop: false, bg: 'dark',
  options: { seed: 7, palette: ['#123f50', '#159eaa', '#32e7da', '#dffff5'], accent: '#ff365c' }
};

const ease = x => 1 - (1 - Math.min(1, Math.max(0, x))) ** 2;
const hash = (x, y, k) => { let h = (x * 374761393 + y * 668265263 + k * 1442695041) | 0; h = (h ^ (h >>> 13)) * 1274126177; return ((h ^ (h >>> 16)) >>> 0) / 4294967296; };

// A point of the untipped ellipse (angle th in degrees, radius r) in sprite px, tipped up about the centre.
function sprite(th, r) {
  const a = th * Math.PI / 180, lx = Math.cos(a) * r, ly = Math.sin(a) * r * TRAIL.sq;   // y up
  return [TRAIL.c[0] + lx * COS - ly * SIN, TRAIL.c[1] - (lx * SIN + ly * COS)];
}
// Point on the arc at progress s (0 trailing end, 1 head), radius r in sprite px, in art space.
function at(s, r, dx = 0, dy = 0) {
  const [x, y] = sprite(TRAIL.a0 + SPAN * s, r);
  return [(x - PIVOT[0]) * S + dx, (y - PIVOT[1]) * S + dy];
}

function band(p, s0, s1, r, width, color, alpha, dx = 0, dy = 0) {
  if (s1 - s0 < 0.004 || alpha <= 0) return;
  const steps = Math.max(12, Math.ceil(SPAN * (s1 - s0) / 2)), outer = [], inner = [];
  for (let j = 0; j <= steps; j++) {
    const s = s0 + (s1 - s0) * j / steps;
    outer.push(at(s, r, dx, dy));
    inner.push(at(s, r - width(s), dx, dy));
  }
  p.poly([...outer, ...inner.reverse()], color, alpha);
}

// The white crescent on the sprite grid (see hero-slash-strong.mjs): each sprite cell is untipped and measured in the
// ellipse's own frame.
function crescent(p, tail, head, thin, keep, dash, cols) {
  const { c, R, sq, W } = TRAIL;
  for (let sy = Math.floor(c[1] - R) - 1; sy <= Math.ceil(c[1] + R) + 1; sy++) {
    for (let sx = Math.floor(c[0] - R) - 1; sx <= Math.ceil(c[0] + R) + 1; sx++) {
      const ex = sx + 0.5 - c[0], ey = c[1] - (sy + 0.5);
      const lx = ex * COS + ey * SIN, ly = (-ex * SIN + ey * COS) / sq, r = Math.hypot(lx, ly);
      if (r > R) continue;
      const th = Math.atan2(ly, lx) * 180 / Math.PI, d = ((th - TRAIL.a0) % 360 + 360) % 360;
      if (d > SPAN) continue;
      const s = d / SPAN;
      if (s < tail || s > head) continue;
      const thick = Math.max(0.9, W * prof(s) * thin) * Math.min(1, 0.3 + (head - s) / 0.04);
      const rel = (R - r) / thick;
      if (rel > 1) continue;
      if (dash && Math.floor(d / 6) % 3 === 2) continue;
      if (keep < 1 && hash(sx, sy, 3) > keep) continue;
      p.rect((sx - PIVOT[0]) * S, (sy - PIVOT[1]) * S, S, S, rel < 0.42 ? cols[0] : rel < 0.72 ? cols[1] : cols[2]);
    }
  }
}

export function draw(p, t, o) {
  if (t < 0 || t >= meta.duration) return;
  const C = fit(o.palette, 4), red = hex(o.accent), white = hex('#ffffff'), cols = SMEAR.map(hex);
  const head = ease(t / 0.06);
  const tail = t < 0.07 ? 0 : Math.min(0.55, (t - 0.07) * 2.2);
  const thin = t < 0.12 ? 1 : Math.max(0.12, 1 - (t - 0.12) / 0.1);
  const keep = t < 0.22 ? 1 : Math.max(0, 1 - (t - 0.22) / 0.2);
  const dash = t >= 0.2;
  const fade = Math.max(0, 1 - Math.max(0, t - 0.1) / 0.3);
  const R = TRAIL.R;

  const jitter = Math.floor(t * 60) % 4 < 2 ? 4 : -3;
  const body = s => Math.max(0.8, TRAIL.W * prof(s) * thin) * Math.min(1, 0.35 + (head - s) / 0.05);
  band(p, tail, head, R + 2, s => body(s) * 0.35, red, fade * 0.7, jitter, -2);
  band(p, tail, head, R - 3, s => body(s) * 0.55, C[0], fade * 0.6, -3, 2);

  crescent(p, tail, head, thin, keep, dash, cols);

  band(p, tail, head, R + 0.5, s => Math.max(0.6, body(s) * 0.14), C[2], fade);
  band(p, tail, head, R, () => 0.5, C[3], fade);
  if (t < 0.07) {
    const tip = at(head, R - 3);
    p.glow(tip[0], tip[1], 26, C[2], 0.32 * (1 - t / 0.07));
  }

  // shards thrown out along the cut: up and forward, the way the strike sends her target
  const rng = new Rng(o.seed + 5151);
  const ux = COS, uy = -SIN;                               // the tipped long axis, in art space (y down)
  for (let i = 0; i < 46; i++) {
    const s = rng.range(0.2, 1), speed = rng.range(30, 90), delay = rng.range(0.01, 0.1);
    if (t < delay || s > head + 0.02) continue;
    const life = Math.max(0, 1 - (t - delay) / (meta.duration - delay));
    const [x, y] = at(s, R - rng.range(0, 0.4) * body(s));
    const k = (t - delay) * speed * 1.6, side = (s < 0.6 ? 0.25 : -0.15) * k;
    const fx = x + ux * k - uy * side, fy = y + uy * k + ux * side;
    const w = rng.range(3, 14) * life;
    p.rect(Math.round(fx / 2) * 2, Math.round(fy / 2) * 2, i % 5 === 0 ? 4 : 2, Math.max(2, Math.round(w / 2) * 2), i % 3 === 0 ? red : C[2], life * life);
  }

  // the cross flash at the thickest, farthest part of the crescent
  if (t >= 0.05 && t < 0.16) {
    const f = 1 - (t - 0.05) / 0.11, [x, y] = at(1 - TRAIL.lead * 0.9, R - 8);
    p.beam(x - 26 * f, y, x + 26 * f, y, 2, white, f);
    p.beam(x, y - 18 * f, x, y + 18 * f, 2, C[3], f);
    p.glow(x, y, 32 * f, red, 0.25 * f);
  }
}
