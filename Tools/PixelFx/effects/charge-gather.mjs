// The strong strike's charge (2026-11-30, user: "모으는 동안 기를 모으는 vfx ... 글리치 색상 기운이 몸으로 모이다가 차징 완료시
// 글리치 색상으로 테두리가 빛나는 느낌"). Teal and red glitch energy is drawn in from around the hero and swallowed by her
// body; a broken ring tightens onto her outline as the charge fills. The outline glow at full charge is the sprite shader's,
// not this effect. Presentation only: no charge or damage rules.
//
// Played by charge progress, not by time: frame = floor(gather * frames), gather 0 when the charge first shows and 1 when
// releasing would strike. So it fits any charge time.
//
// Space: the origin is the hero sprite's pivot (x 65.5, y 100 from the top of its 128 px frame, 20 px above the soles),
// 2 art pixels per sprite pixel (import at 48 PPU next to the 24 PPU hero) like hero-slash-strong, so every cell sits on
// the hero's own pixel grid. x right, y down.
import { hex, fit, Rng } from '../core.mjs';

const BODY = { cx: 0, cy: 0, rx: 10, ry: 20.5 };   // her silhouette (as wide as the hair), in sprite px from the pivot
export const meta = {
  name: 'Charge gather',
  size: [192, 176], origin: [96, 88],
  duration: 0.3, fps: 60, loop: false, bg: 'dark',
  options: { seed: 11, palette: ['#123f50', '#159eaa', '#32e7da', '#dffff5'], accent: '#ff365c', accentLight: '#ffb3c1' }
};

const hash = (x, y, k) => { let h = (x * 374761393 + y * 668265263 + k * 1442695041) | 0; h = (h ^ (h >>> 13)) * 1274126177; return ((h ^ (h >>> 16)) >>> 0) / 4294967296; };
const clamp01 = x => Math.min(1, Math.max(0, x));

// One sprite pixel: column cx is centred on x, row cy spans y .. y + 1 (the pivot is a column centre and a row edge).
function cell(p, x, y, c, a = 1) {
  const cx = Math.round(x), cy = Math.floor(y);
  // never over her: energy that reached the silhouette is gone into her
  const ex = (cx - BODY.cx) / BODY.rx, ey = (cy + 0.5 - BODY.cy) / BODY.ry;
  if (ex * ex + ey * ey < 1) return;
  p.rect(2 * cx - 1, 2 * cy, 2, 2, c, a);
}

// A 1 px streak on the sprite grid from (x0, y0) to (x1, y1), the head end bright.
function streak(p, x0, y0, x1, y1, tailColor, headColor) {
  const n = Math.max(1, Math.ceil(Math.max(Math.abs(x1 - x0), Math.abs(y1 - y0))));
  for (let j = 0; j <= n; j++) {
    const u = j / n;
    cell(p, x0 + (x1 - x0) * u, y0 + (y1 - y0) * u, j === n ? headColor : tailColor);
  }
}

export function draw(p, t, o) {
  if (t < 0 || t > meta.duration + 1e-6) return;            // the last frame is the full charge (gather 1)
  const g = Math.min(1, t / meta.duration), frame = Math.round(t * meta.fps);
  const C = fit(o.palette, 4), red = hex(o.accent), redLight = hex(o.accentLight);

  // No light pool over her: it washed out her colours. The glow at full charge is her outline (the sprite shader).

  // energy drawn in: each mote starts out at its own time, spirals in and speeds up, gone when it reaches her
  const rng = new Rng(o.seed);
  for (let i = 0; i < 34; i++) {
    const theta = i * 2.39996 + rng.range(-0.25, 0.25);
    const r0 = rng.range(30, 44), sw = (i % 2 ? 1 : -1) * rng.range(0.35, 0.75);
    const start = rng.range(0, 0.5), end = rng.range(0.82, 1.02);
    const u = (g - start) / (end - start);
    if (u < 0 || u >= 1) continue;
    const pos = v => {
      const e = v * v, a = theta + sw * v;                     // slow far out, fast at the end
      const rx = BODY.rx + (r0 - BODY.rx) * (1 - e), ry = BODY.ry + (r0 * 0.78 - BODY.ry) * (1 - e);
      return [BODY.cx + Math.cos(a) * rx, BODY.cy + Math.sin(a) * ry];
    };
    let [x, y] = pos(u);
    let [bx, by] = pos(Math.max(0, u - 0.05 - 0.15 * u));      // the trail stretches as it speeds up ...
    const len = Math.hypot(x - bx, y - by), most = 2 + 4 * u;   // ... but never into a spike across her
    if (len > most) { bx = x + (bx - x) * most / len; by = y + (by - y) * most / len; }
    // a glitch tear: now and then a mote jumps sideways for a frame
    const tear = i % 4 === 0 && hash(frame, i, 5) < 0.3 ? (hash(frame, i, 6) < 0.5 ? -2 : 2) : 0;
    x += tear;
    const isRed = i % 3 === 0;
    const base = isRed ? red : C[2], head = isRed ? redLight : C[3];
    if (u < 0.12) { cell(p, x, y, base); continue; }            // just appeared: a single speck
    streak(p, bx + tear, by, x, y, base, head);
    if (i % 5 === 1) cell(p, x + (isRed ? 1 : -1), y, isRed ? C[2] : red);   // a split colour fringe on some heads
  }

  // a broken ring that tightens onto her outline over the second half, teal with torn red pieces
  if (g >= 0.45) {
    const k = clamp01((g - 0.45) / 0.55), shrink = 1 - k * k * (3 - 2 * k);
    const rx = BODY.rx + 1 + 13 * shrink, ry = BODY.ry + 1 + 9 * shrink;
    const steps = Math.ceil(Math.PI * (rx + ry));
    const keep = 0.5 + 0.45 * k;
    for (let j = 0; j < steps; j++) {
      const a = j / steps * Math.PI * 2;
      const seg = Math.floor(j / 4);
      if (hash(seg, frame >> 1, 9) > keep) continue;
      const shift = hash(seg, frame, 10) < 0.12 ? 2 : 0;         // a few pieces slip sideways
      const color = hash(seg, 0, 11) < 0.28 ? red : j % 7 === 0 ? C[3] : C[2];
      cell(p, BODY.cx + Math.cos(a) * rx + shift, BODY.cy + Math.sin(a) * ry, color);
    }
  }

  // the last frames: short ticks snapping onto her edge, so the fill reads as done
  if (g >= 0.82) {
    const f = (g - 0.82) / 0.18;
    for (let j = 0; j < 6; j++) {
      const a = j / 6 * Math.PI * 2 + 0.3;
      const ex = BODY.cx + Math.cos(a) * (BODY.rx + 1.5), ey = BODY.cy + Math.sin(a) * (BODY.ry + 1.5);
      const len = 2 * (1 - f) + 1;
      streak(p, ex + Math.cos(a) * len, ey + Math.sin(a) * len * 0.8, ex, ey, j % 3 === 0 ? red : C[2], C[3]);
    }
  }
}
