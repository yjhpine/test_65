// Pure pose geometry for the SpriteForge pose editor. No DOM, no imports.
// Poses use the pose_to_dict shape; every function returns a NEW pose.
// Rules mirror spriteforge/gamepose.py.

export const FRONT_EVEN = 1.0;
export const GRIP2_RANGE = [-0.5, 0.8];
export const TWO_HAND_DEFAULT = -0.15;
export const LENGTH_WARN = 0.25;
export const MIN_SWORD = 2.0;
export const SWORD_LEN = 10;

export const BODY_LIMBS = [
  ["neck", "r_shoulder"], ["neck", "l_shoulder"],
  ["r_shoulder", "r_elbow"], ["r_elbow", "r_wrist"],
  ["l_shoulder", "l_elbow"], ["l_elbow", "l_wrist"],
  ["neck", "r_hip"], ["r_hip", "r_knee"], ["r_knee", "r_ankle"],
  ["neck", "l_hip"], ["l_hip", "l_knee"], ["l_knee", "l_ankle"],
];

export const FACE_POINTS = ["nose", "r_eye", "l_eye", "r_ear", "l_ear"];
export const HEAD_TURN_LIMIT = 60; // degrees from the trunk axis
const FACE = FACE_POINTS;
const PARENT = { elbow: "shoulder", wrist: "elbow", knee: "hip", ankle: "knee" };
const CHILD = { elbow: "wrist", knee: "ankle" };

const clone = (o) => structuredClone(o);
const dist = (a, b) => Math.hypot(a[0] - b[0], a[1] - b[1]);

export function limbLengths(points) {
  const out = {};
  for (const [a, b] of BODY_LIMBS) {
    if (points[a] && points[b]) out[`${a}-${b}`] = dist(points[a], points[b]);
  }
  return out;
}

export function hands(settings) {
  if (settings.sword_hand === "right") return ["r", "l"];
  if (settings.sword_hand === "left") return ["l", "r"];
  throw new Error(`settings: sword_hand must be 'right' or 'left', got ${settings.sword_hand}`);
}

export function frontFoot(points) {
  const dx = points.l_ankle[0] - points.r_ankle[0];
  if (dx > FRONT_EVEN) return "left";
  if (dx < -FRONT_EVEN) return "right";
  return "even";
}

// bend = sign of cross(target - root, elbow - root) (y down), like Python.
export function solveTwoBone(root, target, upper, lower, bend) {
  const [rx, ry] = root;
  const dx = target[0] - rx, dy = target[1] - ry;
  const d = Math.hypot(dx, dy);
  const [ux, uy] = d > 1e-9 ? [dx / d, dy / d] : [1, 0];
  const reach = upper + lower;
  if (d > reach) {
    return { elbow: [rx + ux * upper, ry + uy * upper], wrist: [rx + ux * reach, ry + uy * reach], reached: false };
  }
  const a = d > 1e-9 ? (upper * upper - lower * lower + d * d) / (2 * d) : upper;
  const h = Math.sqrt(Math.max(0, upper * upper - a * a)) * (bend >= 0 ? 1 : -1);
  return {
    elbow: [rx + ux * a - uy * h, ry + uy * a + ux * h],
    wrist: [target[0], target[1]],
    reached: true,
  };
}

function rotateAround(p, c, cos, sin) {
  const x = p[0] - c[0], y = p[1] - c[1];
  return [c[0] + x * cos - y * sin, c[1] + x * sin + y * cos];
}

// Rotate named points (and optionally the sword) about `c` by the angle from `from` to `to`.
function rotateGroup(pose, names, withSword, c, from, to) {
  const ang = Math.atan2(to[1] - c[1], to[0] - c[0]) - Math.atan2(from[1] - c[1], from[0] - c[0]);
  const cos = Math.cos(ang), sin = Math.sin(ang);
  for (const n of names) if (pose.points[n]) pose.points[n] = rotateAround(pose.points[n], c, cos, sin);
  if (withSword && pose.sword) pose.sword = pose.sword.map((p) => rotateAround(p, c, cos, sin));
  return { cos, sin };
}

