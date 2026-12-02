// Ground combo slashes in the strong strike's style, at about half its size (2026-12-02, user: "검 휘두를때 나오는 vfx를
// 예전 강타 공격 만든것처럼 만드는데 우선 절반정도 줄여서 만들어서 입혀봐").
// Same drawer as hero-slash-strong.mjs (a white crescent on the hero's sprite grid in the sprite trails' white / light /
// grey, a red ghost and a dark teal echo, a teal rim with a white hairline, shards, a cross flash where the swing is
// fullest), with the crescent, the flashes and the timing scaled down; the sprite grid (2 x 2 art px per sprite px) stays.
// Hit 1 cuts over her head and down the front like the strong strike (clockwise); hit 2 is the same crescent mirrored
// top-to-bottom, a rising cut from low behind her, under and up the front, its tail curling over her head (ccw).
// Hit 3 (the ground finisher's spin, 2026-12-02, user: "3타 검기도 제작", then "1,2타 범위 처럼 칼 밖으로"): one full turn
// round her at hip height, as far out as hits 1 and 2 reach (radius 64 sprite px, twice the sword), flattened (0.2) so
// its front stays above the floor; it sweeps from behind her, round the front of her legs, past her front and round her
// back, and where it passes behind her body it is not drawn. Then (user: "1.25배 더 크게") 1.25 times that: radius 80,
// width and flashes scaled alike, centre raised to 103 so its front still stays above her soles (119), on a wider canvas.
// Presentation only: no damage or timing rules.
//
// Space: the origin is the hero sprite's pivot (x 65.5, y 100 from the top of its 128 px frame, 20 px above the soles),
// 2 art pixels per sprite pixel (import at 48 PPU next to the 24 PPU hero), x right, y down, facing right.
// t = 0 is the end of the windup.
import { hex, fit, Rng } from '../core.mjs';

const PIVOT = [65.5, 100], S = 2, FLOOR = 120;
const SMEAR = ['#f9f7f8', '#e3dce1', '#d2cace'];        // the sprite trails' D / T / G
const ease = x => 1 - (1 - Math.min(1, Math.max(0, x))) ** 2;
const hash = (x, y, k) => { let h = (x * 374761393 + y * 668265263 + k * 1442695041) | 0; h = (h ^ (h >>> 13)) * 1274126177; return ((h ^ (h >>> 16)) >>> 0) / 4294967296; };

// The strong strike's crescent: { c: [74, 88], R: 128, sq: 0.44, a0: 122, a1: -95, W: 52, lead: 0.49 }, 0.42 s.
// k scales the crescent about the pivot; T scales time.
export const ARCS = {
  ground1: { k: 0.5, T: 0.72, c: [74, 88], sq: 0.44, a0: 122, a1: -95, lead: 0.49, ccw: false },
  ground2: { k: 0.5, T: 0.72, c: [74, 100], sq: 0.44, a0: -122, a1: 95, lead: 0.49, ccw: true },
  // center / R / W in sprite px (instead of scaling the strong crescent); hide: the stretch of the sweep behind her body.
  ground3: { k: 0.625, T: 0.72, center: [66, 103], R: 80, W: 32.5, sq: 0.2, a0: 180, a1: 540, lead: 0.49, ccw: true, hide: [0.71, 0.78],
    size: [448, 256], origin: [192, 136] },
  // The other sword swings (2026-12-02, user: "검기 없는 공격모션들에 이제 검기 추가하자"): each keeps the centre and the
  // turn of the trail drawn into its sprite (hero-slash.mjs TRAILS) at the ground swings' size and flattening (radius
  // 64, 0.44). The slam's landing chops down her middle (clockwise); air 2 and the lift cut up from low behind her
  // (counterclockwise). Air 1 and 3 draw ground 1's crescent (user: 공중 1,3타는 지상 1타꺼 써), so there is no air-1
  // arc; the emergence swings the lift's motion and draws its arch (user: 잠복 후에 튀어 나오는 공격도 띄우기 공격이랑 같은
  // 모션), so there is no emergence arc.
  air2: { k: 0.5, T: 0.72, center: [67, 93.5], R: 64, W: 26, sq: 0.44, a0: 210, a1: 490, lead: 0.49, ccw: true },
  // The lift (user sketch, 12-02 "띄우기 이런 느낌으로"): a tall arch round her, rising from her front at hip height, over
  // her head (its top about twice her height above her soles) and down behind her; about as wide as she is tall, thick at
  // the top and thin at the ends.
  lift: { k: 0.5, T: 0.72, center: [67, 110], R: 21, W: 6, sq: 3, a0: 0, a1: 180, lead: 0.49, ccw: true },
  // The slam's landing (user sketch, 12-02 "내려찍기는 이런 느낌"; re-centred the same day for the front-on kneeling landing,
  // user "검기가 거의 중앙에 오게", then "내려찍기 검기 칼에 맞춰줘", values from the animation session): a very tall blade
  // shooting up out of the landing pose's sword, cut from its tip down to the floor. The front-upper quarter of a tall
  // ellipse whose centre sits on the floor at the sword's tip (x 70), sheared along the sword's 10-degree tilt (lean =
  // tan 10: x moves 0.176 px left per px up): its straight side rises from the sword tip along the blade, the base runs
  // x 70 to 94, and the tip leans back to about x 51, row 10. The game draws it in front of everything (her included).
  // On a taller canvas.
  slam: { k: 0.5, T: 0.72, center: [70, 120], R: 24, W: 26, sq: 4.65, a0: 95, a1: 0, lead: 0.15, ccw: false, lean: 0.176,
    size: [384, 448], origin: [160, 336] }
};

