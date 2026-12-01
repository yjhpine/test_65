// The strong strike (2026-11-30, user: "정면으로 2배 길게 해서 크게 베기. 칼 길이는 그대론데 궤적 및 vfx로 효과를 주자").
// The sword stays its length; the reach comes from this effect: one long crescent from over her head forward, about twice
// as far in front of her as the wide sprite crescent (front edge ~106 sprite px ahead of the pivot, ground slash ~40),
// a whole crescent with both horns pointed, the lower one just above the floor far ahead.
// It is too long for the 128 px hero frame, so the white crescent itself is drawn here,
// on the hero's own pixel grid (one 2 x 2 cell per sprite pixel, the sprite trails' white / light / grey), with the
// glitch accents of hero-slash.mjs on top. Presentation only: no damage or timing rules.
//
// Space: the origin is the hero sprite's pivot (x 65.5, y 100 from the top of its 128 px frame, 20 px above the soles),
// 2 art pixels per sprite pixel (import at 48 PPU next to the 24 PPU hero), x right, y down, facing right.
// t = 0 is the end of the windup (the swing); the head reaches the lower horn at 0.06 s, the crescent breaks up and fades by 0.42.
import { hex, fit, Rng } from '../core.mjs';

const PIVOT = [65.5, 100], S = 2, FLOOR = 120;           // sprite rows >= FLOOR are under the floor
// Ellipse in sprite pixels: centre, horizontal radius, vertical squash; the arc runs clockwise from A0 (over her head)
// round the front to A1, a pointed lower horn just above the floor (user 11-30: "바닥에 닿았을때 끊기지말고 초승달 모양으로
// 쭉 나가게 그리고 좀 더 두껍게"). W = the thickest part, in horizontal sprite pixels, at s = 1 - LEAD; both horns taper.
// That version was c [72, 93], R 100, sq 0.42, a0 112, a1 -35, W 40. After trying a sketch-based ")" wave and moon shapes
// (anims/noc36_20261130/charge/fx_old), the user picked it again: "이거를 연장하고 키우는 느낌으로" - so the same crescent,
// extended at both ends and scaled up about 1.3x: it starts further back over her head (a0 122), the front edge reaches
// x 202 (136 px ahead of the pivot), the top is 56 px above the centre, it is 52 px at its thickest, and the lower horn
// still lands just above the floor (y ~119) far in front.
// Then "윗부분은 좋은데 아래 끊긴걸 윗 부분처럼 되게 연장": the lower end stopped short at the floor, so the arc now goes on
// round to a1 -70 (under the floor, ending below and in front of her) and the thickest point stays at the front (lead
// 0.43), so the lower end tapers into a long thin tail like the upper one. It is not clipped at the floor any more.
// "아래부분을 좀 더 길게": a1 -70 -> -95 (the tail curls on under the floor to below her), lead 0.43 -> 0.49 so the
// thickest point stays at the front.
export const TRAIL = { c: [74, 88], R: 128, sq: 0.44, a0: 122, a1: -95, W: 52, lead: 0.49 };
const SPAN = TRAIL.a0 - TRAIL.a1;
// crescent profile 0..1: grows from the trailing horn, thickest at 1 - lead, back to a point at the leading horn
// (a sine hump with its peak moved to 1 - lead, so the inner edge bends smoothly instead of a corner at the peak)
const prof = s => {
  const pk = 1 - TRAIL.lead, x = s < pk ? 0.5 * s / pk : 0.5 + 0.5 * (s - pk) / TRAIL.lead;
  return Math.max(0, Math.sin(Math.PI * Math.min(1, Math.max(0, x)))) ** 1.2;
};
const SMEAR = ['#f9f7f8', '#e3dce1', '#d2cace'];        // the sprite trails' D / T / G

export const meta = {
  name: 'Hero slash strong',
  size: [576, 320], origin: [176, 168],
  duration: 0.42, fps: 60, loop: false, bg: 'dark',
  options: { seed: 7, palette: ['#123f50', '#159eaa', '#32e7da', '#dffff5'], accent: '#ff365c' }
};

const ease = x => 1 - (1 - Math.min(1, Math.max(0, x))) ** 2;
const hash = (x, y, k) => { let h = (x * 374761393 + y * 668265263 + k * 1442695041) | 0; h = (h ^ (h >>> 13)) * 1274126177; return ((h ^ (h >>> 16)) >>> 0) / 4294967296; };

