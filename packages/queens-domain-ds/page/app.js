"use strict";

const STATE = "QueensDomain/Binaries/Win64/ue4ss/Mods/QueensDomainDS/state.json";
const POLL_MS = 200;
const STALE_MS = 4000; // the mod writes at least once a second

// Each layer's kinds are the map source's categories, with their names and colours from its website.
const LAYERS = [
  { id: "save", name: "Save crystals", on: true, kinds: { save: ["Save crystal", "#7fe3ff"] } },
  { id: "tp", name: "Teleporters", on: true, kinds: { tp: ["Teleporter", "#b79bff"] } },
  { id: "npc", name: "People", on: true, kinds: { npc: ["Person", "#ffffff"] } },
  { id: "chest", name: "Chests", kinds: { chest: ["Chest", "#ffc24a"] } },
  { id: "key", name: "Keys", kinds: { key: ["Key or book", "#f2e36b"], sci: ["Scientist's part", "#4f8cff"] } },
  { id: "upgrade", name: "Upgrades", kinds: { upgrade: ["Upgrade", "#6fe08c"], ticket: ["Meal ticket", "#b5f23d"], energy: ["Energy cell", "#22d3ee"] } },
  { id: "treasure", name: "Treasure", kinds: { unique: ["Unique item", "#ff7a59"], skull: ["Silver skull", "#c9d2de"], collect: ["Collectible", "#ff9ad5"], egg: ["Egg", "#ffb38a"], memento: ["Memento", "#d9b8ff"] } },
  { id: "secret", name: "Secrets", kinds: { secret: ["Secret wall", "#5fd0b8"], flesh: ["Flesh wall", "#e0527a"] } },
];
const KINDS = {};
for (const layer of LAYERS) for (const [kind, [name, color]] of Object.entries(layer.kinds)) KINDS[kind] = { layer: layer.id, name, color };
const VITALS = [
  { key: "hp", name: "Life Points", color: "#e0514e" },
  { key: "energy", name: "Energy", color: "#4aa3e8", pips: true },
  { key: "jump", name: "Sword Jumps", color: "#9fc4cc", pips: true, look: "pips diamonds" },
];
const FLOOR_NEAR = 450; // world units above or below that count as the player's floor
const HEADROOM = 600; // anything this far above the player is a roof or an upper floor
const SWITCH_MARGIN = 300; // another zone must be this much closer before the map changes to it
const ICON_SCALE = 0.045; // zoomed in at least this far, markers show their icon

const $ = (id) => document.getElementById(id);
const store = {
  get(key, fallback) { try { return JSON.parse(localStorage.getItem(key)) ?? fallback; } catch { return fallback; } },
  set(key, value) { try { localStorage.setItem(key, JSON.stringify(value)); } catch { /* not kept */ } },
};

let map = null;
let state = null;
let zone = null;
let lastSeq = null;
let lastChange = -Infinity;
let scale = store.get("scale", 0.05); // CSS pixels per world unit
let pan = null; // map centre while the player looks around, or null to follow
const enabled = new Set(store.get("layers", LAYERS.filter((l) => l.on).map((l) => l.id)));

// ---- text ----

// "BasicSpearEvolved_Item" -> "Basic Spear Evolved"
function title(name) {
  return String(name).replace(/(_(Item|Data\d*|BP|Pickup|Shop|C))+$/i, "").replace(/_/g, " ")
    .replace(/([a-z])([A-Z])/g, "$1 $2").replace(/([A-Z])([A-Z][a-z])/g, "$1 $2").trim();
}

// ---- side panel ----

const vitals = VITALS.map((vital) => {
  const box = document.createElement("div");
  box.className = "vital";
  box.style.setProperty("--c", vital.color);
  const head = document.createElement("header");
  const value = document.createElement("b");
  head.append(vital.name, value);
  const track = document.createElement("div");
  box.append(head, track);
  $("vitals").append(box);
  return { ...vital, box, value, track };
});