// Free mode moves any existing point alone (neck and face points included); otherwise only limb joints move.
export function dragJoint(pose, joint, target, lengths, settings, { free = false } = {}) {
  const q = clone(pose);
  const m = /^([rl])_(shoulder|elbow|wrist|hip|knee|ankle)$/.exec(joint);
  if (!q.points[joint] || FACE_POINTS.includes(joint) || (!m && !free)) return q; // face points stay on the head
  const side = m?.[1], kind = m?.[2];
  const first = hands(settings)[0];
  const swordHand = !!m && side === first && (kind === "elbow" || kind === "wrist") && !!q.sword;
  if (free) {
    if (kind === "wrist" && swordHand) {
      const dx = target[0] - q.points[joint][0], dy = target[1] - q.points[joint][1];
      q.sword = q.sword.map((p) => [p[0] + dx, p[1] + dy]);
    }
    q.points[joint] = [target[0], target[1]];
    return followHands(q, settings, lengths).pose;
  }
  if (!PARENT[kind]) return q; // shoulders and hips move only when free
  const parent = `${side}_${PARENT[kind]}`;
  const root = q.points[parent];
  const old = q.points[joint];
  const len = lengths[`${parent}-${joint}`] ?? dist(root, old);
  const dx = target[0] - root[0], dy = target[1] - root[1];
  const d = Math.hypot(dx, dy);
  const [ux, uy] = d > 1e-9 ? [dx / d, dy / d] : [1, 0];
  const next = [root[0] + ux * len, root[1] + uy * len];
  if (dist(old, root) > 1e-9) {
    const carried = CHILD[kind] ? [`${side}_${CHILD[kind]}`] : [];
    rotateGroup(q, carried, swordHand, root, old, next);
  }
  q.points[joint] = next;
  if (swordHand) {
    // keep the grip exactly on the sword-hand wrist
    const w = q.points[`${first}_wrist`];
    const ddx = w[0] - q.sword[0][0], ddy = w[1] - q.sword[0][1];
    q.sword = [[w[0], w[1]], [q.sword[1][0] + ddx, q.sword[1][1] + ddy]];
  }
  return followHands(q, settings, lengths).pose;
}

export function moveBody(pose, dx, dy) {
  const q = clone(pose);
  for (const n of Object.keys(q.points)) q.points[n] = [q.points[n][0] + dx, q.points[n][1] + dy];
  q.head = [q.head[0] + dx, q.head[1] + dy, q.head[2], q.head[3]];
  if (q.sword) q.sword = q.sword.map((p) => [p[0] + dx, p[1] + dy]);
  return q;
}

export function tiltTorso(pose, target) {
  const q = clone(pose);
  const P = q.points;
  const hc = [(P.r_hip[0] + P.l_hip[0]) / 2, (P.r_hip[1] + P.l_hip[1]) / 2];
  if (dist(hc, target) < 1e-9 || dist(hc, P.neck) < 1e-9) return q;
  const names = ["neck", "r_shoulder", "r_elbow", "r_wrist", "l_shoulder", "l_elbow", "l_wrist", ...FACE];
  const { cos, sin } = rotateGroup(q, names, true, hc, P.neck, target);
  const h = rotateAround([q.head[0], q.head[1]], hc, cos, sin);
  q.head = [h[0], h[1], q.head[2], q.head[3]];
  return q;
}

export function moveHead(pose, target) {
  const q = clone(pose);
  const dx = target[0] - q.head[0], dy = target[1] - q.head[1];
  q.head = [target[0], target[1], q.head[2], q.head[3]];
  for (const n of FACE) if (q.points[n]) q.points[n] = [q.points[n][0] + dx, q.points[n][1] + dy];
  return q;
}

const hipCentre = (P) => [(P.r_hip[0] + P.l_hip[0]) / 2, (P.r_hip[1] + P.l_hip[1]) / 2];
const wrapAngle = (a) => Math.atan2(Math.sin(a), Math.cos(a));

// Signed degrees from the trunk axis (hip centre -> neck) to (neck -> head centre); clockwise on screen is +.
export function headAngle(pose) {
  const P = pose.points, hc = hipCentre(P);
  const trunk = Math.atan2(P.neck[1] - hc[1], P.neck[0] - hc[0]);
  const head = Math.atan2(pose.head[1] - P.neck[1], pose.head[0] - P.neck[0]);
  return (wrapAngle(head - trunk) * 180) / Math.PI;
}