// Point on the arc at progress s (0 trailing end, 1 head), radius r in sprite px, in art space.
function at(s, r, dx = 0, dy = 0) {
  const th = (TRAIL.a0 - SPAN * s) * Math.PI / 180;
  return [(TRAIL.c[0] + Math.cos(th) * r - PIVOT[0]) * S + dx, (TRAIL.c[1] - Math.sin(th) * r * TRAIL.sq - PIVOT[1]) * S + dy];
}

// Glitch band along the arc from s0 to s1: outer edge at radius r, inner edge r - width(s) (sprite px).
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

// The white crescent on the sprite grid. thin: 1 full .. 0 only the rim; keep: share of cells kept (dither per cell);
// dash: break the rim into dashes.
function crescent(p, tail, head, thin, keep, dash, cols) {
  const { c, R, sq, W } = TRAIL;
  for (let sy = Math.floor(c[1] - R * sq) - 1; sy <= Math.ceil(c[1] + R * sq) + 1; sy++) {   // no floor clip: the tail runs under it
    for (let sx = Math.floor(c[0] - R) - 1; sx <= Math.ceil(c[0] + R) + 1; sx++) {
      const dx = sx + 0.5 - c[0], dy = (c[1] - (sy + 0.5)) / sq, r = Math.hypot(dx, dy);
      if (r > R) continue;
      const th = Math.atan2(dy, dx) * 180 / Math.PI, d = ((TRAIL.a0 - th) % 360 + 360) % 360;
      if (d > SPAN) continue;
      const s = d / SPAN;
      if (s < tail || s > head) continue;
      // thick toward the head like the sprite crescents, a short taper right at the moving head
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
  const dash = t >= 0.2;                                  // only once the band is thin, so it breaks along the rim, not in stripes
  const fade = Math.max(0, 1 - Math.max(0, t - 0.1) / 0.3);
  const R = TRAIL.R;

  // glitch under-layers: a red ghost offset outward, a dark teal echo inside
  const jitter = Math.floor(t * 60) % 4 < 2 ? 4 : -3;
  const body = s => Math.max(0.8, TRAIL.W * prof(s) * thin) * Math.min(1, 0.35 + (head - s) / 0.05);
  band(p, tail, head, R + 2, s => body(s) * 0.35, red, fade * 0.7, jitter, -2);
  band(p, tail, head, R - 3, s => body(s) * 0.55, C[0], fade * 0.6, -3, 2);

  crescent(p, tail, head, thin, keep, dash, cols);

  // bright teal rim and a white hairline on the outer edge
  band(p, tail, head, R + 0.5, s => Math.max(0.6, body(s) * 0.14), C[2], fade);
  band(p, tail, head, R, () => 0.5, C[3], fade);
  if (t < 0.07) {                                          // the moving head glows only while the arc is drawn
    const tip = at(head, R - 3);
    p.glow(tip[0], tip[1], 26, C[2], 0.32 * (1 - t / 0.07));
  }

  // shards thrown forward and outward off the long arc
  const rng = new Rng(o.seed + 4242);
  for (let i = 0; i < 46; i++) {
    const s = rng.range(0.15, 1), speed = rng.range(30, 90), delay = rng.range(0.01, 0.1);
    if (t < delay || s > head + 0.02) continue;
    const life = Math.max(0, 1 - (t - delay) / (meta.duration - delay));
    const [x, y] = at(s, R - rng.range(0, 0.4) * body(s));
    const fx = x + (t - delay) * speed * 1.6, fy = y - (t - delay) * speed * 0.25 * (s < 0.6 ? 1 : -0.4);
    if (fy >= (FLOOR - PIVOT[1]) * S) continue;
    const w = rng.range(3, 14) * life;
    p.rect(Math.round(fx / 2) * 2, Math.round(fy / 2) * 2, Math.max(2, Math.round(w / 2) * 2), i % 5 === 0 ? 4 : 2, i % 3 === 0 ? red : C[2], life * life);
  }

  // the swing completes at the thickest, farthest part of the crescent: a cross flash there
  if (t >= 0.05 && t < 0.16) {
    const f = 1 - (t - 0.05) / 0.11, [x, y] = at(1 - TRAIL.lead * 0.9, R - 8);
    p.beam(x - 26 * f, y, x + 26 * f, y, 2, white, f);
    p.beam(x, y - 18 * f, x, y + 18 * f, 2, C[3], f);
    p.glow(x, y, 32 * f, red, 0.25 * f);
  }
}