function drawVitals() {
  for (const v of vitals) {
    const now = state[v.key];
    const max = state[v.key + "Max"];
    v.box.hidden = typeof now !== "number";
    if (v.box.hidden) continue;
    const known = typeof max === "number" && max > 0;
    const share = known ? Math.max(0, Math.min(1, now / max)) : 0;
    v.value.textContent = Math.round(now) + (known ? " / " + Math.round(max) : "");
    v.track.hidden = !known;
    if (!known) continue;
    const pips = v.pips && max <= 16 ? Math.round(max) : 1;
    const piped = v.pips && max <= 16;
    v.track.className = piped ? v.look || "pips" : "bar";
    while (v.track.children.length > pips) v.track.lastChild.remove();
    while (v.track.children.length < pips) v.track.append(document.createElement("i"));
    if (piped) [...v.track.children].forEach((pip, i) => { pip.className = i < Math.floor(now) ? "on" : ""; pip.style.width = ""; });
    else { v.track.firstChild.className = ""; v.track.firstChild.style.width = share * 100 + "%"; }
  }
}

// Fills an XP bar and says whether there are numbers to show; hidden without them, full at the highest level.
function drawXp(bar, xp, max, atMax) {
  const known = typeof xp === "number" && max > 0;
  bar.hidden = !known && !atMax;
  bar.firstElementChild.style.width = (atMax ? 100 : known ? Math.min(100, 100 * xp / max) : 0) + "%";
  return known && !atMax;
}

function drawWeapon() {
  const weapon = state.weapon;
  $("gear").hidden = !weapon;
  if (!weapon) return;
  const levelled = typeof weapon.level === "number";
  const atMax = levelled && weapon.level >= weapon.levelMax;
  $("weapon").textContent = weapon.label || title(weapon.name);
  $("damage").textContent = typeof weapon.damage === "number" ? weapon.damage : "";
  $("damage").parentElement.hidden = typeof weapon.damage !== "number";
  $("weapon-level").textContent = atMax ? "MAX" : levelled ? weapon.level : "";
  $("weapon-level").parentElement.hidden = !levelled;
  const counted = drawXp($("weapon-xp"), weapon.xp, weapon.xpMax, atMax);
  $("weapon-xp-text").textContent = counted ? `${Math.floor(weapon.xp)} / ${Math.round(weapon.xpMax)}` : "";
}

function drawPlayerXp() {
  $("player").hidden = typeof state.playerLevel !== "number";
  if ($("player").hidden) return;
  $("player-level").textContent = "Level " + state.playerLevel;
  const counted = drawXp($("player-xp"), state.playerXp, state.playerXpMax, state.playerMax);
  $("player-xp-text").textContent = state.playerMax ? "MAX" : counted ? "EXP to Next " + Math.ceil(state.playerXpMax - state.playerXp).toLocaleString("en") : "";
}

let itemsDrawn = "";
function drawItems() {
  $("coins").textContent = typeof state.coins === "number" ? state.coins.toLocaleString("en") : "";
  const items = state.items || [];
  const key = JSON.stringify(items);
  if (key === itemsDrawn) return;
  itemsDrawn = key;
  $("items").replaceChildren(...items.map((item) => {
    const row = document.createElement("li");
    if (item.selected) row.className = "selected";
    const count = document.createElement("b");
    count.textContent = item.count;
    const name = document.createElement("span");
    name.textContent = item.label || title(item.name);
    row.append(name, count);
    return row;
  }));
}

// ---- terrain: drawn once per zone and floor, away from the page's own thread ----

let terrain = null; // { image, x, y, width, height } in world units
let wanted = null;
let roof = null; // the ceiling in use, in height cells; null under open sky
let roofSeen = { value: null, times: 0 };
let renderer = null;

function showTerrain(key, picture) {
  if (key !== wanted) return; // the player has moved on
  const image = document.createElement("canvas");
  image.width = picture.width;
  image.height = picture.height;
  image.getContext("2d").putImageData(new ImageData(picture.pixels, picture.width, picture.height), 0, 0);
  const unit = map.cell / picture.scale;
  terrain = { image, x: picture.x * map.cell, y: picture.y * map.cell, width: picture.width * unit, height: picture.height * unit };
  draw();
}

