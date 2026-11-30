// SpriteForge pose editor: the in-node canvas of the SpriteForgePoseEditor node.
// This file only draws, handles events, widgets and fetches; every pose change goes through pose_geom.js.
// The pose lives in the node's hidden pose_json widget, so it is saved and reopened with the workflow.
// Game poses face right: r_* is the side towards the viewer (bright, on top), l_* the far side (dark, below).
import { app } from "../../scripts/app.js";
import { api } from "../../scripts/api.js";
import * as G from "./pose_geom.js";

const NODE = "SpriteForgePoseEditor";
const ROUTE = "/spriteforge/poses";
const CANVAS_PX = 360;
const ROW_H = 26;
const ROWS = 4;
const MARGIN = 6;
const EDITOR_H = ROWS * ROW_H + CANVAS_PX + 2 * MARGIN;
const NODE_W = 380;
const HANDLE_R = 4.5;
const HIT_R = 9; // CSS px around a handle that still grabs it
// Used until GET /spriteforge/poses answers with the game set's settings.
const FALLBACK_SETTINGS = { canvas: 64, scale: 16, height_px: 32, ground_y: 60, center_x: 32, near: "r", sword_hand: "right" };

const C = {
  bg: "#16181c", grid: "#262a30", grid8: "#414852",
  ground: "#4caf50", headTop: "#c79a3a", text: "#e6e6e6", dim: "#9aa0a6",
  near: { torso: "#e6e6e6", arm: "#ffd166", leg: "#7fd1ff", other: "#e6e6e6" },
  far: { torso: "#5f636a", arm: "#8a7334", leg: "#2f6b8f", other: "#7a7e85" },
  face: "#8c8c8c", head: "#c8c8c8", sword: "#dcdcd0", grip2: "#7cf0c8",
  bodyFill: "#2b3442", bodyEdge: "#9aa6b8",
  warn: "#ff8c1a", miss: "#ff3b3b", hot: "#ffffff",
};
const STATUS_COLOR = { info: "var(--descrip-text, #999)", ok: "#8fd88f", warn: "#ffc46b", error: "#ff7a7a" };
const FOOT_NAME = { left: "왼발", right: "오른발", even: "나란히" };
const PART_NAME = { shoulder: "어깨", elbow: "팔꿈치", wrist: "손목", hip: "엉덩이", knee: "무릎", ankle: "발목", eye: "눈", ear: "귀" };
const POINT_NAME = { neck: "목", nose: "코" };
const KIND_NAME = { body: "몸 전체 이동", tilt: "상체 기울기", head: "머리 위치", turn: "머리 회전(목 축, ±60°)", headSize: "머리 크기", tip: "칼끝",
  grip2: "두 번째 손 (칼 축 위에서만)" };
const LIMB_JOINTS = ["wrist", "elbow", "ankle", "knee"];
const FREE_POINTS = ["neck", "r_shoulder", "l_shoulder", "r_hip", "l_hip"]; // face points are locked to the head
const FACE_LINES = [["neck", "nose"], ["nose", "r_eye"], ["r_eye", "r_ear"], ["nose", "l_eye"], ["l_eye", "l_ear"]];
const BODY_POINTS = [...new Set(G.BODY_LIMBS.flat())];

const CSS = `
.sfpe{display:flex;flex-direction:column;width:100%;height:100%;box-sizing:border-box;overflow:hidden;
  font:12px sans-serif;color:var(--input-text,#ddd);user-select:none}
.sfpe-row{display:flex;align-items:center;gap:6px;height:${ROW_H}px;flex:none;white-space:nowrap;overflow:hidden}
.sfpe button,.sfpe select{height:22px;font:12px sans-serif;color:inherit;background:var(--comfy-input-bg,#222);
  border:1px solid var(--border-color,#555);border-radius:4px}
.sfpe button{padding:0 8px;cursor:pointer}
.sfpe select{flex:1;min-width:0}
.sfpe label{display:flex;align-items:center;gap:2px;cursor:pointer}
.sfpe button:disabled,.sfpe label.off{opacity:.4;cursor:default}
.sfpe-status{display:block;line-height:${ROW_H}px;overflow:hidden;text-overflow:ellipsis}
.sfpe-stage{flex:none;height:${CANVAS_PX}px;display:flex;justify-content:center}
.sfpe canvas{display:block;touch-action:none}
`;