// Turn the head about the neck so it points at `target`, limited to +-HEAD_TURN_LIMIT from the trunk axis.
// The head centre and the face points rotate together; nothing else moves.
export function rotateHead(pose, target) {
  const q = clone(pose);
  const P = q.points, n = P.neck, hc = hipCentre(P);
  if (dist(n, target) < 1e-9 || dist(n, [q.head[0], q.head[1]]) < 1e-9) return q;
  const trunk = Math.atan2(n[1] - hc[1], n[0] - hc[0]);
  const lim = (HEAD_TURN_LIMIT * Math.PI) / 180;
  const want = Math.max(-lim, Math.min(lim, wrapAngle(Math.atan2(target[1] - n[1], target[0] - n[0]) - trunk)));
  const cur = Math.atan2(q.head[1] - n[1], q.head[0] - n[0]);
  const d = trunk + want - cur, cos = Math.cos(d), sin = Math.sin(d);
  const h = rotateAround([q.head[0], q.head[1]], n, cos, sin);
  q.head = [h[0], h[1], q.head[2], q.head[3]];
  for (const f of FACE_POINTS) if (P[f]) P[f] = rotateAround(P[f], n, cos, sin);
  return q;
}

// Ring around the head with a knob on the side away from the neck.
export function headGizmo(pose) {
  const [cx, cy, rx, ry] = pose.head, n = pose.points.neck;
  const radius = Math.max(rx, ry) + 1.2;
  const d = Math.hypot(cx - n[0], cy - n[1]);
  const [ux, uy] = d > 1e-9 ? [(cx - n[0]) / d, (cy - n[1]) / d] : [0, -1];
  return { center: [cx, cy], radius, knob: [cx + ux * radius, cy + uy * radius] };
}

export function resizeHead(pose, corner) {
  const q = clone(pose);
  q.head = [q.head[0], q.head[1],
    Math.max(1, Math.abs(corner[0] - q.head[0])), Math.max(1, Math.abs(corner[1] - q.head[1]))];
  return q;
}

export function swapLegs(pose) {
  const q = clone(pose);
  for (const part of ["hip", "knee", "ankle"]) {
    const r = `r_${part}`, l = `l_${part}`;
    const tmp = q.points[r];
    q.points[r] = q.points[l];
    q.points[l] = tmp;
  }
  return q;
}

export function setSword(pose, on, settings) {
  const q = clone(pose);
  if (!on) {
    q.sword = null; q.sword_grip = "one"; q.grip2 = null;
    return q;
  }
  const w = q.points[`${hands(settings)[0]}_wrist`];
  q.sword = [[w[0], w[1]], [w[0] + SWORD_LEN, w[1]]];
  return q;
}

export function dragSwordTip(pose, target, settings, lengths) {
  const q = clone(pose);
  if (!q.sword) return q;
  const g = q.points[`${hands(settings)[0]}_wrist`];
  let vx = target[0] - g[0], vy = target[1] - g[1];
  const d = Math.hypot(vx, vy);
  if (d < MIN_SWORD) {
    [vx, vy] = d > 1e-9 ? [(vx / d) * MIN_SWORD, (vy / d) * MIN_SWORD] : [MIN_SWORD, 0];
  }
  q.sword = [[g[0], g[1]], [g[0] + vx, g[1] + vy]];
  return followHands(q, settings, lengths).pose;
}

export function setTwoHand(pose, on, settings, lengths) {
  const q = clone(pose);
  if (!on) {
    q.sword_grip = "one"; q.grip2 = null;
    return q;
  }
  if (!q.sword) return q;
  q.sword_grip = "two";
  q.grip2 = TWO_HAND_DEFAULT;
  return followHands(q, settings, lengths).pose;
}

export function slideSecondHand(pose, target, settings, lengths) {
  const q = clone(pose);
  if (!q.sword || q.sword_grip !== "two") return q;
  const [g, t] = q.sword;
  const ax = t[0] - g[0], ay = t[1] - g[1];
  const len2 = ax * ax + ay * ay;
  if (len2 < 1e-12) return q;
  const s = ((target[0] - g[0]) * ax + (target[1] - g[1]) * ay) / len2;
  q.grip2 = Math.min(GRIP2_RANGE[1], Math.max(GRIP2_RANGE[0], s));
  return followHands(q, settings, lengths).pose;
}