function startRenderer() {
  let last = null;
  let local = null;
  const fallBack = () => { // no worker here: draw on the page's thread
    if (local) return;
    local = new Promise((resolve, reject) => {
      const script = document.createElement("script");
      script.src = "terrain.js";
      script.onload = resolve;
      script.onerror = reject;
      document.head.append(script);
    });
    if (last) send(last);
  };
  let worker = null;
  const send = (job) => {
    last = job;
    if (local) local.then(() => { if (job.key === wanted) showTerrain(job.key, renderTerrain(job)); }).catch(console.error);
    else worker.postMessage(job);
  };
  try {
    worker = new Worker("terrain.js");
    worker.onmessage = (event) => showTerrain(event.data.key, event.data.picture);
    worker.onerror = fallBack;
  } catch { fallBack(); }
  return send;
}

// Indoors the map is cut at the player's ceiling; under open sky it shows everything, hills included.
function updateTerrain() {
  if (!zone || typeof state.x !== "number") return;
  const px = Math.round(state.x / map.cell), py = Math.round(state.y / map.cell);
  let covered = false;
  for (let i = 0; i < zone.floor.length && !covered; i += 3) {
    covered = Math.abs(zone.floor[i] - px) <= 1 && Math.abs(zone.floor[i + 1] - py) <= 1 && zone.floor[i + 2] * map.zcell > state.z + HEADROOM;
  }
  // Two-cell steps, and only once it has held for a second, so stairs and doorways do not make the map flicker.
  const now = covered ? Math.ceil((state.z + HEADROOM) / map.zcell / 2) * 2 : null;
  if (now === roofSeen.value) roofSeen.times++;
  else roofSeen = { value: now, times: 1 };
  const fresh = !wanted || !wanted.startsWith(zone.name + "/");
  if (fresh || roofSeen.times >= 5) roof = now;
  const key = zone.name + "/" + roof;
  if (key === wanted) return;
  wanted = key;
  renderer = renderer || startRenderer();
  renderer({ key, floor: zone.floor, theme: zone.theme, ceiling: roof });
}

// ---- map ----

const canvas = $("canvas");
const ctx = canvas.getContext("2d");

function drawMarker(kind, x, y, dz) {
  const { color } = KINDS[kind];
  const icon = scale >= ICON_SCALE, diamond = kind === "save" || kind === "tp";
  const r = icon ? (diamond ? 14 : 11) : diamond ? 7 : 5;
  const far = Math.abs(dz) > FLOOR_NEAR;
  ctx.globalAlpha = far ? 0.7 : 1;
  ctx.beginPath();
  if (diamond) { ctx.moveTo(x, y - r); ctx.lineTo(x + r, y); ctx.lineTo(x, y + r); ctx.lineTo(x - r, y); ctx.closePath(); }
  else ctx.arc(x, y, r, 0, 6.2832);
  ctx.fillStyle = color;
  ctx.fill();
  ctx.lineWidth = 1.5;
  ctx.strokeStyle = "rgba(8,10,16,0.9)";
  ctx.stroke();
  if (icon) drawIcon(ctx, kind, x, y, r * 0.84, "rgba(10,12,18,0.85)", color);
  ctx.globalAlpha = 1;
  if (!far || !icon) return;
  // A small arrow in its corner: the marker is above or below the player.
  const up = dz > 0 ? -1 : 1, ax = x + r * 0.75, size = 4;
  y -= r * 0.75;
  ctx.beginPath();
  ctx.moveTo(ax - size, y - size * 0.6 * up); ctx.lineTo(ax + size, y - size * 0.6 * up); ctx.lineTo(ax, y + size * up); ctx.closePath();
  ctx.lineWidth = 2.5;
  ctx.stroke();
  ctx.fillStyle = "#e9e5d8";
  ctx.fill();
}