function addStyle() {
  if (document.getElementById("sfpe-style")) return;
  const s = document.createElement("style");
  s.id = "sfpe-style";
  s.textContent = CSS;
  document.head.append(s);
}

function el(tag, props = {}) {
  return Object.assign(document.createElement(tag), props);
}

// pose_json text -> pose object, or null when it cannot be drawn.
function readPose(text) {
  let p;
  try {
    p = JSON.parse(text);
  } catch {
    return null;
  }
  const point = (v) => Array.isArray(v) && v.length === 2 && v.every(Number.isFinite);
  if (!p || typeof p !== "object" || !p.points || typeof p.points !== "object") return null;
  if (!BODY_POINTS.every((k) => point(p.points[k]))) return null;
  if (!Array.isArray(p.head) || p.head.length !== 4 || !p.head.every(Number.isFinite)) return null;
  return p;
}

const limbSide = (a, b) => (a.startsWith("l_") || b.startsWith("l_") ? "l" : "r");
const limbPart = (a, b) => (a === "neck" ? "torso" : /shoulder|elbow|wrist/.test(b) ? "arm" : "leg");
const pointPart = (id) => (/shoulder|elbow|wrist/.test(id) ? "arm" : /hip|knee|ankle/.test(id) ? "leg" : "other");

class PoseEditor {
  constructor(node) {
    this.node = node;
    this.settings = { ...FALLBACK_SETTINGS };
    this.lengths = {};
    this.presets = [];
    this.pose = null;
    this.free = false;
    this.outline = true; // editor display only, never stored in pose_json
    this.drag = null;
    this.hover = null;
    this.side = CANVAS_PX;
    addStyle();
    this.buildDom();
    this.hideWidget("pose_json");
    this.domWidget = node.addDOMWidget("pose_editor", "sf_pose_editor", this.root, {
      serialize: false, hideOnZoom: false, margin: MARGIN,
      getMinHeight: () => EDITOR_H, getMaxHeight: () => EDITOR_H,
    });
    this.domWidget.serialize = false;
    this.resizer = new ResizeObserver(() => this.fit());
    this.resizer.observe(this.root);
    this.loadFromWidget();
    this.refresh();
  }

  // ---- widgets ----
  widget(name) {
    return this.node.widgets?.find((w) => w.name === name);
  }

  setWidget(name, value) {
    const w = this.widget(name);
    if (w) w.value = value;
  }

  hideWidget(name) {
    const w = this.widget(name);
    if (!w) return;
    w.hidden = true; // litegraph layout and drawing skip hidden widgets
    if (w.options) w.options.hidden = true; // Vue node rendering reads options.hidden
    w.computeSize = () => [0, -4]; // older frontends: zero height
  }

  loadFromWidget() {
    this.pose = readPose(this.widget("pose_json")?.value);
    if (!this.pose) this.status("pose_json을 읽을 수 없습니다. 프리셋을 불러오세요", "error");
    this.sync();
    this.draw();
  }

  writeWidget() {
    const w = this.widget("pose_json");
    if (!w || !this.pose) return;
    const text = this.widget("text")?.value;
    if (typeof text === "string") this.pose = { ...this.pose, text };
    w.value = JSON.stringify(this.pose);
    this.node.setDirtyCanvas?.(true, true);
  }

  // Every edit lands here: keep the pose inside the canvas, store it, redraw.
  setPose(next) {
    if (!next || !this.inside(next)) return false;
    this.pose = next;
    this.writeWidget();
    this.sync();
    this.draw();
    return true;
  }

  change(next) {
    if (!this.pose) return;
    if (!this.setPose(next)) {
      this.sync();
      this.status(`점이 칸(0..${this.settings.canvas}) 밖으로 나가서 바꾸지 않았습니다`, "warn");
    }
  }

