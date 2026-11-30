import test from "node:test";
import assert from "node:assert/strict";
import * as G from "../web/pose_geom.js";

const S = { near: "r", sword_hand: "right", canvas: 64 };
const stand = () => ({ grounded: true, text: "standing", head: [33, 34.6, 6, 6.6], sword: null,
  sword_layer: "front", edge_flip: false, sword_grip: "one", grip2: null,
  points: { nose: [38, 35.5], neck: [32, 41.5], r_shoulder: [32.5, 42.5], r_elbow: [33, 46.5], r_wrist: [33.5, 50],
    l_shoulder: [31.5, 42.5], l_elbow: [31, 46.5], l_wrist: [31, 50], r_hip: [32.5, 50], r_knee: [33, 54.5],
    r_ankle: [33, 58.5], l_hip: [31.5, 50], l_knee: [31, 54.5], l_ankle: [31, 58.5] } });
const close = (a, b, eps = 1e-6) => assert.ok(Math.abs(a - b) < eps, `${a} vs ${b}`);
const dist = (a, b) => Math.hypot(a[0] - b[0], a[1] - b[1]);

test("dragging a knee keeps thigh and shin lengths and carries the ankle", () => {
  const p = stand(), L = G.limbLengths(p.points);
  const q = G.dragJoint(p, "r_knee", [37, 53], L, S);
  close(dist(q.points.r_hip, q.points.r_knee), L["r_hip-r_knee"]);
  close(dist(q.points.r_knee, q.points.r_ankle), L["r_knee-r_ankle"]);
  assert.notDeepEqual(q.points.r_ankle, p.points.r_ankle);
  assert.deepEqual(p.points.r_knee, [33, 54.5]);
});

test("free mode moves only the dragged joint", () => {
  const p = stand(), q = G.dragJoint(p, "r_knee", [37, 53], G.limbLengths(p.points), S, { free: true });
  assert.deepEqual(q.points.r_knee, [37, 53]); assert.deepEqual(q.points.r_ankle, p.points.r_ankle);
});

test("swapping legs twice is identity and flips the front foot", () => {
  const p = stand(); p.points.l_ankle = [36, 58.5];
  assert.equal(G.frontFoot(p.points), "left");
  assert.equal(G.frontFoot(G.swapLegs(p).points), "right");
  assert.deepEqual(G.swapLegs(G.swapLegs(p)), p);
});

test("two-bone IK matches the Python convention", () => {
  const r = G.solveTwoBone([0, 0], [3, 0], 2, 2, 1);
  close(r.elbow[0], 1.5); close(r.elbow[1], Math.sqrt(1.75)); assert.equal(r.reached, true);
  const far = G.solveTwoBone([0, 0], [9, 0], 2, 2, 1);
  assert.deepEqual(far.wrist, [4, 0]); assert.equal(far.reached, false);
});

test("two hands: second wrist sits on the axis and slides within range", () => {
  const L = G.limbLengths(stand().points);
  let p = G.setTwoHand(G.setSword(stand(), true, S), true, S, L);
  const [g, t] = p.sword;
  close(p.points.l_wrist[0], g[0] + G.TWO_HAND_DEFAULT * (t[0] - g[0]));
  p = G.slideSecondHand(p, [200, g[1]], S, L);
  assert.equal(p.grip2, G.GRIP2_RANGE[1]);
});

test("tilting the torso keeps hips and legs and the neck distance", () => {
  const p = stand(), q = G.tiltTorso(p, [36, 42]);
  assert.deepEqual(q.points.r_hip, p.points.r_hip); assert.deepEqual(q.points.l_ankle, p.points.l_ankle);
  const hc = [(p.points.r_hip[0] + p.points.l_hip[0]) / 2, (p.points.r_hip[1] + p.points.l_hip[1]) / 2];
  close(dist(q.points.neck, hc), dist(p.points.neck, hc));
});

test("dragging the sword-hand wrist carries the sword", () => {
  const L = G.limbLengths(stand().points);
  const p = G.setSword(stand(), true, S), q = G.dragJoint(p, "r_wrist", [36, 48], L, S);
  assert.deepEqual(q.sword[0], q.points.r_wrist);
  close(dist(q.sword[0], q.sword[1]), dist(p.sword[0], p.sword[1]));
});

test("free mode moves the neck alone; normal mode leaves it; face points never move alone", () => {
  const p = stand(), L = G.limbLengths(p.points);
  const q = G.dragJoint(p, "neck", [33, 40], L, S, { free: true });
  assert.deepEqual(q.points.neck, [33, 40]); assert.deepEqual(q.points.r_shoulder, p.points.r_shoulder);
  assert.deepEqual(G.dragJoint(p, "nose", [39, 36], L, S, { free: true }).points.nose, p.points.nose);
  assert.deepEqual(G.dragJoint(p, "neck", [33, 40], L, S), p);
});

test("bodyOutline gives head, torso, sleeves, hands, legs and shoes", () => {
  const p = stand(), o = G.bodyOutline(p, S);
  const n = (t) => o.filter((s) => s.type === t).length;
  assert.equal(o.length, 14);
  assert.equal(n("ellipse"), 3); // head + two hands
  assert.equal(n("poly"), 3); // torso + two shoes
  assert.equal(n("capsule"), 8); // four sleeve parts + four leg parts
  assert.deepEqual(o[0], { type: "ellipse", c: [33, 34.6], rx: 6, ry: 6.6 });
});