function drawMap() {
  const w = canvas.clientWidth, h = canvas.clientHeight, dpr = window.devicePixelRatio || 1;
  if (!w || !h) return;
  if (canvas.width !== Math.round(w * dpr) || canvas.height !== Math.round(h * dpr)) {
    canvas.width = Math.round(w * dpr);
    canvas.height = Math.round(h * dpr);
  }
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  ctx.clearRect(0, 0, w, h);
  if (typeof state.x !== "number") return;
  const at = pan || state;
  const sx = (x) => (x - at.x) * scale + w / 2;
  const sy = (y) => (y - at.y) * scale + h / 2;

  let step = 5000; // a line every 50 m
  while (step * scale < 40) step *= 2;
  ctx.strokeStyle = "rgba(141,149,168,0.1)";
  ctx.lineWidth = 1;
  ctx.beginPath();
  for (let x = Math.ceil((at.x - w / 2 / scale) / step) * step; sx(x) < w; x += step) { ctx.moveTo(Math.round(sx(x)) + 0.5, 0); ctx.lineTo(Math.round(sx(x)) + 0.5, h); }
  for (let y = Math.ceil((at.y - h / 2 / scale) / step) * step; sy(y) < h; y += step) { ctx.moveTo(0, Math.round(sy(y)) + 0.5); ctx.lineTo(w, Math.round(sy(y)) + 0.5); }
  ctx.stroke();

  if (zone && terrain) {
    ctx.imageSmoothingEnabled = terrain.width * scale < terrain.image.width * 1.5;
    ctx.drawImage(terrain.image, sx(terrain.x), sy(terrain.y), terrain.width * scale, terrain.height * scale);
  }
  if (zone) {
    for (const [kind, px, py, pz] of zone.points) {
      if (!enabled.has(KINDS[kind].layer)) continue;
      const x = sx(px), y = sy(py);
      if (x > -20 && y > -20 && x < w + 20 && y < h + 20) drawMarker(kind, x, y, pz - state.z);
    }
  }

  // Unreal's yaw 0 faces +X and turns clockwise seen from above, the same as the canvas.
  ctx.save();
  ctx.translate(sx(state.x), sy(state.y));
  ctx.beginPath();
  ctx.arc(0, 0, 17, 0, 6.2832);
  ctx.fillStyle = "rgba(233,185,73,0.22)";
  ctx.fill();
  ctx.rotate((state.yaw || 0) * Math.PI / 180);
  ctx.beginPath();
  ctx.moveTo(13, 0); ctx.lineTo(-8, 8); ctx.lineTo(-4, 0); ctx.lineTo(-8, -8); ctx.closePath();
  ctx.fillStyle = "#e9b949";
  ctx.strokeStyle = "#0b0e16";
  ctx.lineWidth = 3;
  ctx.stroke();
  ctx.fill();
  ctx.restore();
}

function drawPlace() {
  $("area").textContent = zone ? zone.name : state.level || "";
  let best = null;
  if (zone && typeof state.x === "number") {
    for (const [kind, x, y, z] of zone.points) {
      if (!enabled.has(KINDS[kind].layer)) continue;
      const far = Math.hypot(x - state.x, y - state.y, z - state.z);
      if (!best || far < best.far) best = { kind, far, dz: z - state.z };
    }
  }
  const height = best && Math.abs(best.dz) > FLOOR_NEAR ? (best.dz > 0 ? ", above you" : ", below you") : "";
  $("nearest").textContent = best ? `${KINDS[best.kind].name} ${Math.round(best.far / 100)} m${height}` : "";
}

for (const layer of LAYERS) {
  const button = document.createElement("button");
  button.textContent = layer.name;
  button.style.setProperty("--c", Object.values(layer.kinds)[0][1]);
  button.classList.toggle("on", enabled.has(layer.id));
  button.setAttribute("aria-pressed", enabled.has(layer.id));
  button.addEventListener("click", () => {
    if (!enabled.delete(layer.id)) enabled.add(layer.id);
    button.classList.toggle("on", enabled.has(layer.id));
    button.setAttribute("aria-pressed", enabled.has(layer.id));
    store.set("layers", [...enabled]);
    draw();
  });
  $("layers").append(button);
}

function setScale(next) {
  scale = Math.max(0.006, Math.min(0.15, next));
  store.set("scale", scale);
  draw();
}
function setPan(next) {
  pan = next;
  $("center").hidden = !pan;
  draw();
}
$("in").addEventListener("click", () => setScale(scale * 1.5));
$("out").addEventListener("click", () => setScale(scale / 1.5));
$("center").addEventListener("click", () => setPan(null));