  inside(pose) {
    const c = this.settings.canvas;
    const ok = (p) => p[0] >= 0 && p[0] <= c && p[1] >= 0 && p[1] <= c;
    return Object.values(pose.points).every(ok) && (!pose.sword || ok(pose.sword[1]));
  }

  // ---- toolbar ----
  buildDom() {
    const root = el("div", { className: "sfpe" });
    const row = () => el("div", { className: "sfpe-row" });
    const button = (text, onClick) => {
      const b = el("button", { type: "button", textContent: text });
      b.addEventListener("click", onClick);
      return b;
    };
    this.boxes = {};
    this.labels = {};
    const check = (key, text, onChange) => {
      const label = el("label");
      const box = el("input", { type: "checkbox" });
      box.addEventListener("change", () => onChange(box.checked));
      label.append(box, text);
      this.boxes[key] = box;
      this.labels[key] = label;
      return label;
    };

    this.select = el("select", { title: "기본 세트와 사용자 저장 프리셋" });
    this.loadBtn = button("불러오기", () => this.loadPreset());
    this.saveBtn = button("저장", () => this.save());
    this.saveBtn.title = "name 칸의 이름으로 사용자 프리셋에 저장 (g_가 붙는다)";
    const r1 = row();
    r1.append(this.select, this.loadBtn, this.saveBtn);

    this.swapBtn = button("다리 바꾸기", () => this.change(G.swapLegs(this.pose)));
    const S = () => this.settings;
    const r2 = row();
    r2.append(this.swapBtn,
      check("noSword", "칼 없음", (on) => this.change(G.setSword(this.pose, !on, S()))),
      check("back", "칼 뒤로", (on) => this.change({ ...this.pose, sword_layer: on ? "back" : "front" })),
      check("flip", "날 뒤집기", (on) => this.change({ ...this.pose, edge_flip: on })));
    const r3 = row();
    r3.append(
      check("two", "양손", (on) => this.change(G.setTwoHand(this.pose, on, S(), this.lengths))),
      check("grounded", "땅 딛음", (on) => this.change({ ...this.pose, grounded: on })),
      check("free", "자유 모드", (on) => {
        this.free = on;
        this.hover = null;
        this.draw();
      }),
      check("outline", "외곽선", (on) => {
        this.outline = on;
        this.draw();
      }));
    this.labels.outline.title = "몸 외곽선 (포즈 잡는 참고용, 가이드와 결과에는 영향 없음)";
    this.labels.free.title = "관절을 하나씩 따로 움직인다 (어깨·엉덩이·목 손잡이와 머리 위치 손잡이도 생긴다)";

    this.statusEl = el("div", { className: "sfpe-row sfpe-status" });
    const stage = el("div", { className: "sfpe-stage" });
    this.canvas = el("canvas");
    this.ctx = this.canvas.getContext("2d");
    stage.append(this.canvas);
    root.append(r1, r2, r3, this.statusEl, stage);
    this.root = root;

    const cv = this.canvas;
    cv.addEventListener("pointerdown", (e) => this.onDown(e));
    cv.addEventListener("pointermove", (e) => this.onMove(e));
    cv.addEventListener("pointerup", (e) => this.onUp(e));
    cv.addEventListener("pointercancel", (e) => this.onUp(e));
    cv.addEventListener("pointerleave", () => {
      if (!this.drag && this.hover) {
        this.hover = null;
        this.draw();
      }
    });
  }

  sync() {
    const p = this.pose, has = !!p?.sword, b = this.boxes;
    b.noSword.checked = !!p && !has;
    b.back.checked = has && p.sword_layer === "back";
    b.flip.checked = has && !!p.edge_flip;
    b.two.checked = has && p.sword_grip === "two";
    b.grounded.checked = !!p?.grounded;
    b.free.checked = this.free;
    b.outline.checked = this.outline;
    const enable = { noSword: !!p, back: has, flip: has, two: has, grounded: !!p, free: true, outline: true };
    for (const [k, on] of Object.entries(enable)) {
      b[k].disabled = !on;
      this.labels[k].classList.toggle("off", !on);
    }
    this.swapBtn.disabled = this.saveBtn.disabled = !p;
  }