test("bodyOutline limbs end on the joints and the hem covers the hips", () => {
  const p = stand(), o = G.bodyOutline(p, S), caps = o.filter((s) => s.type === "capsule");
  const has = (a, b) => caps.some((c) => dist(c.a, a) < 1e-9 && dist(c.b, b) < 1e-9);
  const P = p.points;
  for (const s of ["r", "l"]) {
    assert.ok(has(P[`${s}_shoulder`], P[`${s}_elbow`])); assert.ok(has(P[`${s}_elbow`], P[`${s}_wrist`]));
    assert.ok(has(P[`${s}_hip`], P[`${s}_knee`])); assert.ok(has(P[`${s}_knee`], P[`${s}_ankle`]));
  }
  const torso = o.find((s) => s.type === "poly");
  const hipY = (P.r_hip[1] + P.l_hip[1]) / 2;
  assert.ok(Math.max(...torso.pts.map((q) => q[1])) >= hipY + 2.0 - 1e-9);
});

test("bodyOutline follows moveBody and leaves the pose alone", () => {
  const p = stand(), before = structuredClone(p);
  const a = G.bodyOutline(p, S), b = G.bodyOutline(G.moveBody(p, 3, 0), S);
  assert.deepEqual(p, before);
  const flat = (o) => o.flatMap((s) => (s.type === "capsule" ? [s.a, s.b] : s.type === "ellipse" ? [s.c] : s.pts));
  const fa = flat(a), fb = flat(b);
  assert.equal(fa.length, fb.length);
  fa.forEach((q, i) => { close(fb[i][0], q[0] + 3); close(fb[i][1], q[1]); });
});

const withFace = () => {
  const p = stand();
  p.points.r_eye = [36, 33.5]; p.points.l_eye = [34.5, 33.5];
  p.points.r_ear = [31.5, 34.5]; p.points.l_ear = [30.5, 34.5];
  return p;
};
const ang = (c, p) => Math.atan2(p[1] - c[1], p[0] - c[0]);
const wrap = (a) => Math.atan2(Math.sin(a), Math.cos(a));

test("rotateHead turns head centre and face points about the neck by the same angle", () => {
  const p = withFace(), before = structuredClone(p);
  const neck = p.points.neck;
  const q = G.rotateHead(p, [neck[0] + 4, neck[1] - 6]);
  assert.deepEqual(p, before);
  const head = (r) => [r.head[0], r.head[1]];
  const dAng = wrap(ang(neck, head(q)) - ang(neck, head(p)));
  assert.ok(Math.abs(dAng) > 0.05);
  close(dist(neck, head(q)), dist(neck, head(p)));
  for (const n of G.FACE_POINTS) {
    close(dist(neck, q.points[n]), dist(neck, p.points[n]));
    close(wrap(ang(neck, q.points[n]) - ang(neck, p.points[n])), dAng);
  }
  assert.deepEqual(q.head.slice(2), p.head.slice(2));
  for (const n of Object.keys(p.points)) {
    if (!G.FACE_POINTS.includes(n)) assert.deepEqual(q.points[n], p.points[n]);
  }
  assert.deepEqual(q.sword, p.sword);
});

test("rotateHead clamps to +-60 degrees from the trunk axis, both ways", () => {
  const p = withFace(), neck = p.points.neck;
  const right = G.rotateHead(p, [neck[0] + 10, neck[1]]);
  const left = G.rotateHead(p, [neck[0] - 10, neck[1]]);
  close(G.headAngle(right), 60);
  close(G.headAngle(left), -60);
});

test("the head limit is relative to the tilted trunk axis", () => {
  const p = withFace(), hip = [32, 50];
  const t = G.tiltTorso(p, [hip[0] + 8.5 * Math.sin(Math.PI / 6), hip[1] - 8.5 * Math.cos(Math.PI / 6)]);
  const neck = t.points.neck;
  const trunk = ang(hip, neck);
  const far = G.rotateHead(t, [neck[0] + 10 * Math.cos(trunk + Math.PI / 2), neck[1] + 10 * Math.sin(trunk + Math.PI / 2)]);
  close(G.headAngle(far), 60);
  const other = G.rotateHead(t, [neck[0] + 10 * Math.cos(trunk - Math.PI / 2), neck[1] + 10 * Math.sin(trunk - Math.PI / 2)]);
  close(G.headAngle(other), -60);
});

test("face points cannot be dragged on their own", () => {
  const p = withFace(), L = G.limbLengths(p.points);
  assert.deepEqual(G.dragJoint(p, "nose", [40, 30], L, S), p);
  assert.deepEqual(G.dragJoint(p, "r_eye", [40, 30], L, S, { free: true }), p);
});

test("headGizmo knob sits on the ring toward the head from the neck", () => {
  const p = withFace(), g = G.headGizmo(p), neck = p.points.neck;
  assert.deepEqual(g.center, [p.head[0], p.head[1]]);
  close(g.radius, Math.max(p.head[2], p.head[3]) + 1.2);
  close(dist(g.center, g.knob), g.radius);
  close(wrap(ang(g.center, g.knob) - ang(neck, g.center)), 0);
});