const touches = new Map();
canvas.addEventListener("pointerdown", (e) => { canvas.setPointerCapture(e.pointerId); touches.set(e.pointerId, e); });
canvas.addEventListener("pointermove", (e) => {
  const before = touches.get(e.pointerId);
  if (!before || !state || typeof state.x !== "number") return;
  if (touches.size === 1) {
    const from = pan || state;
    setPan({ x: from.x - (e.clientX - before.clientX) / scale, y: from.y - (e.clientY - before.clientY) / scale });
  } else if (touches.size === 2) {
    const other = [...touches.values()].find((t) => t.pointerId !== e.pointerId);
    const was = Math.hypot(before.clientX - other.clientX, before.clientY - other.clientY);
    const is = Math.hypot(e.clientX - other.clientX, e.clientY - other.clientY);
    if (was > 10) setScale(scale * is / was);
  }
  touches.set(e.pointerId, e);
});
for (const end of ["pointerup", "pointercancel"]) canvas.addEventListener(end, (e) => touches.delete(e.pointerId));
new ResizeObserver(() => draw()).observe(canvas);

// ---- state ----

let located = null; // where the player was when the zone was last worked out by position

// Most sublevels belong to one zone. On scenery that several zones share, it is the zone whose ground is nearest, height
// included: the mean distance to its four closest floor samples.
function findZone() {
  const named = map.zones.find((z) => z.levels.includes(state.level));
  if (named) { located = null; return named; }
  if (typeof state.x !== "number") return zone;
  if (located && Math.hypot(state.x - located.x, state.y - located.y, state.z - located.z) < map.cell) return zone;
  located = { x: state.x, y: state.y, z: state.z };
  let best = null, bestFar = Infinity, currentFar = Infinity;
  for (const candidate of map.zones) {
    const floor = candidate.floor;
    const near = [Infinity, Infinity, Infinity, Infinity]; // squared, closest first
    for (let i = 0; i < floor.length; i += 3) {
      const dx = floor[i] * map.cell - state.x, dy = floor[i + 1] * map.cell - state.y, dz = floor[i + 2] * map.zcell - state.z;
      const far = dx * dx + dy * dy + dz * dz;
      if (far >= near[3]) continue;
      let at = 3;
      while (at > 0 && near[at - 1] > far) { near[at] = near[at - 1]; at--; }
      near[at] = far;
    }
    const far = near.reduce((sum, d) => sum + Math.sqrt(d), 0) / 4;
    if (candidate === zone) currentFar = far;
    if (far < bestFar) { best = candidate; bestFar = far; }
  }
  return currentFar - bestFar < SWITCH_MARGIN ? zone : best;
}

function draw() {
  if (!state || $("game").hidden) return;
  drawMap();
  drawPlace();
}

function show(why) {
  const playing = why === null;
  $("game").hidden = !playing;
  $("waiting").hidden = playing;
  if (!playing) { $("why").textContent = why; return; }
  drawVitals();
  drawWeapon();
  drawPlayerXp();
  drawItems();
  updateTerrain();
  draw();
}

async function poll() {
  try {
    const response = await fetch(droiddeck.gameFileUrl(STATE), { cache: "no-store" });
    if (!response.ok) throw new Error("missing");
    const next = JSON.parse(await response.text()); // a half-written file fails here and the next poll gets it
    // The first read only sets a baseline: the file may be left over from an earlier game.
    if (lastSeq !== null && next.seq !== lastSeq) lastChange = performance.now();
    lastSeq = next.seq;
    state = next;
    if (map && next.play) {
      const found = findZone();
      if (found !== zone) { zone = found; terrain = null; pan = null; $("center").hidden = true; }
    }
  } catch (error) {
    if (error.message === "missing") lastChange = -Infinity;
  }
  if (performance.now() - lastChange > STALE_MS) show(droiddeck.info.gameFiles ? "Waiting for the game…" : "The game's folder could not be found.");
  else show(state.play ? null : "Load a save to see your map.");
  setTimeout(poll, POLL_MS);
}

fetch("map.json").then((r) => r.json()).then((data) => { map = data; }).catch(() => {}).finally(poll);