  status(text, level = "info") {
    this.statusEl.textContent = text;
    this.statusEl.title = text;
    this.statusEl.style.color = STATUS_COLOR[level];
  }

  // ---- presets (routes in nodes.py) ----
  async fetchPresets(want) {
    try {
      const res = await api.fetchApi(ROUTE);
      const data = await res.json();
      if (!res.ok) throw new Error(data?.error || `HTTP ${res.status}`);
      this.settings = { ...FALLBACK_SETTINGS, ...data.settings };
      this.lengths = data.base_lengths || {};
      this.presets = Array.isArray(data.presets) ? data.presets : [];
      this.fillSelect(want);
      return { warnings: data.warnings || [] };
    } catch (err) {
      return { error: `프리셋 목록을 읽지 못했습니다: ${err.message}` };
    } finally {
      this.sync();
      this.draw();
    }
  }

  async refresh() {
    const r = await this.fetchPresets(this.widget("name")?.value);
    if (r.error) this.status(r.error, "error");
    else if (r.warnings.length) this.status(r.warnings.join(" / "), "warn");
  }

  fillSelect(want) {
    const sel = this.select, keep = want || sel.value;
    sel.replaceChildren();
    for (const [source, label] of [["game", "기본 세트"], ["user", "사용자 저장"]]) {
      const list = this.presets.filter((p) => p.source === source);
      if (!list.length) continue;
      const group = el("optgroup", { label });
      for (const p of list) group.append(new Option(p.name, p.name));
      sel.append(group);
    }
    if ([...sel.options].some((o) => o.value === keep)) sel.value = keep;
  }

  loadPreset() {
    const p = this.presets.find((x) => x.name === this.select.value);
    if (!p) {
      this.status("불러올 프리셋을 고르세요", "warn");
      return;
    }
    this.setWidget("name", p.name);
    this.setWidget("text", p.pose.text ?? "");
    this.pose = structuredClone(p.pose);
    this.writeWidget();
    this.sync();
    this.draw();
    this.status(`불러옴: ${p.name}`, "ok");
  }