export function makeArc(name) {
  const A = ARCS[name], k = A.k, T = A.T;
  const c = A.center ?? [PIVOT[0] + (A.c[0] - PIVOT[0]) * k, PIVOT[1] + (A.c[1] - PIVOT[1]) * k];
  const R = A.R ?? 128 * k, W = A.W ?? 52 * k, sq = A.sq, lead = A.lead;
  // lean: a horizontal shear about the centre row - every px above it moves lean px to the left (0 = no lean).
  const lean = A.lean ?? 0;
  // Parts of the sweep that show: all of it, or all but the stretch behind her body.
  const hidden = s => !!A.hide && s > A.hide[0] && s < A.hide[1];
  const parts = (s0, s1) => !A.hide ? [[s0, s1]]
    : [[s0, Math.min(s1, A.hide[0])], [Math.max(s0, A.hide[1]), s1]].filter(([a, b]) => b - a > 0.004);
  const SPAN = A.ccw ? A.a1 - A.a0 : A.a0 - A.a1, dir = A.ccw ? 1 : -1;
  const meta = {
    name: 'Hero slash ' + name + ' arc',
    size: A.size ?? [384, 256], origin: A.origin ?? [160, 136],
    duration: 0.42 * T, fps: 60, loop: false, bg: 'dark',
    options: { seed: 7, palette: ['#123f50', '#159eaa', '#32e7da', '#dffff5'], accent: '#ff365c' }
  };
  const prof = s => {
    const pk = 1 - lead, x = s < pk ? 0.5 * s / pk : 0.5 + 0.5 * (s - pk) / lead;
    return Math.max(0, Math.sin(Math.PI * Math.min(1, Math.max(0, x)))) ** 1.2;
  };
  // point on the arc at progress s (0 trailing end, 1 head), radius r in sprite px, in art space
  const at = (s, r, dx = 0, dy = 0) => {
    const th = (A.a0 + dir * SPAN * s) * Math.PI / 180;
    const y = c[1] - Math.sin(th) * r * sq;
    return [(c[0] + Math.cos(th) * r - (c[1] - y) * lean - PIVOT[0]) * S + dx, (y - PIVOT[1]) * S + dy];
  };
  function band(p, s0, s1, r, width, color, alpha, dx = 0, dy = 0) {
    for (const [a, b] of parts(s0, s1)) bandPart(p, a, b, r, width, color, alpha, dx, dy);
  }
  function bandPart(p, s0, s1, r, width, color, alpha, dx = 0, dy = 0) {
    if (s1 - s0 < 0.004 || alpha <= 0) return;
    const steps = Math.max(12, Math.ceil(SPAN * (s1 - s0) / 2)), outer = [], inner = [];
    for (let j = 0; j <= steps; j++) {
      const s = s0 + (s1 - s0) * j / steps;
      outer.push(at(s, r, dx, dy));
      inner.push(at(s, r - width(s), dx, dy));
    }
    p.poly([...outer, ...inner.reverse()], color, alpha);
  }
  function crescent(p, tail, head, thin, keep, dash, cols) {
    for (let sy = Math.floor(c[1] - R * sq) - 1; sy <= Math.ceil(c[1] + R * sq) + 1; sy++) {
      const shift = (c[1] - (sy + 0.5)) * lean;
      for (let sx = Math.floor(c[0] - R - Math.max(0, shift)) - 1; sx <= Math.ceil(c[0] + R - Math.min(0, shift)) + 1; sx++) {
        const dx = sx + 0.5 + shift - c[0], dy = (c[1] - (sy + 0.5)) / sq, r = Math.hypot(dx, dy);
        if (r > R) continue;
        const th = Math.atan2(dy, dx) * 180 / Math.PI;
        const d = A.ccw ? ((th - A.a0) % 360 + 360) % 360 : ((A.a0 - th) % 360 + 360) % 360;
        if (d > SPAN) continue;
        const s = d / SPAN;
        if (s < tail || s > head || hidden(s)) continue;
        const thick = Math.max(0.9, W * prof(s) * thin) * Math.min(1, 0.3 + (head - s) / 0.04);
        const rel = (R - r) / thick;
        if (rel > 1) continue;
        if (dash && Math.floor(d / 6) % 3 === 2) continue;
        if (keep < 1 && hash(sx, sy, 3) > keep) continue;
        p.rect((sx - PIVOT[0]) * S, (sy - PIVOT[1]) * S, S, S, rel < 0.42 ? cols[0] : rel < 0.72 ? cols[1] : cols[2]);
      }
    }
  }
  function draw(p, t, o) {
    if (t < 0 || t >= meta.duration) return;
    const C = fit(o.palette, 4), red = hex(o.accent), white = hex('#ffffff'), cols = SMEAR.map(hex);
    const u = t / T;                                       // the strong strike's clock
    const head = ease(u / 0.06);
    const tail = u < 0.07 ? 0 : Math.min(0.55, (u - 0.07) * 2.2);
    const thin = u < 0.12 ? 1 : Math.max(0.12, 1 - (u - 0.12) / 0.1);
    const keep = u < 0.22 ? 1 : Math.max(0, 1 - (u - 0.22) / 0.2);
    const dash = u >= 0.2;
    const fade = Math.max(0, 1 - Math.max(0, u - 0.1) / 0.3);

    const jitter = Math.floor(t * 60) % 4 < 2 ? 3 : -2;
    const body = s => Math.max(0.8, W * prof(s) * thin) * Math.min(1, 0.35 + (head - s) / 0.05);
    band(p, tail, head, R + 1.5, s => body(s) * 0.35, red, fade * 0.7, jitter, -2);
    band(p, tail, head, R - 2, s => body(s) * 0.55, C[0], fade * 0.6, -2, 2);

    crescent(p, tail, head, thin, keep, dash, cols);

    band(p, tail, head, R + 0.5, s => Math.max(0.6, body(s) * 0.14), C[2], fade);
    band(p, tail, head, R, () => 0.5, C[3], fade);
    if (u < 0.07 && !hidden(head)) {
      const tip = at(head, R - 2);
      p.glow(tip[0], tip[1], 26 * k, C[2], 0.32 * (1 - u / 0.07));
    }

    const rng = new Rng(o.seed + 4242 + name.length * 31);
    for (let i = 0; i < 26; i++) {
      const s = rng.range(0.15, 1), speed = rng.range(30, 90) * k, delay = rng.range(0.01, 0.1) * T;
      if (t < delay || s > head + 0.02 || hidden(s)) continue;
      const life = Math.max(0, 1 - (t - delay) / (meta.duration - delay));
      const [x, y] = at(s, R - rng.range(0, 0.4) * body(s));
      const sgn = A.ccw ? -1 : 1;
      const fx = x + (t - delay) * speed * 1.6 / T, fy = y - sgn * (t - delay) * speed * 0.25 / T * (s < 0.6 ? 1 : -0.4);
      if (fy >= (FLOOR - PIVOT[1]) * S) continue;
      const w = rng.range(3, 10) * life;
      p.rect(Math.round(fx / 2) * 2, Math.round(fy / 2) * 2, Math.max(2, Math.round(w / 2) * 2), i % 5 === 0 ? 4 : 2, i % 3 === 0 ? red : C[2], life * life);
    }

    if (u >= 0.05 && u < 0.16) {
      const f = 1 - (u - 0.05) / 0.11, [x, y] = at(1 - lead * 0.9, R - 5);
      p.beam(x - 26 * k * f, y, x + 26 * k * f, y, 2, white, f);
      p.beam(x, y - 18 * k * f, x, y + 18 * k * f, 2, C[3], f);
      p.glow(x, y, 32 * k * f, red, 0.25 * f);
    }
  }
  return { meta, draw };
}
