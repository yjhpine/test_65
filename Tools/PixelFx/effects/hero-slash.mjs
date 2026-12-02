// Glitch slash laid exactly on the 36 px hero's sword trails (the white crescents drawn into the attack sprites).
// Shared drawer for hero-slash-ground1/2, air1/2, lift, emergence and slam (each with a -finisher cut).
// Presentation only: no damage or timing rules.
//
// Space: the origin is the hero sprite's pivot (x 65.5, y 100 from the top of its 128 px frame, 20 px above the soles),
// 2 art pixels per sprite pixel (import at 48 PPU next to the 24 PPU hero), x right, y down, facing right.
// The trails come from the sprite build (anims/noc36_20261130/rest/out/trail_info.json): circle center c in frame
// pixels, outer radius R, start angle a0 and end angle a1 in math degrees (y up), turning direction, and the end width W.
// The sprite crescent grows from nothing at a0 to W at a1 inside radius R; this effect traces its outer edge.
import { hex, fit, Rng } from '../core.mjs';

export const TRAILS = {
  ground1: { c: [66.5, 100.5], R: 39.7, a0: 129, a1: 336, ccw: false, W: 18 },
  // 2026-12-01: hit 2 body made 3 rows taller (anims/noc36_20261201/atk_check/fix_g2.py), crescent rebuilt from the new keys
  ground2: { c: [67.0, 101.0], R: 32.3, a0: 208, a1: 17, ccw: true, W: 15 },
  air1: { c: [66.5, 94.0], R: 41.9, a0: 149, a1: 328, ccw: false, W: 19 },
  air2: { c: [67.0, 93.5], R: 27.0, a0: 210, a1: 130, ccw: true, W: 12 },
  lift: { c: [67.0, 94.0], R: 34.6, a0: 203, a1: 54, ccw: true, W: 16 },
  emergence: { c: [76.8, 102.8], R: 29.2, a0: 155, a1: 326, ccw: false, W: 13 },
  slam: { c: [67.5, 103.0], R: 35.6, a0: 186, a1: 335, ccw: false, W: 16 }   // the landing crescent (slam_land)
};
const PIVOT = [65.5, 100], SCALE = 2;

export const base = {
  size: [256, 256], origin: [128, 136],
  duration: 0.32, fps: 60, loop: false, bg: 'dark',
  options: { seed: 7, palette: ['#123f50', '#159eaa', '#32e7da', '#dffff5'], accent: '#ff365c' }
};

function arc(trail) {
  const cx = (trail.c[0] - PIVOT[0]) * SCALE, cy = (trail.c[1] - PIVOT[1]) * SCALE;
  const span = trail.ccw ? (trail.a1 - trail.a0 + 360) % 360 : (trail.a0 - trail.a1 + 360) % 360;
  const dir = trail.ccw ? 1 : -1;
  // s = 0 at the wind-up blade, 1 at the finished blade
  const angle = s => (trail.a0 + dir * span * s) * Math.PI / 180;
  const at = (s, r, dx = 0, dy = 0) => [cx + Math.cos(angle(s)) * r + dx, cy - Math.sin(angle(s)) * r + dy];
  return { cx, cy, R: trail.R * SCALE, W: trail.W * SCALE, span, at };
}

// One band from s0 to s1: outer edge at radius r, inner edge r - width(s).
function band(p, a, s0, s1, r, width, color, alpha, dx = 0, dy = 0) {
  if (s1 - s0 < 0.004 || alpha <= 0) return;
  const steps = Math.max(8, Math.ceil(a.span * (s1 - s0) / 3)), outer = [], inner = [];
  for (let j = 0; j <= steps; j++) {
    const s = s0 + (s1 - s0) * j / steps;
    outer.push(a.at(s, r, dx, dy));
    inner.push(a.at(s, r - width(s), dx, dy));
  }
  p.poly([...outer, ...inner.reverse()], color, alpha);
}

export function make(name, heavy = false) {
  const trail = TRAILS[name], a = arc(trail);
  const meta = { ...base, name: 'Hero slash ' + name + (heavy ? ' heavy' : '') };
  function draw(p, t, o) {
    if (t < 0 || t >= meta.duration) return;
    const C = fit(o.palette, 4), red = hex(o.accent), white = hex('#ffffff');
    const u = t / meta.duration;
    // The sprite shows the whole crescent at once, so the head reaches the finished blade within three frames.
    const sweep = Math.min(1, t / (heavy ? 0.06 : 0.05));
    const head = 1 - (1 - sweep) ** 2;
    const tail = head * (1 - Math.max(0.22, 1 - Math.max(0, u - 0.32) * 1.2));
    const fade = Math.max(0, 1 - Math.max(0, u - 0.25) / 0.75);
    const r = a.R + u * 4, k = heavy ? 1.25 : 1;
    // Thick toward the finished blade like the sprite crescent, with a short taper at the very head.
    const body = s => Math.max(2, a.W * Math.max(0.06, s) ** 1.3) * Math.min(1, 0.35 + (head - s) / 0.05);
    const jitter = Math.floor(t * 60) % 4 < 2 ? 4 : -3;
    band(p, a, tail, head, r + 3, s => body(s) * 0.42 * k, red, fade * 0.72, jitter, -2);
    band(p, a, tail, head, r - 4, s => body(s) * 0.7 * k, C[0], fade * 0.65, -3, 2);
    band(p, a, tail, head, r, s => body(s) * 0.5 * k, C[2], fade);
    band(p, a, tail, head, r - 1, s => Math.max(1, body(s) * 0.16 * k), C[3], fade);
    const tip = a.at(head, r - 2);
    p.glow(tip[0], tip[1], heavy ? 20 : 12, C[2], 0.3 * fade);

    // Shards fly off the trail, outward from the swing's center.
    const rng = new Rng(o.seed + (heavy ? 911 : 0) + name.length * 197);
    for (let i = 0; i < (heavy ? 34 : 22); i++) {
      const s = rng.range(0.12, 1), speed = rng.range(14, 46), delay = rng.range(0.015, 0.1);
      if (t < delay || s > head + 0.02) continue;
      const life = Math.max(0, 1 - (t - delay) / (meta.duration - delay));
      const pos = a.at(s, r - rng.range(0, 0.5) * body(s) + (t - delay) * speed);
      const width = rng.range(2, heavy ? 12 : 8) * life;
      p.rect(pos[0] + jitter * life, pos[1], Math.max(1, width), i % 5 === 0 ? 3 : 1, i % 3 === 0 ? red : C[2], life * life);
      if (i % 4 === 0) p.line(pos[0] - 4 * life, pos[1] + 3, pos[0] + width, pos[1] + 3, red, life * 0.55);
    }
    // The finisher flashes where the blade stops.
    if (heavy && t >= 0.06 && t < 0.14) {
      const f = 1 - (t - 0.06) / 0.08, [x, y] = a.at(1, r - 4);
      p.beam(x - 16 * f, y, x + 16 * f, y, 2, white, f);
      p.beam(x, y - 13 * f, x, y + 13 * f, 2, C[3], f);
      p.glow(x, y, 24 * f, red, 0.22 * f);
    }
  }
  return { meta, draw };
}