  async save() {
    if (!this.pose) return;
    const name = String(this.widget("name")?.value ?? "").trim();
    const text = this.widget("text")?.value ?? this.pose.text;
    this.saveBtn.disabled = true;
    try {
      const res = await api.fetchApi(ROUTE, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ name, pose: { ...this.pose, text } }),
      });
      const data = await res.json().catch(() => ({}));
      if (!res.ok) throw new Error(data.error || `HTTP ${res.status}`);
      this.setWidget("name", data.name); // the server may have added the g_ prefix
      const list = await this.fetchPresets(data.name);
      const notes = [...(data.warnings || []), ...(list.error ? [list.error] : [])];
      this.status(`저장: ${data.name}${notes.length ? " · " + notes.join(" / ") : ""}`, notes.length ? "warn" : "ok");
    } catch (err) {
      this.status(`저장 실패: ${err.message}`, "error");
    } finally {
      this.sync();
    }
  }

  // ---- pointer ----
  toCell(e) {
    // The DOM widget is CSS-scaled with the graph zoom, so measure against the drawn size.
    const r = this.canvas.getBoundingClientRect(), c = this.settings.canvas;
    const clamp = (v) => Math.min(c, Math.max(0, v));
    return [clamp(((e.clientX - r.left) * c) / r.width), clamp(((e.clientY - r.top) * c) / r.height)];
  }

  // In hit-test priority order; the nearest within HIT_R wins, ties go to the earlier one.
  handles() {
    const p = this.pose, P = p.points, out = [];
    const second = G.hands(this.settings)[1];
    const two = !!p.sword && p.sword_grip === "two";
    const add = (id, kind, pos) => {
      if (pos) out.push({ id, kind, pos });
    };
    if (p.sword) add("tip", "tip", p.sword[1]);
    if (two) add("grip2", "grip2", P[`${second}_wrist`]);
    const [hx, hy, rx, ry] = p.head;
    add("headSize", "headSize", [hx + rx, hy + ry]);
    add("turn", "turn", G.headGizmo(p).knob);
    if (this.free) add("head", "head", [hx, hy]);
    for (const s of ["r", "l"]) {
      for (const part of LIMB_JOINTS) {
        const id = `${s}_${part}`;
        if (!(two && id === `${second}_wrist`)) add(id, "joint", P[id]);
      }
    }
    if (this.free) for (const id of FREE_POINTS) add(id, "joint", P[id]);
    else add("neck", "tilt", P.neck);
    add("body", "body", [(P.r_hip[0] + P.l_hip[0]) / 2, (P.r_hip[1] + P.l_hip[1]) / 2]);
    return out;
  }

  handleAt(cell) {
    const k = this.side / this.settings.canvas;
    let best = null, bestD = HIT_R;
    for (const h of this.handles()) {
      const d = Math.hypot(h.pos[0] - cell[0], h.pos[1] - cell[1]) * k;
      if (d < bestD) {
        best = h;
        bestD = d;
      }
    }
    return best;
  }

  apply(pose, h, target) {
    const S = this.settings, L = this.lengths;
    switch (h.kind) {
      case "joint": return G.dragJoint(pose, h.id, target, L, S, { free: this.free });
      case "body": return G.moveBody(pose, target[0] - h.pos[0], target[1] - h.pos[1]);
      case "tilt": return G.tiltTorso(pose, target);
      case "head": return G.moveHead(pose, target);
      case "turn": return G.rotateHead(pose, target);
      case "headSize": return G.resizeHead(pose, target);
      case "tip": return G.dragSwordTip(pose, target, S, L);
      case "grip2": return G.slideSecondHand(pose, target, S, L);
      default: return pose;
    }
  }

  onDown(e) {
    e.stopPropagation();
    if (e.button !== 0 || !this.pose) return;
    const cell = this.toCell(e), h = this.handleAt(cell);
    if (!h) return;
    e.preventDefault();
    this.canvas.setPointerCapture(e.pointerId);
    this.canvas.style.cursor = "grabbing";
    this.drag = { h, start: cell, orig: this.pose };
    this.draw();
  }

  onMove(e) {
    if (!this.pose) return;
    const cell = this.toCell(e);
    if (!this.drag) {
      const h = this.handleAt(cell), id = h?.id ?? null;
      if (id !== this.hover) {
        this.hover = id;
        this.canvas.style.cursor = h ? "grab" : "default";
        this.draw();
      }
      return;
    }
    e.preventDefault();
    // Move the handle by the pointer's travel, so grabbing it off-centre does not make it jump.
    const { h, start, orig } = this.drag, c = this.settings.canvas;
    const clamp = (v) => Math.min(c, Math.max(0, v));
    const target = [clamp(h.pos[0] + cell[0] - start[0]), clamp(h.pos[1] + cell[1] - start[1])];
    this.setPose(this.apply(orig, h, target)); // a result outside the canvas is dropped
  }

  onUp(e) {
    if (!this.drag) return;
    this.drag = null;
    if (this.canvas.hasPointerCapture?.(e.pointerId)) this.canvas.releasePointerCapture(e.pointerId);
    this.canvas.style.cursor = this.hover ? "grab" : "default";
    this.draw();
  }

  // ---- drawing ----
  fit() {
    const side = Math.max(120, Math.min(CANVAS_PX, Math.floor(this.root.clientWidth)));
    if (side !== this.side) {
      this.side = side;
      this.draw();
    }
  }

  draw() {
    const cv = this.canvas, ctx = this.ctx, side = this.side, S = this.settings, c = S.canvas, k = side / c;
    const dpr = window.devicePixelRatio || 1, px = Math.round(side * dpr);
    if (cv.width !== px || cv.height !== px) {
      cv.width = cv.height = px;
      cv.style.width = cv.style.height = `${side}px`;
    }
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.fillStyle = C.bg;
    ctx.fillRect(0, 0, side, side);
    this.drawGrid(k, c, side);
    const pose = this.pose;
    if (!pose) {
      this.text("pose_json을 읽을 수 없습니다", side / 2, side / 2, "center", C.miss);
      return;
    }
    const P = pose.points, near = S.near === "l" ? "l" : "r";
    const two = !!pose.sword && pose.sword_grip === "two";
    const second = G.hands(S)[1];
    const reached = G.followHands(pose, S, this.lengths).reached;
    const now = G.limbLengths(P);
    const colour = (a, b) => {
      if (two && !reached && b === `${second}_wrist`) return C.miss;
      const base = this.lengths[`${a}-${b}`];
      if (base && Math.abs(now[`${a}-${b}`] / base - 1) > G.LENGTH_WARN) return C.warn;
      return (limbSide(a, b) === near ? C.near : C.far)[limbPart(a, b)];
    };
    const limbs = (wantNear) => {
      ctx.lineCap = "round";
      ctx.lineWidth = Math.max(2, 0.6 * k);
      for (const [a, b] of G.BODY_LIMBS) {
        if ((limbSide(a, b) === near) !== wantNear || !P[a] || !P[b]) continue;
        ctx.strokeStyle = colour(a, b);
        this.line(P[a][0] * k, P[a][1] * k, P[b][0] * k, P[b][1] * k);
      }
    };
    if (this.outline) this.drawOutline(pose, k);
    if (pose.sword && pose.sword_layer === "back") this.drawSword(pose, k);
    limbs(false);
    this.drawHead(pose, k);
    limbs(true);
    if (pose.sword && pose.sword_layer !== "back") this.drawSword(pose, k);
    this.drawHandles(k, near, reached);
    this.drawLabels(pose, k, side, near, two && !reached);
  }

  drawGrid(k, c, side) {
    const ctx = this.ctx, S = this.settings;
    for (const thick of [false, true]) {
      ctx.beginPath();
      for (let i = 0; i <= c; i++) {
        if ((i % 8 === 0) !== thick) continue;
        ctx.moveTo(i * k, 0);
        ctx.lineTo(i * k, side);
        ctx.moveTo(0, i * k);
        ctx.lineTo(side, i * k);
      }
      ctx.strokeStyle = thick ? C.grid8 : C.grid;
      ctx.lineWidth = thick ? 1.5 : 0.5;
      ctx.stroke();
    }
    const ground = S.ground_y * k, top = (S.ground_y - S.height_px) * k;
    ctx.lineWidth = 2;
    ctx.strokeStyle = C.ground;
    this.line(0, ground, side, ground);
    ctx.setLineDash([5, 4]);
    ctx.lineWidth = 1.5;
    ctx.strokeStyle = C.headTop;
    this.line(0, top, side, top);
    ctx.setLineDash([]);
    this.text("땅", side - 4, ground - 4, "right", C.ground, 10);
    this.text("머리 끝(선 자세)", side - 4, top - 4, "right", C.headTop, 10);
  }

  // Reference silhouette: pass 1 strokes every shape fat in the edge colour, pass 2 fills them,
  // so inner overlaps vanish and only the outer rim stays. Geometry comes from G.bodyOutline.
  drawOutline(pose, k) {
    const ctx = this.ctx, shapes = G.bodyOutline(pose, this.settings), edge = 1.5;
    const trace = (sh, grow) => {
      ctx.beginPath();
      if (sh.type === "capsule") {
        ctx.lineCap = "round";
        ctx.lineWidth = sh.w * k + grow;
        ctx.moveTo(sh.a[0] * k, sh.a[1] * k);
        ctx.lineTo(sh.b[0] * k, sh.b[1] * k);
      } else if (sh.type === "ellipse") {
        ctx.ellipse(sh.c[0] * k, sh.c[1] * k, sh.rx * k + grow / 2, sh.ry * k + grow / 2, 0, 0, Math.PI * 2);
      } else {
        sh.pts.forEach(([x, y], i) => (i ? ctx.lineTo(x * k, y * k) : ctx.moveTo(x * k, y * k)));
        ctx.closePath();
      }
    };
    ctx.lineJoin = "round";
    ctx.strokeStyle = ctx.fillStyle = C.bodyEdge;
    for (const sh of shapes) {
      trace(sh, 2 * edge);
      if (sh.type === "capsule") ctx.stroke();
      else {
        ctx.lineWidth = 2 * edge;
        ctx.fill();
        ctx.stroke();
      }
    }
    ctx.strokeStyle = ctx.fillStyle = C.bodyFill;
    for (const sh of shapes) {
      trace(sh, 0);
      if (sh.type === "capsule") ctx.stroke();
      else ctx.fill();
    }
  }

  drawHead(pose, k) {
    const ctx = this.ctx, P = pose.points, [hx, hy, rx, ry] = pose.head;
    ctx.strokeStyle = C.head;
    ctx.lineWidth = 1.5;
    ctx.beginPath();
    ctx.ellipse(hx * k, hy * k, rx * k, ry * k, 0, 0, Math.PI * 2);
    ctx.stroke();
    ctx.strokeStyle = C.face;
    ctx.lineWidth = 1;
    for (const [a, b] of FACE_LINES) {
      if (P[a] && P[b]) this.line(P[a][0] * k, P[a][1] * k, P[b][0] * k, P[b][1] * k);
    }
  }

  drawSword(pose, k) {
    const ctx = this.ctx, [[gx, gy], [tx, ty]] = pose.sword;
    // like the Python guide: a two-handed grip behind the guard extends the drawn line back to it
    const t0 = pose.sword_grip === "two" && pose.grip2 != null ? Math.min(0, pose.grip2) : 0;
    ctx.strokeStyle = C.sword;
    ctx.lineWidth = Math.max(2.5, 0.5 * k);
    ctx.lineCap = "butt";
    this.line((gx + (tx - gx) * t0) * k, (gy + (ty - gy) * t0) * k, tx * k, ty * k);
  }

  drawHandles(k, near, reached) {
    const ctx = this.ctx, active = this.drag?.h.id ?? this.hover;
    const g = G.headGizmo(this.pose);
    ctx.save();
    ctx.setLineDash([3, 3]);
    ctx.strokeStyle = active === "turn" ? C.hot : "rgba(255,209,102,0.7)";
    ctx.lineWidth = 1.5;
    ctx.beginPath();
    ctx.arc(g.center[0] * k, g.center[1] * k, g.radius * k, 0, Math.PI * 2);
    ctx.stroke();
    ctx.restore();
    const hs = this.handles().reverse(); // earlier handles win hits, so draw them on top
    for (const h of hs) {
      const x = h.pos[0] * k, y = h.pos[1] * k, hot = h.id === active;
      ctx.lineWidth = hot ? 2 : 1;
      ctx.strokeStyle = hot ? C.hot : "#000";
      ctx.beginPath();
      if (h.kind === "body") {
        ctx.rect(x - 5, y - 5, 10, 10);
        ctx.fillStyle = "rgba(255,255,255,0.35)";
      } else if (h.kind === "tilt") {
        ctx.moveTo(x, y - 6);
        ctx.lineTo(x + 6, y);
        ctx.lineTo(x, y + 6);
        ctx.lineTo(x - 6, y);
        ctx.closePath();
        ctx.fillStyle = "rgba(255,255,255,0.35)";
      } else if (h.kind === "head") {
        ctx.arc(x, y, HANDLE_R, 0, Math.PI * 2);
        ctx.fillStyle = "rgba(200,200,200,0.25)";
      } else if (h.kind === "turn") {
        ctx.arc(x, y, HANDLE_R, 0, Math.PI * 2);
        ctx.fillStyle = "#ff9ff3";
      } else if (h.kind === "headSize") {
        ctx.rect(x - 3.5, y - 3.5, 7, 7);
        ctx.fillStyle = C.head;
      } else if (h.kind === "tip") {
        ctx.arc(x, y, HANDLE_R, 0, Math.PI * 2);
        ctx.fillStyle = C.sword;
      } else if (h.kind === "grip2") {
        ctx.arc(x, y, HANDLE_R + 0.5, 0, Math.PI * 2);
        ctx.fillStyle = reached ? C.grip2 : C.miss;
      } else {
        const free = FREE_POINTS.includes(h.id);
        ctx.arc(x, y, free ? HANDLE_R - 1 : HANDLE_R, 0, Math.PI * 2);
        const sideOf = h.id.startsWith("l_") ? "l" : "r";
        ctx.fillStyle = (sideOf === near ? C.near : C.far)[pointPart(h.id)];
      }
      ctx.fill();
      ctx.stroke();
    }
  }

  drawLabels(pose, k, side, near, missed) {
    const P = pose.points;
    const footLabel = (s) => `${s === "r" ? "오른발" : "왼발"}(${s === near ? "가까운 쪽" : "먼 쪽"})`;
    // the foot further right (in front) is labelled on its right, the other on its left
    const [front, back] = P.r_ankle[0] >= P.l_ankle[0] ? ["r", "l"] : ["l", "r"];
    for (const [s, dx, align] of [[front, 5, "left"], [back, -5, "right"]]) {
      const [ax, ay] = P[`${s}_ankle`];
      this.text(footLabel(s), ax * k + dx, Math.min(side - 4, ay * k + 18), align, s === near ? C.text : C.dim, 10);
    }
    this.text(`앞발: ${FOOT_NAME[G.frontFoot(P)]}`, 6, 16, "left", C.text, 13, true);
    if (missed) this.text("두 번째 손이 닿지 않음", side - 6, 16, "right", C.miss, 12, true);
    const active = this.drag?.h ?? (this.hover && this.handles().find((h) => h.id === this.hover));
    if (active) this.text(this.handleName(active, near), 6, 34, "left", C.dim, 11);
  }

  handleName(h, near) {
    if (KIND_NAME[h.kind]) return KIND_NAME[h.kind];
    const m = /^([rl])_(\w+)$/.exec(h.id);
    if (!m) return POINT_NAME[h.id] ?? h.id;
    return `${m[1] === "r" ? "오른쪽" : "왼쪽"} ${PART_NAME[m[2]] ?? m[2]}(${m[1] === near ? "가까운 쪽" : "먼 쪽"})`;
  }

  line(x0, y0, x1, y1) {
    const ctx = this.ctx;
    ctx.beginPath();
    ctx.moveTo(x0, y0);
    ctx.lineTo(x1, y1);
    ctx.stroke();
  }

  text(s, x, y, align, colour, size = 12, bold = false) {
    const ctx = this.ctx;
    ctx.font = `${bold ? "bold " : ""}${size}px sans-serif`;
    ctx.textAlign = align;
    ctx.lineJoin = "round";
    ctx.lineWidth = 3;
    ctx.strokeStyle = "rgba(0,0,0,0.85)";
    ctx.strokeText(s, x, y);
    ctx.fillStyle = colour;
    ctx.fillText(s, x, y);
  }

  dispose() {
    this.resizer?.disconnect();
  }
}

app.registerExtension({
  name: "SpriteForge.PoseEditor",
  async beforeRegisterNodeDef(nodeType, nodeData) {
    if (nodeData.name !== NODE) return;
    const created = nodeType.prototype.onNodeCreated;
    nodeType.prototype.onNodeCreated = function (...args) {
      const r = created?.apply(this, args);
      this.sfPoseEditor = new PoseEditor(this);
      const [w, h] = this.computeSize();
      this.setSize([Math.max(w, NODE_W), h]);
      return r;
    };
    // Opening a workflow (or undo, paste) restores the widget values first; draw the stored pose.
    const configure = nodeType.prototype.onConfigure;
    nodeType.prototype.onConfigure = function (...args) {
      const r = configure?.apply(this, args);
      this.sfPoseEditor?.loadFromWidget();
      return r;
    };
    const removed = nodeType.prototype.onRemoved;
    nodeType.prototype.onRemoved = function (...args) {
      this.sfPoseEditor?.dispose();
      return removed?.apply(this, args);
    };
  },
});