export function followHands(pose, settings, lengths) {
  const q = clone(pose);
  if (!q.sword || q.sword_grip !== "two") return { pose: q, reached: true };
  const second = hands(settings)[1];
  const [g, t] = q.sword;
  const grip2 = q.grip2 ?? TWO_HAND_DEFAULT;
  const target = [g[0] + grip2 * (t[0] - g[0]), g[1] + grip2 * (t[1] - g[1])];
  const sh = q.points[`${second}_shoulder`], el = q.points[`${second}_elbow`];
  const upper = lengths[`${second}_shoulder-${second}_elbow`] ?? dist(sh, el);
  const lower = lengths[`${second}_elbow-${second}_wrist`] ?? dist(el, q.points[`${second}_wrist`]);
  const cross = (target[0] - sh[0]) * (el[1] - sh[1]) - (target[1] - sh[1]) * (el[0] - sh[0]);
  const r = solveTwoBone(sh, target, upper, lower, cross >= 0 ? 1 : -1);
  q.points[`${second}_elbow`] = r.elbow;
  q.points[`${second}_wrist`] = r.wrist;
  return { pose: q, reached: r.reached };
}

// Body outline sizes in cells, read off the chibi side view (data/pose_refs/game_combo/turnaround.png).
// Display reference for the editor only; it never reaches the stored pose or the guide.
export const OUTLINE = {
  chestHalf: 3.0, hemHalf: 3.2, hemBelowHip: 2.0, // hoodie trapezoid, neck -> hip centre axis
  upperArm: 2.4, foreArm: 2.2, handR: 0.8, // sleeves and hand circle
  thigh: 2.3, shin: 1.6, // shorts and sock
  shoe: { x0: -0.8, x1: 2.4, y0: -0.3, y1: 1.4 }, // box in front of (+x) the ankle
};

// Shapes (cells): {type:"capsule", a, b, w} | {type:"ellipse", c, rx, ry} | {type:"poly", pts}.
export function bodyOutline(pose, settings) { // eslint-disable-line no-unused-vars
  const O = OUTLINE, P = pose.points, out = [];
  const [hx, hy, rx, ry] = pose.head;
  out.push({ type: "ellipse", c: [hx, hy], rx, ry });
  if (P.neck && P.r_hip && P.l_hip) {
    const hc = [(P.r_hip[0] + P.l_hip[0]) / 2, (P.r_hip[1] + P.l_hip[1]) / 2];
    const d = dist(P.neck, hc);
    const [ux, uy] = d > 1e-9 ? [(hc[0] - P.neck[0]) / d, (hc[1] - P.neck[1]) / d] : [0, 1];
    const [nx, ny] = [-uy, ux];
    const hem = [hc[0] + ux * O.hemBelowHip, hc[1] + uy * O.hemBelowHip];
    out.push({ type: "poly", pts: [
      [P.neck[0] + nx * O.chestHalf, P.neck[1] + ny * O.chestHalf],
      [P.neck[0] - nx * O.chestHalf, P.neck[1] - ny * O.chestHalf],
      [hem[0] - nx * O.hemHalf, hem[1] - ny * O.hemHalf],
      [hem[0] + nx * O.hemHalf, hem[1] + ny * O.hemHalf],
    ] });
  }
  const cap = (a, b, w) => {
    if (P[a] && P[b]) out.push({ type: "capsule", a: [...P[a]], b: [...P[b]], w });
  };
  for (const s of ["r", "l"]) {
    cap(`${s}_shoulder`, `${s}_elbow`, O.upperArm);
    cap(`${s}_elbow`, `${s}_wrist`, O.foreArm);
  }
  for (const s of ["r", "l"]) if (P[`${s}_wrist`]) out.push({ type: "ellipse", c: [...P[`${s}_wrist`]], rx: O.handR, ry: O.handR });
  for (const s of ["r", "l"]) {
    cap(`${s}_hip`, `${s}_knee`, O.thigh);
    cap(`${s}_knee`, `${s}_ankle`, O.shin);
  }
  for (const s of ["r", "l"]) {
    const a = P[`${s}_ankle`];
    if (!a) continue;
    const { x0, x1, y0, y1 } = O.shoe;
    out.push({ type: "poly", pts: [[a[0] + x0, a[1] + y0], [a[0] + x1, a[1] + y0], [a[0] + x1, a[1] + y1], [a[0] + x0, a[1] + y1]] });
  }
  return out;
}
